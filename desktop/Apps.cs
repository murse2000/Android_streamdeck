using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Media.Imaging;

namespace FlowDeck;

internal record Installed(string Name,string Path,string Image,bool Running){
    public override string ToString()=>Name;
}
internal static class Apps {
    public static bool Valid(string path)=>Path.IsPathFullyQualified(path)&&File.Exists(path)
        && new[]{".exe",".lnk"}.Contains(Path.GetExtension(path),StringComparer.OrdinalIgnoreCase);
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    struct ShellFileInfo {
        public IntPtr Handle;
        public int Index;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)] public string Type;
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr SHGetFileInfo(string path,uint attrs,out ShellFileInfo info,uint size,uint flags);
    [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr handle);
    static Icon? ReadIcon(string path){
        if(SHGetFileInfo(path,0,out var info,(uint)Marshal.SizeOf<ShellFileInfo>(),0x100)!=IntPtr.Zero && info.Handle!=IntPtr.Zero){
            try{return (Icon)System.Drawing.Icon.FromHandle(info.Handle).Clone();}
            finally{DestroyIcon(info.Handle);}
        }
        return System.Drawing.Icon.ExtractAssociatedIcon(path);
    }
    public static string Icon(string path){
        try {
            using var icon=ReadIcon(path);
            if(icon==null)return "";
            using var bmp=icon.ToBitmap();
            return FlowDeckIconImage.TryFromImage(bmp,out var png,out _)?png:"";
        }catch{return "";}
    }
    public static BitmapSource? Image(string data){
        if(string.IsNullOrEmpty(data))return null;
        using var stream=new MemoryStream(Convert.FromBase64String(data));
        var b=new BitmapImage(); b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.StreamSource=stream;b.EndInit();b.Freeze();return b;
    }
    public static List<Installed> Scan(){
        var apps=new Dictionary<string,Installed>(StringComparer.OrdinalIgnoreCase);
        void Add(string path,bool running){
            var name=Path.GetFileNameWithoutExtension(path);
            if(!Valid(path)||apps.ContainsKey(name)||name.Contains("uninstall",StringComparison.OrdinalIgnoreCase)||name.Contains("제거"))return;
            apps[name]=new(name,path,"",running);
        }
        foreach(var p in Process.GetProcesses())using(p){
            try{if(p.MainWindowHandle!=0 && p.Id!=Environment.ProcessId && p.MainModule?.FileName is string path)Add(path,true);}catch{}
        }
        foreach(var folder in new[]{Environment.SpecialFolder.Programs,Environment.SpecialFolder.CommonPrograms,
            Environment.SpecialFolder.DesktopDirectory,Environment.SpecialFolder.CommonDesktopDirectory}){
            var dir=Environment.GetFolderPath(folder);
            if(Directory.Exists(dir))foreach(var f in Directory.EnumerateFiles(dir,"*.lnk",new EnumerationOptions{
                RecurseSubdirectories=folder==Environment.SpecialFolder.Programs||folder==Environment.SpecialFolder.CommonPrograms,
                IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint}))Add(f,false);
        }
        foreach(var n in new[]{"notepad.exe","cmd.exe","calc.exe","mspaint.exe"})Add(Path.Combine(Environment.SystemDirectory,n),false);
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),false);
        return apps.Values.OrderByDescending(v=>v.Running).ThenBy(v=>v.Name).ToList();
    }
}
