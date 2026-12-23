using System.Drawing;
using System.Drawing.Imaging;
using System.Collections.Concurrent;
using System.Net.WebSockets;
namespace FlowDeck;

internal sealed partial class StreamRequest {
    public bool Avc;
    public volatile bool Listen;
    public volatile int Rtt;
    public readonly ConcurrentDictionary<string,bool> Failed=new();
    public volatile bool Slow;
    public volatile bool Moderate;
    int good,bad;
    public void Report(string value){
        if(!long.TryParse(value,out var tick))return;
        var ms=Environment.TickCount64-tick;
        Rtt=(int)Math.Clamp(ms,0,60000);
        if(ms<0)return;
        if(ms>350){Slow=true;Moderate=false;good=bad=0;}
        else if(ms>=150){good=0;if(++bad>=3&&!Slow)Moderate=true;}
        else{bad=0;if(++good>=6){Slow=Moderate=false;good=0;}}
    }
    readonly object gate=new();
    MiniSource? held;
    Timer? timeout;
    public void Touch(MiniSource s,int x,int y,string op){
        lock(gate){
            if(op=="move"&&held!=s)return;
            if(op!="move")Release();
            try{
                s.Touch(x,y,op);
                if(op=="down")held=s;
                if(held!=null)(timeout??=new Timer(_=>Release())).Change(1800,Timeout.Infinite);
            }catch{Release();throw;}
        }
    }
    public void Release(){lock(gate){if(held!=null)MiniSource.Release();held=null;timeout?.Change(Timeout.Infinite,Timeout.Infinite);}}
    public void Dispose(){Release();timeout?.Dispose();}
}

