using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Threading;
namespace FlowDeck;

internal sealed partial class Shell {
    const string Repo="murse2000/Android_streamdeck";
    static readonly HttpClient Updater=new(){Timeout=TimeSpan.FromMinutes(3)};
    bool checking;
    static void WatchUpdate(int pid){
        string self=Environment.ProcessPath!;
        if(!Path.GetFileName(self).Equals("FlowDeck.Desktop.exe.previous.exe",StringComparison.OrdinalIgnoreCase))return;
        string app=self[..^".previous.exe".Length];
        try{using var old=Process.GetProcessById(pid);if(!old.WaitForExit(20000))return;}catch(ArgumentException){}
        string name="Local\\FlowDeckReady"+Guid.NewGuid().ToString("N");
        using var ready=new EventWaitHandle(false,EventResetMode.ManualReset,name);
        try{
            var start=new ProcessStartInfo(app){UseShellExecute=false};
            start.ArgumentList.Add("--updated");start.ArgumentList.Add(name);
            using var child=Process.Start(start)??throw new IOException();
            for(int i=0;i<180;i++){
                if(ready.WaitOne(250))return;
                if(child.HasExited)break;
            }
            if(!child.HasExited||ready.WaitOne(0))return;
        }catch{ /* Failed to launch the staged binary. */ }
        try{
            File.Copy(self,app+".restore",true);
            File.Move(app+".restore",app,true);
            using var restored=Process.Start(new ProcessStartInfo(app,"--restored"){UseShellExecute=false});
        }catch{MessageBox.Show("자동 복구 실패 · 폴더의 FlowDeck.Desktop.exe.previous.exe를 실행하세요.");}
    }
    void StartUpdates(){
        Updater.DefaultRequestHeaders.UserAgent.ParseAdd("FlowDeck-Desktop/3.7.0");
        var timer=new DispatcherTimer{Interval=TimeSpan.FromHours(12)};
        timer.Tick+=(_,_)=>{if(data.CheckUpdates)_=UpdateDesktop(false);};timer.Start();
        if(data.CheckUpdates)_=UpdateDesktop(false);
    }
    async Task UpdateDesktop(bool manual){
        if(checking)return;
        checking=true;
        try{
            using var release=JsonDocument.Parse(await Updater.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest"));
            var root=release.RootElement;string tag=root.GetProperty("tag_name").GetString()??"";
            if(!tag.StartsWith('v')||!Version.TryParse(tag[1..],out var version)||version<=typeof(Shell).Assembly.GetName().Version){
                if(manual)MessageBox.Show("설치 가능한 새 버전이 없습니다.","Flow Deck");return;
            }
            string name=$"FlowDeck-Desktop-{tag}-win-x64.zip";
            var asset=root.GetProperty("assets").EnumerateArray().First(a=>a.GetProperty("name").GetString()==name);
            var digest=asset.GetProperty("digest").GetString();
            if(digest==null||!digest.StartsWith("sha256:"))throw new InvalidDataException();
            if(MessageBox.Show($"Flow Deck {tag}을 내려받아 검증하고 설치할까요? 현재 배치를 백업한 후 앱을 다시 시작합니다.","Windows 업데이트",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            string exe=Environment.ProcessPath!;
            if(Path.GetFileName(exe)!="FlowDeck.Desktop.exe"||File.Exists(Path.Combine(AppContext.BaseDirectory,"FlowDeck.Desktop.dll")))throw new InvalidOperationException();
            string zip=Path.GetTempFileName(),stage=exe+"."+Guid.NewGuid().ToString("N")+".new";
            try{
                using(var response=await Updater.GetStreamAsync($"https://github.com/{Repo}/releases/download/{tag}/{name}"))
                using(var output=File.Create(zip))await response.CopyToAsync(output);
                using(var input=File.OpenRead(zip)){
                    string expected="sha256:"+Convert.ToHexString(await SHA256.HashDataAsync(input));
                    if(!expected.Equals(digest,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
                }
                using(var archive=ZipFile.OpenRead(zip)){
                    var entry=archive.GetEntry("FlowDeck.Desktop.exe")??throw new InvalidDataException();
                    if(entry.Length is <100000 or >400000000)throw new InvalidDataException();
                    entry.ExtractToFile(stage);
                }
                var v=FileVersionInfo.GetVersionInfo(stage);
                if(version.Major!=v.FileMajorPart||version.Minor!=v.FileMinorPart||version.Build!=v.FileBuildPart)throw new InvalidDataException();
                data.Checkpoint(true);
                string old=exe+".previous.exe";
                File.Move(exe,old,true);
                try{
                    File.Move(stage,exe);
                    var start=new ProcessStartInfo(old){UseShellExecute=false};
                    start.ArgumentList.Add("--watch-update");start.ArgumentList.Add(Environment.ProcessId.ToString());
                    using var process=Process.Start(start)??throw new IOException();
                }catch{File.Move(old,exe,true);throw;}
                quitting=true;Application.Current.Shutdown();
            }finally{File.Delete(zip);if(File.Exists(stage))File.Delete(stage);}
        }catch{if(manual)MessageBox.Show("업데이트를 완료하지 못했습니다. GitHub 릴리스와 설치 폴더 권한을 확인하세요.");}
        finally{checking=false;}
    }
}
