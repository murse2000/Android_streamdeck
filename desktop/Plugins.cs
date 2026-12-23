using System.Windows;
using System.Windows.Controls;
using System.Net.Http;
using System.Security.Cryptography;
namespace FlowDeck;

internal record Integration(string Provider,string Target,string Body,string Token,string Hash){
    internal static readonly Dictionary<string,(string action,string hint,string sample)> Catalog=new(){
        ["OBS Studio"]=("녹화 전환","PC의 OBS 상태 카드에 저장한 암호 사용 · 포트 4455",""),
        ["Discord"]=("채널 열기","서버와 채널 번호 또는 비워 두면 홈","@me"),
        ["Spotify"]=("재생목록 열기","Spotify URI · 데스크톱 앱 필요","spotify:collection:tracks"),
        ["YouTube Music"]=("음악 열기","재생목록 또는 곡 URL","https://music.youtube.com/"),
        ["VS Code"]=("폴더 열기","로컬 프로젝트 폴더 · VS Code 필요",""),
        ["GitHub"]=("저장소 열기","저장소, 이슈, PR URL","https://github.com/murse2000/Android_streamdeck"),
        ["Home Assistant"]=("서비스 호출","서비스 URL · JSON 본문과 장기 토큰 필요","https://homeassistant.local:8123/api/services/light/toggle"),
        ["HTTP API"]=("요청 보내기","본문을 비우면 GET, JSON 입력 시 POST","https://"),
        ["PowerShell"]=("스크립트 실행","직접 선택한 로컬 .ps1 파일 · 변경 시 다시 등록","")
    };
    internal static string Digest(string path){
        using var f=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(f));
    }
    internal void Validate(){
        if(!Catalog.ContainsKey(Provider))throw new Exception("지원하지 않는 연동");
        switch(Provider){
            case "OBS Studio":return;
            case "Discord":if(System.Text.RegularExpressions.Regex.IsMatch(Target,@"^(@me|[0-9]+)(/[0-9]+)?$"))return;break;
            case "Spotify":if(System.Text.RegularExpressions.Regex.IsMatch(Target,@"^spotify:(playlist|track|album|artist|collection):[a-zA-Z0-9]+$"))return;break;
            case "VS Code":if(Path.IsPathFullyQualified(Target)&&Directory.Exists(Target))return;break;
            case "PowerShell":
                if(!Path.IsPathFullyQualified(Target)||Target.StartsWith(@"\\")||!Target.EndsWith(".ps1",StringComparison.OrdinalIgnoreCase)||!File.Exists(Target))break;
                if(Hash!=Digest(Target))throw new Exception("스크립트가 변경되었습니다. PC에서 다시 등록하세요.");
                return;
            default:
                if(!Uri.TryCreate(Target,UriKind.Absolute,out var u)||u.UserInfo!=""||!(u.Scheme=="https"||u.IsLoopback&&u.Scheme=="http"))break;
                if(Provider=="GitHub"&&u.Host!="github.com"||Provider=="YouTube Music"&&u.Host!="music.youtube.com")break;
                if(Provider=="Home Assistant"&&(!u.AbsolutePath.StartsWith("/api/services/")||Token==""||Body==""))break;
                if(Body!=""){try{using var doc=JsonDocument.Parse(Body);}catch{throw new Exception("JSON 형식 확인");}}
                return;
        }
        throw new Exception("주소, 경로와 필수 입력을 확인하세요. 원격 API는 HTTPS를 사용합니다.");
    }
    static readonly HttpClient Http=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){Timeout=TimeSpan.FromSeconds(6)};
    internal async Task<string> Invoke(Studio data,CancellationToken ct){
        ct.ThrowIfCancellationRequested();Validate();
        switch(Provider){
            case "OBS Studio":
                using(var obs=new Recording())return await obs.Toggle(data.ObsSecret);
            case "HTTP API":case "Home Assistant":
                using(var request=new HttpRequestMessage(Body==""?HttpMethod.Get:HttpMethod.Post,Target)){
                    if(Body!="")request.Content=new StringContent(Body,Encoding.UTF8,"application/json");
                    if(Token!="")request.Headers.Authorization=new("Bearer",Token);
                    using var result=await Http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
                    if(!result.IsSuccessStatusCode)throw new Exception("HTTP "+(int)result.StatusCode);
                    return Provider+" · "+(int)result.StatusCode;
                }
            case "PowerShell":
                var psi=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"WindowsPowerShell","v1.0","powershell.exe")){UseShellExecute=false,CreateNoWindow=true};
                foreach(var arg in new[]{"-NoProfile","-NonInteractive","-File",Target})psi.ArgumentList.Add(arg);
                using(var proc=Process.Start(psi)??throw new Exception("PowerShell 실행 실패")){
                    using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);limit.CancelAfter(30000);
                    try{await proc.WaitForExitAsync(limit.Token);}catch{try{proc.Kill(true);}catch{}throw new Exception("스크립트 중단 또는 30초 초과");}
                    if(proc.ExitCode!=0)throw new Exception("PowerShell 종료 코드 "+proc.ExitCode);
                }return "스크립트 완료";
            default:
                var url=Provider switch{"Discord"=>"https://discord.com/channels/"+Target,"VS Code"=>"vscode://file/"+new Uri(Target).AbsolutePath.TrimStart('/'),_=>Target};
                using(var proc=Process.Start(new ProcessStartInfo(url){UseShellExecute=true}))return "";
        }
    }
}
internal sealed partial class Shell {
    void PluginsPanel(Pad? key=null){
        var w=Popup("플러그인 관리",550,590);var box=new StackPanel{Margin=new Thickness(20)};w.Content=Scroll(box);
        var names=Integration.Catalog.Keys.ToArray();
        Integration? current=null;
        if(key!=null&&SecretStore.Unprotect(data.Bindings.GetValueOrDefault(key.Value)) is string stored)
            try{current=JsonSerializer.Deserialize<Integration>(stored);}catch(JsonException){}
        var providers=Pick(names,Math.Max(0,Array.IndexOf(names,current?.Provider)));box.Children.Add(providers);
        var body=new StackPanel();box.Children.Add(body);
        void Draw(){
            body.Children.Clear();var name=names[providers.SelectedIndex];var item=Integration.Catalog[name];
            bool enabled=data.Extensions.Contains(name);
            body.Children.Add(Btn(enabled?"사용 중 · 비활성화":"내장 플러그인 사용",()=>{
                if(enabled)data.Extensions.Remove(name);else data.Extensions.Add(name);
                data.Save();Draw();
            },!enabled));
            Label(body,item.hint);if(!enabled)return;
            var existing=current?.Provider==name?current:null;
            var title=Field(existing!=null?key!.Name:name+" · "+item.action);Label(body,"버튼 이름");body.Children.Add(title);
            var target=Field(existing?.Target??item.sample);if(name!="OBS Studio")body.Children.Add(target);
            if(name=="VS Code")body.Children.Add(Btn("폴더 선택",()=>{var d=new Microsoft.Win32.OpenFolderDialog();if(d.ShowDialog(w)==true)target.Text=d.FolderName;}));
            if(name=="PowerShell")body.Children.Add(Btn("스크립트 선택",()=>{var d=new Microsoft.Win32.OpenFileDialog{Filter="PowerShell|*.ps1"};if(d.ShowDialog(w)==true)target.Text=d.FileName;}));
            var payload=Field(name=="Home Assistant"?"{\"entity_id\":\"light.living_room\"}":"");var token=new PasswordBox{Padding=new Thickness(8)};
            if(existing!=null){
                payload.Text=existing.Body;token.Password=existing.Token;
                target.TextChanged+=(_,_)=>token.Clear();
            }
            if(name is "HTTP API" or "Home Assistant"){
                Label(body,"JSON 본문");payload.Height=68;payload.AcceptsReturn=true;body.Children.Add(payload);
                Label(body,"Bearer 토큰 · 이 PC에만 암호화 저장");body.Children.Add(token);
            }
            body.Children.Add(Btn(key==null?"덱에 버튼 추가":"이 버튼에 연결",()=>{
                try{
                    if(string.IsNullOrWhiteSpace(title.Text))throw new Exception("버튼 이름을 입력하세요.");
                    var arg=target.Text.Trim();
                    var entry=new Integration(name,arg,payload.Text.Trim(),token.Password,name=="PowerShell"?Integration.Digest(arg):"");
                    entry.Validate();
                    if((name is "PowerShell" or "HTTP API" or "Home Assistant")&&MessageBox.Show(w,"연결된 태블릿에서 이 동작을 실행할 수 있습니다. 등록할까요?\n"+arg,name,MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                    var id=Guid.NewGuid().ToString("N");
                    data.Bindings[id]=SecretStore.Protect(JsonSerializer.Serialize(entry))??throw new Exception("암호화 실패");
                    if(key==null)Add(new Pad(title.Text,"plugin",id,name.Contains("Music")||name=="Spotify"?"music":"code",Tone:"violet"));
                    else Replace(key with{Name=title.Text,Value=id});
                    w.Close();
                }catch(Exception ex){MessageBox.Show(w,ex.Message);}
            },true));
        }
        providers.SelectionChanged+=(_,_)=>Draw();Draw();w.ShowDialog();
    }
}