internal static class VideoPipe {
    public static string Exe=>Path.Combine(AppContext.BaseDirectory,"ffmpeg.exe");
    public static async Task Run(MiniSource source,int width,int height,int fps,bool gpu,bool slow,bool wgc,Func<bool> valid,Func<byte[],Task> emit,CancellationToken ct){
        var enc=gpu?"h264_nvenc -preset p2 -tune ull -zerolatency 1":"libx264 -preset ultrafast -tune zerolatency -threads 2";
        int rate=slow?550:width>640?3500:1100;
        var input=wgc
            ?$"-filter_complex gfxcapture=hwnd={source.Window!.Handle}:capture_border=1:display_border=1:width={width}:height={height}:resize_mode=scale:max_framerate={fps}:output_fmt=bgra,hwdownload,format=bgra -r {fps}"
            :$"-f rawvideo -pixel_format bgra -video_size {width}x{height} -framerate {fps} -i pipe:0";
        var args=$"-hide_banner -nostdin -loglevel error {input} -an -pix_fmt yuv420p -c:v {enc} -b:v {rate}k -maxrate {rate}k -bufsize {rate}k -bf 0 -g {fps} -bsf:v h264_metadata=aud=insert -flush_packets 1 -f h264 pipe:1";
        using var p=Process.Start(new ProcessStartInfo(Exe,args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true})!;
        p.BeginErrorReadLine();
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(ct);
        void Stop(){try{if(!p.HasExited)p.Kill();}catch{}}
        using var reg=cancel.Token.Register(Stop);
        int received=0;
        var reader=Read(p.StandardOutput.BaseStream,b=>{Interlocked.Increment(ref received);return emit(b);},cancel.Token);
        try{
            if(wgc){
                var watch=Stopwatch.StartNew();
                while(valid()&&!reader.IsCompleted){
                    if(source.Closed()||watch.ElapsedMilliseconds>4200&&Volatile.Read(ref received)==0)throw new IOException();
                    await Task.Delay(65,ct);
                }
                if(reader.IsCompleted&&valid())throw new IOException();
                return;
            }
            using var frame=new Bitmap(width,height,PixelFormat.Format32bppRgb);
            byte[] raw=new byte[width*height*4];
            var clock=Stopwatch.StartNew();double next=0;
            while(valid()&&!reader.IsCompleted){
                using(var bmp=source.Snapshot()){
                    using var g=Graphics.FromImage(frame);
                    g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.Low;
                    g.DrawImage(bmp,new Rectangle(0,0,width,height));
                }
                var bits=frame.LockBits(new(0,0,width,height),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
                try{Marshal.Copy(bits.Scan0,raw,0,raw.Length);}finally{frame.UnlockBits(bits);}
                if(!valid())break;
                await p.StandardInput.BaseStream.WriteAsync(raw,ct);
                next=Math.Max(next+1000d/fps,clock.Elapsed.TotalMilliseconds);
                await Task.Delay(Math.Max(1,(int)(next-clock.Elapsed.TotalMilliseconds)),ct);
            }
            if(reader.IsCompleted&&valid())throw new IOException();
        }finally{
            cancel.Cancel();try{await reader;}catch{}
        }
    }
    static async Task Read(Stream input,Func<byte[],Task> emit,CancellationToken ct){
        var data=new byte[2097152];int n=0,i=0;
        while(true){
            int len=await input.ReadAsync(data.AsMemory(n),ct);
            if(len==0)return;n+=len;
            for(;i+3<n;i++){
                if(data[i]!=0||data[i+1]!=0||data[i+2]!=1||(data[i+3]&31)!=9)continue;
                int cut=i>0&&data[i-1]==0?i-1:i;
                if(cut<4)continue;
                await emit(data[..cut]);
                Buffer.BlockCopy(data,cut,data,0,n-cut);n-=cut;i-=cut;
            }
        }
    }
}
internal sealed partial class Bridge {
    async Task Video(WebSocket ws,StreamRequest req,string page,Pad k,MiniSource src,bool large,CancellationToken ct){
        bool slow=req.Slow,moderate=req.Moderate,restart=false;
        bool Background()=>req.Zoom.Length>0&&req.Zoom!=k.Id;
        bool background=Background();
        bool Valid()=>background==Background()&&!restart&&!ct.IsCancellationRequested&&!Locked&&ws==client&&page==current&&req.Page==page&&(req.Zoom==k.Id)==large&&
            ReferenceEquals(src,Source(k))&&!req.Failed.ContainsKey(k.Id)&&slow==req.Slow&&moderate==req.Moderate;
        try{
            var r=src.Area();
            int fps=k.Fps is 5 or 10 or 15 or 30 or 60?k.Fps:large?30:15;
            if(background)fps=2;
            if(slow)fps=Math.Min(10,fps);else if(moderate)fps=Math.Min(large?20:12,fps);
            double scale=Math.Min(1,(large?(slow?768:moderate?960:1280):(background?224:slow?320:512))/(double)Math.Max(r.Width,r.Height));
            int w=Math.Max(16,(int)(r.Width*scale)/2*2),h=Math.Max(16,(int)(r.Height*scale)/2*2);
            foreach(var (gpu,wgc) in new[]{(true,true),(false,true),(true,false),(false,false)}){
                if(wgc&&src.Window==null)continue;
                long update=0,total=0;int frames=0;
                async Task Emit(byte[] bytes){
                    if(!Valid())return;
                    if(Environment.TickCount64>=update){
                        var period=Math.Max(1,Environment.TickCount64-update+1000);
                        int progress=src.Window!=null?await ProgressFor(src,ct):-1;
                        if(!Valid())return;
                        var now=Environment.TickCount64;
                        await Send(ws,new{v=1,type="live",id=k.Id,page,avc=true,wgc,canListen=AllowAudio,rtt=req.Rtt,kbps=update==0?0:total*8/period,w,h,progress,control=src.Control&&large,
                            fps,actual=update==0?0:(int)Math.Round(frames*1000d/Math.Max(1,now-update+1000)),gpu},ct);
                        update=now+1000;frames=0;total=0;
                        if(src.Area().Size!=r.Size||Ui(()=>Lookup(k.Id)?.Fps)!=k.Fps){restart=true;return;}
                    }
                    byte[] msg=new byte[40+bytes.Length];Encoding.ASCII.GetBytes(k.Id,msg);BitConverter.TryWriteBytes(msg.AsSpan(32,8),Environment.TickCount64);
                    bytes.CopyTo(msg,40);
                    await sends.WaitAsync(ct);
                    try{
                        if(!Valid())return;
                        await ws.SendAsync(msg,WebSocketMessageType.Binary,true,ct);
                        if(large)req.Visible=src;
                        frames++;total+=msg.Length;
                    }finally{sends.Release();}
                }
                try{await VideoPipe.Run(src,w,h,fps,gpu,slow,wgc,Valid,Emit,ct);return;}
                catch when((gpu||wgc)&&Valid()){}
            }
        }catch{
            if(!Valid())return;
            try{src.Area();req.Failed.TryAdd(k.Id,true);}
            catch{
                if(large)req.Visible=null;
                try{await Send(ws,new{v=1,type="live",id=k.Id,page,text="창 대기 중"},ct);}catch{}
                await Task.Delay(750);
            }
        }
    }
}
