using NAudio.Wave;
using System.Net.WebSockets;
using System.Threading.Channels;
namespace FlowDeck;

internal sealed partial class Bridge {
    public volatile bool AllowAudio;
    async Task Listen(WebSocket ws,StreamRequest request,CancellationToken ct){
        bool Allowed()=>AllowAudio&&!Locked&&ws==client&&request.Listen&&request.Page==current&&
            request.Zoom!=""&&sources.TryGetValue(request.Zoom,out var source)&&source.Kind=="screen";
        while(!ct.IsCancellationRequested){
            if(!Allowed()){await Task.Delay(180,ct);continue;}
            try{
                var queue=Channel.CreateBounded<byte[]>(new BoundedChannelOptions(4){FullMode=BoundedChannelFullMode.DropOldest});
                using var capture=new WasapiLoopbackCapture();
                var f=capture.WaveFormat;
                if(f.BitsPerSample is not (16 or 32))throw new InvalidOperationException();
                int phase=0;
                capture.DataAvailable+=(_,e)=>{
                    if(!Allowed()||e.BytesRecorded==0)return;
                    var block=new byte[4+2*(2+e.BytesRecorded/f.BlockAlign*24000/f.SampleRate)];
                    "SND!"u8.CopyTo(block);int n=4;
                    for(int i=0;i+f.BlockAlign<=e.BytesRecorded;i+=f.BlockAlign){
                        phase+=24000;
                        if(phase<f.SampleRate)continue;
                        phase-=f.SampleRate;
                        float Read(int j)=>f.BitsPerSample==32?BitConverter.ToSingle(e.Buffer,j):BitConverter.ToInt16(e.Buffer,j)/32768f;
                        var sample=f.Channels==1?Read(i):(Read(i)+Read(i+f.BitsPerSample/8))*.5f;
                        BitConverter.TryWriteBytes(block.AsSpan(n,2),(short)(Math.Clamp(sample,-1,1)*32767));n+=2;
                    }
                    if(n>4)queue.Writer.TryWrite(block[..n]);
                };
                capture.RecordingStopped+=(_,_)=>queue.Writer.TryComplete();
                capture.StartRecording();
                while(Allowed()&&!ct.IsCancellationRequested){
                    if(!queue.Reader.TryRead(out var bytes)){
                        if(queue.Reader.Completion.IsCompleted)throw new IOException();
                        await Task.Delay(8,ct);continue;
                    }
                    await sends.WaitAsync(ct);
                    try{if(Allowed())await ws.SendAsync(bytes,WebSocketMessageType.Binary,true,ct);}
                    finally{sends.Release();}
                }
                capture.StopRecording();
            }catch when(!ct.IsCancellationRequested){
                request.Listen=false;
                await Send(ws,new{v=1,type="ack",id=0,ok=false,error="기본 오디오 출력 장치를 확인하세요."},ct);
            }
        }
    }
}
