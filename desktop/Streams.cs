using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.RegularExpressions;
namespace FlowDeck;

internal sealed class LogBuffer {
    readonly Queue<string> lines=new();
    public void Append(string? line){
        if(string.IsNullOrWhiteSpace(line))return;
        lock(lines){
            lines.Enqueue(line[..Math.Min(240,line.Length)]);
            while(lines.Count>14)lines.Dequeue();
        }
    }
    public string Text(){lock(lines)return string.Join("\n",lines);}
    public static string Tail(string path){
        using var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        f.Position=Math.Max(0,f.Length-8192);
        var bytes=new byte[f.Length-f.Position>8192?8192:(int)(f.Length-f.Position)];
        int n=f.Read(bytes);
        using var reader=new StringReader(Encoding.UTF8.GetString(bytes,0,n));
        var buffer=new LogBuffer();while(reader.ReadLine() is string line)buffer.Append(line);
        return buffer.Text();
    }
    public static int Progress(string text){
        var m=Regex.Match(text,@"(?<![\d.])(\d{1,3})(?:\.\d+)?\s*%",RegexOptions.RightToLeft);
        return m.Success&&int.TryParse(m.Groups[1].Value,out var n)&&n<=100?n:-1;
    }
}

internal sealed partial class StreamRequest : IDisposable {
    public volatile string Page="",Zoom="";
    public volatile MiniSource? Visible;
}
internal sealed partial class Bridge {
    volatile JobInfo[] jobs=[];
    readonly ConcurrentDictionary<string,MiniSource> sources=new();
    public void Prune(){
        foreach(var (id,s) in sources)if(Lookup(id)?.Kind!=s.Kind||Lookup(id)?.Guard==true)sources.TryRemove(id,out _);
    }
    public void Revoke(){AllowAudio=false;sources.Clear();}
    public MiniSource? Source(Pad k)=>sources.TryGetValue(k.Id,out var s)&&s.Kind==k.Kind?s:null;
    public void Share(Pad k,MiniSource? source){
        sources.TryRemove(k.Id,out _);
        if(source!=null&&!Locked&&!k.Guard)sources[k.Id]=source;
    }
    void Pointer(StreamRequest stream,string value){
        var a=value.Split(',');
        if(a.Length==4&&a[3]=="up"){stream.Release();return;}
        if(a.Length!=4||Locked||stream.Page!=current||stream.Zoom!=a[0]||!int.TryParse(a[1],out var x)||!int.TryParse(a[2],out var y)||
            !sources.TryGetValue(a[0],out var source)||!ReferenceEquals(stream.Visible,source)||!Ui(()=>Current().Keys.Any(k=>!k.Guard&&k.Kind=="screen"&&k.Id==a[0])))throw new Exception("화면을 다시 열어 주세요.");
        stream.Touch(source,x,y,a[3]);
    }
    Task<int>? progressCheck;
    readonly ConcurrentDictionary<string,(long Time,int Percent)> progressValues=new();
    async Task<int> ProgressFor(MiniSource source,CancellationToken ct){
        if(progressValues.TryGetValue(source.Target,out var value)&&Environment.TickCount64-value.Time<2500)return value.Percent;
        if(progressCheck is {IsCompleted:false})return -1;
        progressCheck=Task.Run(source.Progress,ct);
        try{
            var percent=await progressCheck.WaitAsync(TimeSpan.FromMilliseconds(150),ct);
            progressValues[source.Target]=(Environment.TickCount64,percent);return percent;
        }catch{return -1;}
    }
    async Task StreamLoop(WebSocket ws,StreamRequest request,CancellationToken ct){
        var cameras=new Dictionary<MiniSource,CameraFeed>();
        var pending=new Dictionary<MiniSource,Task<string>>();
        var agents="";long next=0;
        var log=ActivityLog.Load();object? timeline=null;long summaryDue=0;
        var workers=new Dictionary<string,Task>();
        try{
            while(!ct.IsCancellationRequested){
                string page=request.Page,zoom=request.Zoom;
                if(!Locked&&Environment.TickCount64>=next&&Ui(()=>data.Pages.Any(p=>p.Keys.Any(k=>!k.Guard&&(k.Kind=="agents"||k.Badge is "jobs" or "alerts"))))){
                    jobs=AgentStatus.Jobs();log.Sample(jobs);timeline=log.Snapshot(jobs);agents=AgentStatus.Summary(jobs);next=Environment.TickCount64+4000;
                }
                Pad[] keys=page==current&&!Locked?Ui(()=>Current().Keys.Where(k=>!k.Guard&&k.Kind is "agents" or "camera" or "screen" or "tail").ToArray()):[];
                foreach(var s in cameras.Keys.Where(s=>!keys.Any(k=>(zoom==""||zoom==k.Id)&&ReferenceEquals(Source(k),s))).ToArray()){
                    cameras[s].Dispose();cameras.Remove(s);
                }
                if(zoom=="")request.Visible=null;
                foreach(var stale in pending.Where(x=>x.Value.IsCompleted).Select(x=>x.Key).ToArray())pending.Remove(stale);
                foreach(var k in keys){
                    if(zoom!=""&&zoom!=k.Id&&k.Kind=="camera")continue;
                    var source=Source(k);bool large=zoom==k.Id;
                    if(source is {Kind:"screen",Window:not null,Reconnect:true}&&source.Closed()){
                        var match=DesktopWindows.List().Where(w=>string.Equals(w.Slot.File,source.Window.Slot.File,StringComparison.OrdinalIgnoreCase)).ToArray();
                        if(match.Length==1)sources.TryUpdate(k.Id,source with{Window=match[0],Target=match[0].Key,Control=false},source);
                        source=Source(k);
                    }
                    if(source is {Kind:"screen"}&&request.Avc&&File.Exists(VideoPipe.Exe)&&!request.Failed.ContainsKey(k.Id)){
                        if(!workers.TryGetValue(k.Id,out var worker)||worker.IsCompleted)
                            workers[k.Id]=Task.Run(()=>Video(ws,request,page,k,source,large,ct),ct);
                        continue;
                    }
                    string text="",jpeg="";int progress=-1;
                    try{
                        if(k.Kind=="agents"){
                            if(Environment.TickCount64<summaryDue&&keys.Count(t=>t.Kind=="agents")==1)continue;
                            text=agents;summaryDue=Environment.TickCount64+1000;
                        }else if(source==null)text="PC에서 소스 선택";
                        else if(k.Kind=="tail"){
                            text=source.Target.StartsWith("job:")?dash.Log(source.Target[4..]):LogBuffer.Tail(source.Target);
                            progress=LogBuffer.Progress(text);
                            if(text=="")text="출력 대기 중";
                        }else if(k.Kind=="screen"){
                            if(!pending.TryGetValue(source,out var job)){
                                if(pending.Count>=4)throw new Exception();
                                pending[source]=job=Task.Run(()=>source.Capture(large?1152:384),ct);
                            }
                            try{jpeg=await job.WaitAsync(TimeSpan.FromMilliseconds(900),ct);}
                            finally{if(job.IsCompleted)pending.Remove(source);}
                            if(source.Window!=null)progress=await ProgressFor(source,ct);
                            if(large&&request.Zoom==k.Id)request.Visible=source;
                        }else{
                            if(!cameras.TryGetValue(source,out var camera)){
                                cameras[source]=camera=new CameraFeed();
                                await camera.Open(source.Target).WaitAsync(TimeSpan.FromSeconds(5),ct);
                            }
                            jpeg=await camera.Frame(large?960:384).WaitAsync(TimeSpan.FromSeconds(2),ct);
                            if(jpeg=="")text="카메라 준비 중";
                        }
                    }catch(OperationCanceledException)when(ct.IsCancellationRequested){return;}
                    catch{
                        if(large)request.Visible=null;
                        text="소스 또는 권한 확인";
                        if(source!=null&&cameras.Remove(source,out var failed)){failed.Dispose();sources.TryRemove(new KeyValuePair<string,MiniSource>(k.Id,source));}
                    }
                    if(Locked||page!=current||page!=request.Page||!ReferenceEquals(source,Source(k)))continue;
                    await Send(ws,new{v=1,type="live",page,id=k.Id,text,jpeg,progress,canListen=AllowAudio,history=k.Kind=="agents"&&large?timeline:null,tasks=k.Kind=="agents"?jobs:null,forecast=k.Kind=="agents"?Forecast():null,control=source?.Control==true&&large&&jpeg!=""},ct);
                }
                foreach(var id in workers.Where(x=>x.Value.IsCompleted).Select(x=>x.Key).ToArray())workers.Remove(id);
                await Task.Delay(workers.Count>0?240:zoom!=""?300:keys.Any(k=>k.Kind is "screen" or "camera")?600:950,ct);
            }
        }finally{foreach(var camera in cameras.Values)camera.Dispose();}
    }
}
