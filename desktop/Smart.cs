using System.Windows;
using System.Windows.Controls;
namespace FlowDeck;

internal static class AppWindows {
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window,int command);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern short GetKeyState(int key);
    public static bool Caps=>(GetKeyState(20)&1)!=0;
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string className,string? title);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr handle,out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr handle);
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string,string> Targets=new();
    static string Resolve(string path){
        if(!path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase))return path;
        return Targets.GetOrAdd(path,p=>{
            try{
                dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
                try{
                    dynamic shortcut=shell.CreateShortcut(p);
                    try{return (string)shortcut.TargetPath;}finally{Marshal.ReleaseComObject(shortcut);}
                }finally{Marshal.ReleaseComObject(shell);}
            }catch{return "";}
        });
    }
    public static (bool running,bool focused,IntPtr handle) Find(string file){
        string target=Resolve(file);
        if(string.IsNullOrEmpty(target)||!target.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))return default;
        var foreground=GetForegroundWindow();
        IntPtr match=0;
        // The Windows shell stays alive after the last File Explorer window closes.
        if(target.Equals(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),StringComparison.OrdinalIgnoreCase)){
            IntPtr h=0;
            while((h=FindWindowEx(0,h,"CabinetWClass",null))!=0){
                if(!IsWindowVisible(h))continue;
                if(h==foreground||match==0)match=h;
            }
            return (match!=0,match!=0&&match==foreground,match);
        }
        GetWindowThreadProcessId(foreground,out var activePid);
        bool running=false,focused=false;
        foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(target)))using(p){
            try{
                string? path=p.MainModule?.FileName;
                if(!string.Equals(path,target,StringComparison.OrdinalIgnoreCase)
                    &&!(target.Equals(Path.Combine(Environment.SystemDirectory,"notepad.exe"),StringComparison.OrdinalIgnoreCase)
                        &&path?.StartsWith(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps","Microsoft.WindowsNotepad_"),StringComparison.OrdinalIgnoreCase)==true))continue;
                var h=p.MainWindowHandle;
                running=true;
                if(h!=0 && (match==0||h==foreground))match=h;
                if(p.Id==activePid){focused=true;match=foreground;}
            }catch{}
        }
        return (running,focused,match);
    }
    public static bool Activate(string file){
        var window=Find(file);
        if(window.handle==0)return false;
        if(window.focused)return true;
        if(IsIconic(window.handle))ShowWindowAsync(window.handle,9);
        if(!SetForegroundWindow(window.handle))throw new Exception("Windows에서 창 전환을 허용하지 않았습니다.");
        return true;
    }
}

internal sealed partial class Shell {
    void SmartOptions(Pad k){
        if(k.Kind is "appVolume" or "output" or "preset" or "meter" or "dial" or "volume" or "media" or "lock" or "back" or "stats" or "gpu" or "disk" or "network" or "ports" or "now" or "mixer" or "obs")return;
        void Check(string text,bool initial,Func<Pad,bool,Pad> change){
            var box=new CheckBox{Content=text,IsChecked=initial,Margin=new Thickness(0,7,0,4)};
            box.Click+=(_,_)=>Replace(change(Current!,box.IsChecked==true),false);
            props.Children.Add(box);
        }
        ActionOptions(k);
        if(k.Kind=="launch"){
            Check("실행 중이면 창 활성화",k.Smart,(p,b)=>p with{Smart=b});
            if(k.Image.StartsWith("anim:"))Check("실행할 때만 GIF 재생",k.LiveGif,(p,b)=>p with{LiveGif=b});
        }
        if(k.Repeat>0){Label(props,"반복을 끄면 추가 터치를 설정할 수 있습니다.");return;}
        var options=data.Pages.SelectMany(p=>p.Keys.Where(t=>t.Id!=k.Id&&t.Kind is
            "launch" or "key" or "text" or "prompt" or "macro" or "url" or "path" or "folder" or "profile" or "transport" or "mic" or "settings" or "adb" or "ssh" or "window" or "caps")
            .Select(t=>(t.Id,label:p.Name+" · "+t.Name))).ToList();
        var extra=new StackPanel();
        void Option(string label,string id,Func<Pad,string,Pad> change,bool gesture){
            var items=options.ToList();
            if(gesture&&k.Kind=="launch"){
                items.Insert(0,("@new","새로 실행"));
                items.Insert(1,("@projects","프로젝트 선택 메뉴"));
            }
            items.Insert(0,("","사용 안 함"));
            Label(extra,label);
            var pick=Pick(items.Select(x=>x.label),items.FindIndex(x=>x.Id==id));
            pick.SelectionChanged+=(_,_)=>Replace(change(Current!,items[pick.SelectedIndex].Id),false);
            extra.Children.Add(pick);
        }
        Option("두 번 터치",k.DoubleTap,(p,v)=>p with{DoubleTap=v},true);
        Option("길게 터치",k.Hold,(p,v)=>p with{Hold=v},true);
        if(k.Kind=="launch"){
            var paths=k.Projects??[];
            Label(extra,"프로젝트 폴더 · "+paths.Length+"개");
            foreach(var path in paths){
                var b=Btn("×  "+Path.GetFileName(path),()=>Replace(Current! with{Projects=paths.Where(v=>v!=path).ToArray()}));
                b.ToolTip=path+" 목록에서 제거";extra.Children.Add(b);
            }
            extra.Children.Add(Btn("프로젝트 폴더 추가",()=>{
                var picker=new Microsoft.Win32.OpenFolderDialog();
                if(picker.ShowDialog(this)==true)Replace(Current! with{Projects=paths.Append(picker.FolderName).Distinct().ToArray(),Hold="@projects"});
            }));
        }
        if(k.Kind is "key" or "macro" or "launch" or "text" or "prompt" or "url" or "path"){
            Option("토글 · 두 번째 실행 동작",k.Alternate,(p,v)=>p with{Alternate=v},false);
            Label(extra,"성공할 때마다 두 동작을 교대로 실행");
        }
        props.Children.Add(new Expander{Foreground=Ink,Header="스마트 버튼 설정",Content=extra,Margin=new Thickness(0,10,0,4),IsExpanded=k.DoubleTap!=""||k.Hold!=""||k.Alternate!=""});
    }
}
