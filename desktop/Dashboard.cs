using System.Management;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;
using System.Collections.Concurrent;
namespace FlowDeck;

internal sealed class Dashboard(Studio data){
    public static readonly Dictionary<string,string> Kinds=new(){
        ["cycle"]="다중 페이지 버튼",["light"]="태블릿 밝기",["timer"]="카운트다운",["cancel"]="매크로 중지",["agents"]="AI 에이전트",["screen"]="창 · 화면",["camera"]="웹캠",["tail"]="로그 · 진행률",["windows"]="실행 중인 창",["recent"]="최근 프로그램",["projects"]="프로젝트 폴더",["usb"]="USB · COM",["android"]="ADB 기기",
        ["repo"]="Git 상태",["remote"]="SSH 상태",["models"]="로컬 AI",["local"]="개발 서버",["build"]="빌드",["workspace"]="작업 환경",["divider"]="구분선",["battery"]="태블릿 배터리",["uptime"]="PC 가동 시간"};
    static readonly HttpClient http=new(new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false}){Timeout=TimeSpan.FromSeconds(3),MaxResponseContentBufferSize=1024*1024};
    internal readonly ConcurrentQueue<string> Messages=new();
    readonly List<string> recent=[];
    public void Record(Pad k){
        if(k.Kind!="launch")return;
        lock(recent){recent.Remove(k.Id);recent.Insert(0,k.Id);if(recent.Count>24)recent.RemoveAt(24);}
    }
    readonly ConcurrentDictionary<string,LogBuffer> logs=new();
    public string Log(string id)=>logs.GetValueOrDefault(id)?.Text()??"";
    readonly ConcurrentDictionary<string,Process> running=new();
    readonly ConcurrentDictionary<string,string> status=new();
    readonly Dictionary<string,string> icons=new(StringComparer.OrdinalIgnoreCase);
    string Icon(string path){
        if(icons.Count>128)icons.Clear();
        if(!icons.TryGetValue(path,out var s))icons[path]=s=Apps.Icon(path);
        return s;
    }
    internal static string[] Usb(){
        using var query=new ManagementObjectSearcher("SELECT Name FROM Win32_PnPEntity WHERE (PNPClass='Ports' OR DeviceID LIKE 'USB%') AND ConfigManagerErrorCode=0");
        using var devices=query.Get();
        return devices.Cast<ManagementObject>().Select(x=>x["Name"]?.ToString()??"").Where(n=>n!="").Distinct().OrderByDescending(n=>n.Contains("(COM")).Take(64).ToArray();
    }
    static async Task<string> Read(string file,string[] args,CancellationToken ct,int seconds=10){
        var info=new ProcessStartInfo(file){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8};
        foreach(var a in args)info.ArgumentList.Add(a);
        using var p=Process.Start(info)??throw new Exception("도구 실행 실패");
        p.StandardInput.Close();
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(seconds));
        using var reg=timeout.Token.Register(()=>{try{p.Kill(true);}catch{}});
        var stdout=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync(timeout.Token);await stderr;
        if(p.ExitCode!=0)throw new Exception("로그인 및 경로를 확인하세요.");
        return (await stdout).Trim();
    }
    async Task<(string serial,string label)[]> Adb(CancellationToken ct){
        var lines=await Read(data.Adb,["devices","-l"],ct);
        return lines.Split('\n').Where(l=>Regex.IsMatch(l,@"^\S+\s+device\s")).Select(l=>{
            var serial=l.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries)[0];
            var model=Regex.Match(l,@"model:(\S+)").Groups[1].Value;
            return (serial,model+" · "+serial);
        }).ToArray();
    }
    static async Task<string> Git(string folder,CancellationToken ct){
        if(!Directory.Exists(folder))return "저장소를 지정하세요.";
        var raw=await Read("git.exe",["--no-optional-locks","-C",folder,"status","--porcelain=v1","-b"],ct);
        var lines=raw.Split('\n',StringSplitOptions.TrimEntries);
        var files=lines.Skip(1).Where(x=>x.Length>2).Select(x=>x[2..].Trim()).ToArray();
        return lines[0].TrimStart('#',' ')+$" · 변경 {files.Length}개"+(files.Length==0?"":"\n커밋 초안 · "+string.Join(", ",files.Take(3).Select(Path.GetFileName))+(files.Length>3?" 외 "+(files.Length-3)+"개":"")+" 수정");
    }
    static async Task<string> Models(CancellationToken ct){
        var list=new List<string>();
        try{
            using var doc=JsonDocument.Parse(await http.GetStringAsync("http://127.0.0.1:11434/api/ps",ct));
            foreach(var m in doc.RootElement.GetProperty("models").EnumerateArray())
                list.Add($"{m.GetProperty("name").GetString()} · VRAM {m.GetProperty("size_vram").GetInt64()/1073741824d:F1} GB");
            if(list.Count==0)list.Add("Ollama · 로드된 모델 없음");
        }catch{}
        try{
            var metrics=await http.GetStringAsync("http://127.0.0.1:8080/metrics",ct);
            var speed=Regex.Match(metrics,@"(?m)^llamacpp:predicted_tokens_seconds\s+([0-9.]+)");
            if(speed.Success)list.Add("llama.cpp · "+speed.Groups[1].Value+" tok/s");
        }catch{}
        return list.Count>0?string.Join("\n",list):"로컬 AI 응답 없음";
    }
    static bool PortOpen(int port)=>port>0&&IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(x=>x.Port==port);
    public object[] States(Pad[] keys)=>keys.Where(k=>Kinds.ContainsKey(k.Kind)).Select(k=>(object)new{id=k.Id,
        text=k.Kind=="local"?(k.Port==0?"포트 설정 필요":PortOpen(k.Port)?$"포트 {k.Port} · 사용 중":$"포트 {k.Port} · 대기"):status.GetValueOrDefault(k.Id,k.Kind switch{"build" when k.Value==""=>"실행 파일 설정","remote" when k.Value==""=>"호스트 설정","projects" when k.Value==""=>"폴더 설정","repo" when k.Value==""=>"저장소 설정",_=>""}),
        progress=k.Kind is "build" or "local"?LogBuffer.Progress(Log(k.Id)):-1,owned=running.ContainsKey(k.Id)}).ToArray();
    public async Task Monitor(Func<Pad[]> current,CancellationToken ct){
        while(!ct.IsCancellationRequested){
            var keys=current();
            foreach(var k in keys){
                try{
                    if(k.Kind=="remote"&&k.Value=="")status[k.Id]="호스트 설정";
                    if(k.Kind=="repo")status[k.Id]=await Git(k.Value,ct);
                    if(k.Kind=="models")status[k.Id]=await Models(ct);
                    if(k.Kind=="remote"&&Regex.IsMatch(k.Value,@"^[a-zA-Z0-9][a-zA-Z0-9_.@-]{0,127}$")){
                        var text=await Read(Path.Combine(Environment.SystemDirectory,"OpenSSH","ssh.exe"),
                            ["-o","BatchMode=yes","-o","ConnectTimeout=4","-o","StrictHostKeyChecking=yes","-o","ClearAllForwardings=yes",k.Value,
                            "uptime; LC_ALL=C top -bn1 | grep -m1 'Cpu(s)' ; free -m | head -2; awk '{print $1/1000}' /sys/class/thermal/thermal_zone0/temp 2>/dev/null || true"],ct);
                        status[k.Id]=text[..Math.Min(text.Length,400)];
                    }
                }catch{status[k.Id]="연결 또는 설정 확인";}
            }
            var ids=keys.Select(k=>k.Id+k.Value).ToArray();
            for(int i=0;i<15;i++){
                await Task.Delay(1000,ct);
                if(!current().Select(k=>k.Id+k.Value).SequenceEqual(ids))break;
            }
        }
    }
    public async Task<string> Start(Pad pad,CancellationToken ct){
        if(pad.Kind=="remote")return await new Commands(data,_=>{}).Run("ssh",pad.Value,ct);
        if(pad.Kind is not ("local" or "build"))throw new InvalidOperationException();
        if(!Apps.Valid(pad.Value)||!pad.Value.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))throw new Exception("PC에서 실행 파일을 선택하세요.");
        if(pad.Kind=="local"&&(pad.Port is <1 or >65535||PortOpen(pad.Port)))throw new Exception("포트를 확인하세요. 다른 프로그램은 종료하지 않습니다.");
        var info=new ProcessStartInfo(pad.Value){UseShellExecute=false,CreateNoWindow=true,Arguments=pad.Args,WorkingDirectory=Path.GetDirectoryName(pad.Value)!};
        if(Directory.Exists(pad.Working))info.WorkingDirectory=pad.Working;
        var p=new Process{StartInfo=info};
        if(!running.TryAdd(pad.Id,p)){p.Dispose();throw new Exception("이미 실행 중입니다.");}
        try{
            var output=new LogBuffer();
            info.RedirectStandardOutput=info.RedirectStandardError=true;
            p.OutputDataReceived+=(_,e)=>output.Append(e.Data);p.ErrorDataReceived+=(_,e)=>output.Append(e.Data);
            if(!p.Start())throw new Exception();
            logs[pad.Id]=output;p.BeginOutputReadLine();p.BeginErrorReadLine();
            status[pad.Id]=pad.Kind=="build"?"빌드 중":"시작 중";
            _=Watch(p,pad);return status[pad.Id];
        }catch{running.TryRemove(pad.Id,out _);p.Dispose();throw;}
    }
    async Task Watch(Process p,Pad pad){
        try{await p.WaitForExitAsync();status[pad.Id]=p.ExitCode==0?"완료":"실패 · "+p.ExitCode;}
        catch{status[pad.Id]="상태 확인 실패";}
        finally{
            if(pad.Kind=="build")Messages.Enqueue(pad.Name+" · "+status.GetValueOrDefault(pad.Id,"빌드 종료"));
            running.TryRemove(pad.Id,out _);p.Dispose();
        }
    }
    public void Stop(Pad pad){
        if(pad.Kind!="local"||!running.TryGetValue(pad.Id,out var p)||p.HasExited)throw new Exception("Flow Deck이 시작한 서버만 종료할 수 있습니다.");
        p.Kill(true);
    }
    public async Task<object> Panel(Pad k,Pad[] all,CancellationToken ct){
        var rows=new List<object>();
        void Row(string key,string name,string icon="",string hint="")=>rows.Add(new{key,name,icon,hint});
        switch(k.Kind){
            case "windows":
                foreach(var w in DesktopWindows.List())Row(w.Key,w.Title,Icon(w.Slot.File),Path.GetFileNameWithoutExtension(w.Slot.File));break;
            case "recent":
                lock(recent)foreach(var id in recent)if(all.FirstOrDefault(x=>x.Id==id&&x.Kind=="launch") is {} a)Row(id,a.Name,Icon(a.Value));break;
            case "projects":foreach(var d in Projects(k))Row(Path.GetFileName(d),Path.GetFileName(d));break;
            case "usb":foreach(var name in Usb())Row("",name);break;
            case "android":
                foreach(var (serial,label) in (await Adb(ct)).Take(12)){
                    string hint="";
                    try{hint="배터리 "+Regex.Match(await Read(data.Adb,["-s",serial,"shell","dumpsys","battery"],ct),@"level:\s*(\d+)").Groups[1].Value+"%";}catch{}
                    Row(serial,label,"",hint);
                }break;
            default:throw new Exception("지원하지 않는 패널입니다.");
        }
        return new{v=1,type="panel",id=k.Id,rows,apk=k.Kind=="android"&&File.Exists(k.Value)?Path.GetFileName(k.Value):""};
    }
    static IEnumerable<string> Projects(Pad k)=>Directory.Exists(k.Value)?Directory.EnumerateDirectories(k.Value,"*",new System.IO.EnumerationOptions{AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.Hidden,IgnoreInaccessible=true}).Take(150).OrderBy(x=>x):[];
    public async Task<string> Pick(Pad k,string key,string op,Pad[] all,CancellationToken ct){
        switch(k.Kind){
            case "windows":
                var win=DesktopWindows.List().FirstOrDefault(x=>x.Key==key)??throw new Exception("목록을 새로 고치세요.");
                await DesktopWindows.Control(win,op,ct);break;
            case "recent":
                var pad=all.FirstOrDefault(x=>x.Id==key&&x.Kind=="launch")??throw new Exception("삭제된 버튼입니다.");
                lock(recent)if(!recent.Contains(key))throw new InvalidDataException();
                if(!AppWindows.Activate(pad.Value)&&Apps.Valid(pad.Value))Commands.Open(pad.Value);break;
            case "projects":Commands.Open(Projects(k).First(d=>Path.GetFileName(d)==key));break;
            case "android":
                if(!(await Adb(ct)).Any(x=>x.serial==key))throw new Exception("기기 연결을 확인하세요.");
                if(op=="install"&&File.Exists(k.Value)&&k.Value.EndsWith(".apk",StringComparison.OrdinalIgnoreCase)){
                    var answer=await Read(data.Adb,["-s",key,"install","-r",k.Value],ct,120);
                    if(!answer.Contains("Success"))throw new Exception("설치 실패");return "APK 설치 완료";
                }
                if(op!="shot")throw new InvalidOperationException();
                return await new Commands(new Studio{Adb=data.Adb,Serial=key},_=>{}).Adb("screenshot",ct);
            default:throw new InvalidOperationException();
        }
        return "";
    }
}
