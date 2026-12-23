using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Threading;
namespace FlowDeck;
internal sealed class Commands(Studio studio,Action<string> select) {
    readonly WindowsActionExecutor input=new();
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint id);
    [DllImport("user32.dll")]static extern bool LockWorkStation();
    [DllImport("user32.dll")]static extern bool MoveWindow(IntPtr win,int x,int y,int w,int h,bool repaint);
    [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr win,int mode);
    [DllImport("user32.dll")]static extern uint SendInput(uint count,Input[] input,int size);
    [StructLayout(LayoutKind.Explicit,Size=40)]struct Input{
        [FieldOffset(0)]public uint type;
        [FieldOffset(10)]public ushort scan;
        [FieldOffset(12)]public uint flags;
    }
    public static string Foreground(){
        try{GetWindowThreadProcessId(GetForegroundWindow(),out var pid);using var proc=Process.GetProcessById((int)pid);return proc.ProcessName;}
        catch{return "";}
    }
    static void Type(string value,CancellationToken ct){
        foreach(var c in value.Take(10000)){
            ct.ThrowIfCancellationRequested();if(c=='\r')continue;
            var ch=c=='\n'?'\r':c;
            if(SendInput(2,[new Input{type=1,scan=ch,flags=4},new Input{type=1,scan=ch,flags=6}],40)!=2)
                throw new Exception("입력 대상 창을 확인하세요.");
        }
    }
    public static Process Start(string exe,params string[] args){
        var start=new ProcessStartInfo(exe){UseShellExecute=false};
        foreach(var arg in args)start.ArgumentList.Add(arg);
        return Process.Start(start)??throw new Exception("실행할 수 없습니다.");
    }
    public static void Open(string path){
        using var process=Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
    }
    public async Task<string> Adb(string command,CancellationToken ct){
        if(!File.Exists(studio.Adb))throw new Exception("설정에서 adb.exe를 지정하세요.");
        var psi=new ProcessStartInfo(studio.Adb){RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true,UseShellExecute=false};
        if(studio.Serial!="" && command!="devices"){psi.ArgumentList.Add("-s");psi.ArgumentList.Add(studio.Serial);}
        var args=command switch{
            "devices"=>new[]{"devices","-l"},
            "logcat"=>["logcat","-d","-t","300"],
            "screenshot"=>["exec-out","screencap","-p"],
            "reverse"=>["reverse","tcp:"+studio.Port,"tcp:"+studio.Port],
            _=>throw new Exception("ADB 동작 오류")};
        foreach(var a in args)psi.ArgumentList.Add(a);
        using var p=Process.Start(psi)!;
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(12000);
        using var reg=timeout.Token.Register(()=>{try{p.Kill();}catch{}});
        var err=p.StandardError.ReadToEndAsync();
        using var buffer=new MemoryStream();await p.StandardOutput.BaseStream.CopyToAsync(buffer,timeout.Token);
        await p.WaitForExitAsync(timeout.Token);
        if(p.ExitCode!=0)throw new Exception((await err).Split('\n')[0]);
        if(command=="reverse")return "ADB 연결 준비 완료";
        if(command=="devices")return Encoding.UTF8.GetString(buffer.ToArray()).Replace("List of devices attached","").Trim() is {Length:>0} text ? text : "기기 없음";
        var path=Path.Combine(Studio.Root,$"{command}-{DateTime.Now:yyyyMMdd-HHmmss}."+(command=="logcat"?"txt":"png"));
        File.WriteAllBytes(path,buffer.ToArray());Open(path);return Path.GetFileName(path);
    }
    public async Task<string> Run(string kind,string value,CancellationToken ct,bool nested=false){
        ct.ThrowIfCancellationRequested();
        string e="";
        switch(kind){
            case "launch":
                if(!Apps.Valid(value))throw new Exception("등록 프로그램 경로를 확인하세요.");
                Open(value);break;
            case "url":
                if(!Uri.TryCreate(value,UriKind.Absolute,out var uri)||uri.Scheme is not ("https" or "http"))throw new Exception("웹 주소를 확인하세요.");
                Open(value);break;
            case "path":if(!Directory.Exists(value))throw new Exception("폴더를 찾을 수 없습니다.");Open(value);break;
            case "text":case "prompt":Type(value,ct);break;
            case "click" when nested:
                var args=value.Split(',');
                if(args.Length!=3||!int.TryParse(args[0],out int x)||!int.TryParse(args[1],out int y)||args[2] is not ("left" or "right"))throw new Exception("클릭 좌표 오류");
                MiniSource.Click(x,y,args[2]=="right");break;
            case "caps":if(!input.SendKey("CapsLock",out e))throw new Exception(e);break;
            case "key":if(!input.SendKey(value,out e))throw new Exception(e);break;
            case "transport":if(!input.Transport(value,out e))throw new Exception(e);break;
            case "mic":if(!input.ToggleMic(out e))throw new Exception(e);break;
            case "volume":if(!int.TryParse(value,out var v)||v<0||v>100||!input.SetVolume(v,out e))throw new Exception("볼륨 변경 실패");break;
            case "lock":if(!LockWorkStation())throw new Exception("잠금 실패");break;
            case "window":{
                var hwnd=GetForegroundWindow();var screen=System.Windows.Forms.Screen.FromHandle(hwnd);
                if(value=="next"){
                    var screens=System.Windows.Forms.Screen.AllScreens;
                    screen=screens[(Array.IndexOf(screens,screen)+1)%screens.Length];
                }
                var area=screen.WorkingArea;ShowWindow(hwnd,9);
                int width=value is "left" or "right"?area.Width/2:area.Width;
                if(!MoveWindow(hwnd,area.Left+(value=="right"?width:0),area.Top,width,area.Height,true))throw new Exception("창 이동 실패");break;
            }
            case "ssh":
                if(!Regex.IsMatch(value,@"^[a-zA-Z0-9][a-zA-Z0-9_.@-]{0,127}$"))throw new Exception("SSH 호스트 또는 별칭을 입력하세요.");
                using(Start(Path.Combine(Environment.SystemDirectory,"OpenSSH","ssh.exe"),value)){} break;
            case "adb":return await Adb(value,ct);
            case "folder":case "profile":select(value);break;
            case "settings":Open("ms-settings:sound");break;
            case "wait" when nested:await Task.Delay(Math.Clamp(int.Parse(value),0,30000),ct);break;
            case "macro" when !nested:
                var lines=value.Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
                if(lines.Length is <1 or >64)throw new Exception("매크로는 1~64단계입니다.");
                foreach(var line in lines){
                    var parts=line.Split(' ',2);
                    if(parts[0] is "macro" or "lock")throw new Exception("지원하지 않는 매크로 단계");
                    await Run(parts[0],parts.Length==2?parts[1]:"",ct,true);
                }
                break;
            default:throw new Exception("지원하지 않는 명령입니다.");
        }
        return "";
    }
}
