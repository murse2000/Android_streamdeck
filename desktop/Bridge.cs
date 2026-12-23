using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using System.Net.WebSockets;
using System.Threading.Channels;
namespace FlowDeck;

internal sealed partial class Bridge(Studio data) {
    readonly System.Collections.Concurrent.ConcurrentDictionary<string,bool> busyPlugins=new();
    readonly FlowDeckStore store=new();
    readonly Devices devices=new();
    readonly Dashboard dash=new(data);
    public readonly DirectUsage Usage=new(data);
    readonly SemaphoreSlim sends=new(1,1);
    WebApplication? host;
    WebSocket? client;
    DeckIdentity? identity;
    string token="";
    int restoring;
    volatile string current=data.Active;
    volatile bool dirty=true;
    public volatile bool Preview;
    public volatile bool Locked;
    public volatile string Battery="";
    string lastOutput="";bool wasPresent;
    public string? Frame;
    readonly System.Collections.Concurrent.ConcurrentDictionary<string,bool> toggles=new();
    public void ResetLayout(){history.Clear();toggles.Clear();lights.Clear();timers.Clear();CancelSequence();Revoke();Apply(data.Active);}
    Pad? Lookup(string id)=>data.Pages.SelectMany(p=>p.Keys).FirstOrDefault(k=>k.Id==id);
    async Task<string> Execute(Commands cmd,string action,string value,CancellationToken ct){
        var pair=value.Split(':',2);
        var k=Ui(()=>Current().Keys.FirstOrDefault(k=>k.Id==pair[0]))??throw new Exception("배치가 변경되었습니다.");
        if(Locked||k.Guard)throw new Exception("잠금을 해제하세요.");
        var extra=k.Extra;
        string target=action switch{"left"=>extra?.Left??"","right"=>extra?.Right??"","up"=>extra?.Up??"","down"=>extra?.Down??"","double"=>k.DoubleTap,"hold"=>k.Hold,_=>""};
        if(action=="cycle"&&k.Kind=="cycle"&&pair.Length==2&&k.Cycle?.Contains(pair[1])==true)target=pair[1];
        if(action=="project"){
            if(k.Kind!="launch"||!(k.DoubleTap=="@projects"||k.Hold=="@projects")||pair.Length!=2||
                !int.TryParse(pair[1],out var index)||index<0||k.Projects==null||index>=k.Projects.Length||
                !Directory.Exists(k.Projects[index])||!Apps.Valid(k.Value))throw new Exception("프로젝트 경로를 확인하세요.");
            var start=new ProcessStartInfo(k.Value){UseShellExecute=true};start.ArgumentList.Add(k.Projects[index]);
            using var launched=Process.Start(start);return "";
        }
        if(action!="run"&&target=="")throw new Exception("등록되지 않은 동작입니다.");
        if(target=="@new"&&k.Kind=="launch")return await cmd.Run("launch",k.Value,ct);
        if(action=="run"&&extra is {When.Length:>0,Then.Length:>0}&&Ui(()=>Lookup(extra.When)) is {Kind:"launch"} app&&AppWindows.Find(app.Value).running)target=extra.Then;
        bool toggle=action=="run"&&target==""&&k.Alternate!="";
        bool on=toggles.GetValueOrDefault(k.Id);
        if(toggle&&on)target=k.Alternate;
        var pad=target==""?k:Ui(()=>Lookup(target))??throw new Exception("연결된 버튼이 삭제되었습니다.");
        if(pad.Guard||action=="cycle"&&!CanCycle(pad))throw new Exception("실행할 수 없는 버튼입니다.");
        if(pad.Kind=="lock"&&target!="")throw new Exception("잠금은 직접 실행하세요.");
        void Done(){
            if(toggle)toggles[k.Id]=!on;
            if(extra is {Link.Length:>0})lights.AddOrUpdate(extra.Link,true,(_,b)=>!b);
        }
        if(pad.Kind=="plugin"){
            var plug=Ui(()=>{
                var raw=SecretStore.Unprotect(data.Bindings.GetValueOrDefault(pad.Value));
                var entry=raw==null?null:JsonSerializer.Deserialize<Integration>(raw);
                return entry!=null&&data.Extensions.Contains(entry.Provider)?entry:null;
            })??throw new Exception("PC에서 플러그인을 연결하거나 활성화하세요.");
            if(!busyPlugins.TryAdd(pad.Value,true))throw new Exception("플러그인 실행 중");
            _=Task.Run(async ()=>{
                try{var msg=await plug.Invoke(data,ct);Done();Trace(plug.Provider+" · 완료");if(msg!="")dash.Messages.Enqueue(msg);}
                catch(Exception ex){string msg=plug.Provider+" · "+(ex.GetType()==typeof(Exception)?ex.Message:"실행 실패 · 설정 확인");Trace(msg);dash.Messages.Enqueue(msg);}
                finally{busyPlugins.TryRemove(pad.Value,out _);}
            });
            return "플러그인 실행 시작";
        }
        if(pad.Kind=="cancel"){CancelSequence();return "매크로 중지";}
        if(pad.Kind=="timer"){
            if(!timers.TryRemove(pad.Id,out _))timers[pad.Id]=Environment.TickCount64+Duration(pad)*1000L;
            Done();return "";
        }
        if(pad.Kind=="macro"){StartSequence(cmd,pad,ct,Done);return "매크로 시작";}
        if(pad.Kind=="workspace"){
            var space=pad.Space??throw new Exception("PC에서 작업 환경을 저장하세요.");
            if(Interlocked.Exchange(ref restoring,1)!=0)throw new Exception("작업 환경 복원 중입니다.");
            _=Task.Run(async ()=>{
                try{dash.Messages.Enqueue(await DesktopWindows.Restore(space,data,Select,ct));}
                catch(OperationCanceledException){}catch(Exception ex){dash.Messages.Enqueue("복원 중단 · "+ex.Message);}
                finally{Interlocked.Exchange(ref restoring,0);}
            });
            Done();return "작업 환경 복원 중";
        }
        if(pad.Kind is "local" or "build" or "remote"){var note=await dash.Start(pad,ct);Done();return note;}
        string result=pad.Kind=="launch"&&pad.Smart&&AppWindows.Activate(pad.Value)?"":await cmd.Run(pad.Kind,pad.Value,ct);
        dash.Record(pad);Done();
        return result;
    }
    public string Status=>client?.State==WebSocketState.Open?"연결됨":host==null?"서버 꺼짐":"연결 대기";
    public string Fingerprint=>identity?.Fingerprint??"";
    public string Qr=>FlowDeckQr.CreatePayload($"{data.Address}:{data.Port}",Fingerprint,token);
    public bool Running=>host!=null;
    public bool LocalOnly {get;private set;}
    public bool HasAddress()=>System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().Any(n=>n.OperationalStatus==System.Net.NetworkInformation.OperationalStatus.Up&&n.GetIPProperties().UnicastAddresses.Any(x=>x.Address.ToString()==data.Address));
    public void Rotate()=>token=store.IssueToken();
    public event Action? Moved;
    public void Apply(string page=""){
        if(page!="")current=page;
        Interlocked.Increment(ref revision);dirty=true;
    }
    public async Task Start(){
        if(Running)return;
        identity??=store.LoadOrCreateIdentity();token=store.LoadToken()??store.IssueToken();
        var b=WebApplication.CreateSlimBuilder(new WebApplicationOptions{Args=[]});
        b.Logging.ClearProviders();
        bool dual=data.Address!="127.0.0.1"&&data.UsbFallback;
        LocalOnly=dual&&!HasAddress();
        b.WebHost.ConfigureKestrel(o=>{
            if(!LocalOnly)o.Listen(IPAddress.Parse(data.Address),data.Port,l=>l.UseHttps(identity.Certificate));
            if(dual)o.Listen(IPAddress.Loopback,data.Port,l=>l.UseHttps(identity.Certificate));
        });
        var app=b.Build();app.UseWebSockets();app.MapGet("/deck",Handle);
        try{await app.StartAsync();host=app;}catch{await app.DisposeAsync();throw;}
    }
    public async Task Stop(){
        client?.Abort();
        var h=host;host=null;
        if(h!=null){using var timeout=new CancellationTokenSource(4000);try{await h.StopAsync(timeout.Token);}finally{await h.DisposeAsync();}}
    }
    async Task Send(WebSocket ws,object body,CancellationToken ct){
        var bytes=JsonSerializer.SerializeToUtf8Bytes(body);
        await sends.WaitAsync(ct);
        try{await ws.SendAsync(bytes,WebSocketMessageType.Text,true,ct);}finally{sends.Release();}
    }
    static async Task<JsonDocument> Receive(WebSocket ws,CancellationToken ct){
        var buf=new byte[8192];var n=0;
        do{
            if(n==buf.Length){if(n>=524288)throw new InvalidDataException();Array.Resize(ref buf,n*2);}
            var part=await ws.ReceiveAsync(new ArraySegment<byte>(buf,n,buf.Length-n),ct);
            if(part.MessageType!=WebSocketMessageType.Text)throw new EndOfStreamException();
            n+=part.Count;
            if(part.EndOfMessage)return JsonDocument.Parse(buf.AsMemory(0,n));
        }while(true);
    }
    static T Ui<T>(Func<T> f)=>System.Windows.Application.Current.Dispatcher.Invoke(f);
    Page Current()=>data.Pages.FirstOrDefault(p=>p.Id==current)??data.Pages.First();
    readonly System.Collections.Concurrent.ConcurrentStack<string> history=new();
    void Select(string name){
        if(name==".."){
            if(history.TryPop(out var parent))Apply(parent);
            else Apply(Ui(()=>data.Pages.First(p=>!p.Folder).Id));
            return;
        }
        var id=Ui(()=>data.Pages.FirstOrDefault(p=>p.Id==name||p.Name==name)?.Id);
        if(id==null)throw new Exception("프로필을 찾을 수 없습니다.");
        if(Ui(()=>data.Pages.First(p=>p.Id==id).Folder)){if(history.Count>=30)history.Clear();history.Push(current);}else history.Clear();
        Apply(id);
    }
    internal Pad? DesignPreview;
    internal (string Id,CanvasStyle Style)? CanvasPreview;
    internal void InvalidatePreview()=>dirty=true;
    object Board(){
        var p=Current();
        return new {v=1,type="board",page=p.Id,cols=p.Columns,rows=p.Rows,wall=p.Background,style=JsonSerializer.SerializeToElement(CanvasPreview is {} draft&&draft.Id==p.Id?draft.Style:p.Style,Studio.Json),revision,folder=p.Folder,name=p.Name,pinned=data.Pinned,auto=data.Auto,
            profiles=data.Pages.Where(b=>!b.Folder).Select(b=>new{id=b.Id,name=b.Name}).ToArray(),
            tiles=p.Keys.Select(k=>new{id=k.Id,name=k.Name,kind=k.Kind,dynamic=Dynamic(k),glow=k.Glow,gradient=k.Gradient,icon=k.Icon,tone=k.Tone,
                x=k.X,y=k.Y,w=k.W,h=k.H,fx=k.Fx,fy=k.Fy,side=k.Side,align=k.Align,swipe=k.Extra?.Swipe==true,seconds=Duration(k),image=k.Image,repeat=k.Repeat,liveGif=k.LiveGif,
                twice=k.DoubleTap=="@projects"?2:k.DoubleTap!=""?1:0,hold=k.Hold=="@projects"?2:k.Hold!=""?1:0,
                projects=k.Kind=="launch"?k.Projects?.Select(x=>new DirectoryInfo(x).Name).ToArray():null,
                alternate=k.Alternate!=""&&Lookup(k.Alternate) is {} alt?new{name=alt.Name,icon=alt.Icon,tone=alt.Tone}:null,value=k.Kind is "transport" or "appVolume" or "output" or "preset"?k.Value:k.Kind=="launch"&&k.Value.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?Path.GetFileNameWithoutExtension(k.Value):""}).ToArray()};
    }
    async Task Levels(WebSocket ws,CancellationToken ct){
        using var meter=new PeakReader();
        int tick=0;
        while(!ct.IsCancellationRequested){
            if(tick%20==0)meter.Bind();
            await Send(ws,meter.Sample(),ct);
            tick++;await Task.Delay(125,ct);
        }
    }
    async Task Push(WebSocket ws,CancellationToken ct){
        using var recording=new Recording();
        int count=0;string previous="";object metrics=new{};object media=new{};SoundLevel[] mixer=[];OutputChoice[] outputs=[];
        while(!ct.IsCancellationRequested){
            var fg=Commands.Foreground();
            if(fg!="" && fg!=previous){
                previous=fg;
                var match=Ui(()=>restoring==0&&data.Auto&&!data.Pinned?data.Pages.FirstOrDefault(p=>!p.Folder&&p.App!=""&&
                    p.App.Split(',',StringSplitOptions.TrimEntries).Any(n=>string.Equals(n,fg,StringComparison.OrdinalIgnoreCase)||string.Equals(n,fg+".exe",StringComparison.OrdinalIgnoreCase)))?.Id:null);
                if(match!=null)Apply(match);
            }
            if(count%2==0 && count!=0){
                if(count%6==0||Ui(()=>Current().Keys.Any(k=>k.Kind is "stats" or "gpu" or "network" or "disk" or "uptime")))try{metrics=devices.Metrics();}catch{}
                try{media=await devices.Now().WaitAsync(TimeSpan.FromSeconds(2),ct);}catch{}

            }
            try{mixer=AudioCenter.Sessions();}catch{mixer=[];}
            if(count%4==0)try{outputs=AudioCenter.Outputs();}catch{outputs=[];}
            if(lastOutput!=data.AutoOutput){lastOutput=data.AutoOutput;wasPresent=outputs.Any(o=>o.id==lastOutput);}
            bool present=outputs.Any(o=>o.id==lastOutput);
            if(!wasPresent&&present&&lastOutput!="")try{AudioCenter.SelectOutput(lastOutput);}catch{}
            wasPresent=present;
            var presets=Ui(()=>AudioCenter.Slots.Select(name=>new{name,saved=data.AudioPresets.ContainsKey(name)}).ToArray());
            if(dirty){
                dirty=false;
                await Send(ws,Ui(Board),ct);
            }
            devices.Audio.TryGetPlayback(out int volume);devices.Audio.TryGetMicMuted(out bool micMuted);
            var playing=JsonSerializer.SerializeToElement(media).TryGetProperty("playing",out var playingNode)&&playingNode.GetBoolean();
            devices.Audio.ReadMute(0,out var silent);
            var keys=Ui(()=>Current().Keys.ToArray());
            var active=new List<string>();var focused=new List<string>();
            var appStates=new Dictionary<string,(bool running,bool focused,IntPtr handle)>(StringComparer.OrdinalIgnoreCase);
            foreach(var k in keys.Where(k=>k.Kind=="launch")){
                var state=appStates.TryGetValue(k.Value,out var cached)?cached:appStates[k.Value]=AppWindows.Find(k.Value);
                if(state.running)active.Add(k.Id);
                if(state.focused)focused.Add(k.Id);
            }
            var obs=recording.Read(keys.Any(k=>k.Kind=="obs"),data.ObsSecret);
            var switched=keys.Where(k=>k.Alternate!=""&&toggles.GetValueOrDefault(k.Id)).Select(k=>k.Id).ToArray();
            while(dash.Messages.TryDequeue(out var note))await Send(ws,new{v=1,type="ack",ok=true,id=0,result=note},ct);
            await Send(ws,new{v=1,type="state",probe=count%5==0?Environment.TickCount64:0,studio=true,jobs=jobs.Count(j=>j.state=="작업 중"),alerts=jobs.Count(j=>j.state is "승인 대기" or "오류" or "응답 지연"),clocks=Clocks(keys),lit=keys.Where(k=>lights.GetValueOrDefault(k.Id)).Select(k=>k.Id).ToArray(),sequence=sequence!=null,volume,micMuted,playing,focus=false,usage=Usage.Snapshot,metrics,locked=Locked&&data.ClockOnLock,tempLimit=data.TemperatureLimit,quotaLimit=data.QuotaLimit,tools=dash.States(keys),media,mixer,outputs,presets,active,focused,switched,silent,obs,caps=Ui(()=>AppWindows.Caps),preview=Preview},ct);
            count++;await Task.Delay(550,ct);
        }
    }
    async Task Handle(HttpContext context){
        if(!context.WebSockets.IsWebSocketRequest || !FlowDeckStore.FixedTimeEquals(context.Request.Headers.Authorization.ToString(),"Bearer "+token)){
            context.Response.StatusCode=401;return;
        }
        using var ws=await context.WebSockets.AcceptWebSocketAsync();
        using var session=CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        var ct=session.Token;
        using var stream=new StreamRequest();
        Task? listen=null,live=null,push=null,levels=null,monitor=null;
        try{
            session.CancelAfter(6000);
            using var hello=await Receive(ws,ct);
            if(hello.RootElement.GetProperty("type").GetString()!="hello" || !hello.RootElement.TryGetProperty("studio",out _))return;
            session.CancelAfter(Timeout.Infinite);
            var previous=Interlocked.Exchange(ref client,ws);
            Route=context.Connection.LocalIpAddress?.Equals(IPAddress.Loopback)==true?"ADB · 루프백":"Wi-Fi · LAN";Ping=0;
            Trace(Route+" 연결");
            var instance=hello.RootElement.TryGetProperty("instance",out var nonce)&&Guid.TryParse(nonce.GetString(),out var g)?g:Guid.NewGuid();
            if(previous!=null&&!data.RestoreStreams)Revoke();
            previous?.Abort();
            dirty=true;
            if(hello.RootElement.TryGetProperty("v2",out _)){
                stream.Avc=hello.RootElement.TryGetProperty("avc",out _);
                listen=Task.Run(()=>Listen(ws,stream,ct),ct);
                live=Task.Run(()=>StreamLoop(ws,stream,ct),ct);
                _=live.ContinueWith(_=>ws.Abort(),TaskContinuationOptions.OnlyOnFaulted);
            }
            monitor=Task.Run(()=>dash.Monitor(()=>Ui(()=>Current().Keys.ToArray()),ct),ct);
            push=Task.Run(()=>Push(ws,ct),ct);
            if(hello.RootElement.TryGetProperty("audio",out _)){
                levels=Task.Run(()=>Levels(ws,ct),ct);
                _=levels.ContinueWith(_=>ws.Abort(),TaskContinuationOptions.OnlyOnFaulted);
            }
            _=push.ContinueWith(_=>ws.Abort(),TaskContinuationOptions.OnlyOnFaulted);
            var cmd=new Commands(data,Select);
            long last=0;
            while(ws.State==WebSocketState.Open){
                using var message=await Receive(ws,ct);var m=message.RootElement;
                if(m.GetProperty("type").GetString()=="preview"&&Preview){
                    Interlocked.Exchange(ref Frame,m.GetProperty("jpeg").GetString());continue;
                }
                if(m.GetProperty("type").GetString()!="action")continue;
                var id=m.GetProperty("id").GetInt64();if(client!=ws)break;
                if(id<=last||!Remember(instance,id)){Interlocked.Increment(ref Duplicates);continue;}last=id;
                var a=m.GetProperty("action").GetString();var v=m.GetProperty("value").GetString()??"";
                string? error=null;string result="";
                try{
                    switch(a){
                        case "echo":
                            if(long.TryParse(v,out var sent)&&Environment.TickCount64-sent is >=0 and <60000)Ping=(int)Math.Max(1,Environment.TickCount64-sent);
                            break;
                        case "videoAck":stream.Report(v);break;
                        case "videoFail":stream.Failed.TryAdd(v,true);break;
                        case "listen":stream.Listen=AllowAudio&&v!=""&&v==stream.Zoom;break;
                        case "display":stream.Listen=false;stream.Release();stream.Visible=null;stream.Page=v;stream.Zoom="";break;
                        case "zoom":stream.Listen=false;stream.Release();stream.Visible=null;stream.Zoom=v;break;
                        case "pointer":Pointer(stream,v);break;
                        case "focusAgent":result=await FocusAgent(v,ct);break;
                        case "cycle":result=await Execute(cmd,a,v,ct);break;
                        case "cancel":CancelSequence();result="매크로 중지";break;
                        case "battery":
                            if(v.Length<48&&System.Text.RegularExpressions.Regex.IsMatch(v,@"^[0-9% °C·충전중배터리.\-]+$"))Battery=v;
                            break;
                        case "panel":case "pick":case "stopServer":{
                            using var doc=JsonDocument.Parse(v);
                            var req=doc.RootElement;
                            string field(string n)=>req.TryGetProperty(n,out var t)?t.GetString()??"":"";
                            var k=Ui(()=>Current().Keys.FirstOrDefault(x=>x.Id==field("id")))??throw new InvalidOperationException("배치가 변경되었습니다.");
                            var all=Ui(()=>data.Pages.SelectMany(x=>x.Keys).ToArray());
                            if(a=="panel")await Send(ws,await dash.Panel(k,all,ct),ct);
                            else if(a=="stopServer")dash.Stop(k);
                            else result=await dash.Pick(k,field("key"),field("op"),all,ct);
                            break;
                        }
                        case "select":Select(v);break;
                        case "pin":Ui(()=>{data.Pinned=v=="1";data.Save();return true;});dirty=true;break;
                        case "move":
                            var parts=v.Split(',');
                            Ui(()=>{if(!Current().Move(parts[0],int.Parse(parts[1]),int.Parse(parts[2])))throw new Exception("빈 공간이 부족합니다.");
                                data.Save();Moved?.Invoke();Apply();return true;});dirty=true;break;
                        case "edit":case "place":Ui(()=>Edit(a,v));break;
                        case "left":case "right":case "up":case "down":case "double":case "hold":case "project":case "run":result=await Execute(cmd,a!,v,ct);break;
                        case "mix":var pair=v.Split(',');AudioCenter.Sessions(int.Parse(pair[0]),pair[1]=="mute"?0:int.Parse(pair[1]),pair[1]=="mute");break;
                        case "output":AudioCenter.SelectOutput(v);break;
                        case "savePreset":{
                            if(!AudioCenter.Slots.Contains(v))throw new Exception("프리셋 이름을 확인하세요.");
                            var captured=AudioCenter.Capture();
                            Ui(()=>{data.AudioPresets[v]=captured;data.Save();return true;});
                            result=v+" 프리셋 저장 완료";break;
                        }
                        case "preset":{
                            var preset=Ui(()=>data.AudioPresets.GetValueOrDefault(v))??throw new Exception("먼저 오디오 패널에서 프리셋을 저장하세요.");
                            AudioCenter.Restore(preset);result=v+" 적용 완료";break;
                        }
                        case "seek":if(!await devices.Seek(int.Parse(v)))throw new Exception("탐색할 수 없습니다.");break;
                        case "volume":case "transport":case "mic":result=await cmd.Run(a,v,ct);break;
                        default:throw new Exception("알 수 없는 동작입니다.");
                    }
                }catch(Exception ex){error=ex.Message;}
                if(a is "run" or "hold" or "double" or "left" or "right" or "up" or "down" or "cycle" or "project" or "cancel"||error!=null){
                    var label=Ui(()=>Lookup(v.Split(':')[0])?.Name)??a;
                    Trace(label+" · "+(error==null?"요청 성공":"실패 · "+error));
                }
                await Send(ws,new {v=1,type="ack",id,ok=error==null,error,result},ct);
            }
        }catch(Exception ex){Debug.WriteLine(ex.Message);}
        finally{
            session.Cancel();stream.Release();
            if(!data.RestoreStreams&&client==ws)Revoke();
            Interlocked.CompareExchange(ref client,null,ws);
            if(listen!=null)try{await listen;}catch{}
            if(live!=null)try{await live;}catch{}
            if(push!=null)try{await push;}catch{}
            if(monitor!=null)try{await monitor;}catch{}
            if(levels!=null)try{await levels;}catch{}
        }
    }
}
