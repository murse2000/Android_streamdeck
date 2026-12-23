using NAudio.CoreAudioApi;
using System.IO.Ports;
using System.Net.NetworkInformation;
using Windows.Media.Control;
using System.Management;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.Versioning;

namespace FlowDeck;
internal class Devices {
    public readonly WindowsAudio Audio=new();
    static string Percent(float n)=>$"{n:0}%";
    static string Rate(double n)=>n>1024*1024?$"{n/1048576:0.0} MB/s":$"{n/1024:0} KB/s";
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemoryInfo info);
    [StructLayout(LayoutKind.Sequential)]struct MemoryInfo{
        public uint size,load; public ulong total,free,page,pfree,virtualSize,vfree,ext;
    }
    string hardware="",clock="";
    double maxTemp;
    readonly Dictionary<string,Queue<int>> traces=new();
    int[] Trace(string key,double value){
        if(!traces.TryGetValue(key,out var q))traces[key]=q=new();
        q.Enqueue((int)Math.Clamp(value,0,int.MaxValue));if(q.Count>45)q.Dequeue();return q.ToArray();
    }
    PerformanceCounter? reads,writes;
    double read,write;
    void Sensors(){
        try{
            using var q=new ManagementObjectSearcher("SELECT CurrentClockSpeed FROM Win32_Processor");
            using var values=q.Get();
            clock=values.Cast<ManagementObject>().First()["CurrentClockSpeed"]+" MHz";
        }catch{}
        hardware="";
        try{
            var file=Path.Combine(Environment.SystemDirectory,"nvidia-smi.exe");
            if(!File.Exists(file))return;
            using var p=Process.Start(new ProcessStartInfo(file,"--query-gpu=utilization.gpu,temperature.gpu,clocks.gr,power.draw,memory.used,memory.total --format=csv,noheader,nounits"){CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true})!;
            if(!p.WaitForExit(1500)){p.Kill();return;}
            var values=p.StandardOutput.ReadLine()?.Split(',',StringSplitOptions.TrimEntries);
            if(values?.Length!=6||!int.TryParse(values[0],out _))return;
            if(int.TryParse(values[1],out var t))maxTemp=Math.Max(maxTemp,t);
            hardware=$"GPU {values[0]}% · {values[1]}°C · {values[2]} MHz\n{values[3]} W · {values[4]} / {values[5]} MB";
        }catch{}
    }
    long lastIdle,lastTotal,rx,tx,stamp;
    int tick;
    string temps="",gpu="—",gpuMem="",ports="없음",disk="—";
    PerformanceCounter[] counters=[];
    PerformanceCounter? vram;
    public void InitGpu(){
        try{
            foreach(var c in counters)c.Dispose();
            vram?.Dispose();
            counters=new PerformanceCounterCategory("GPU Engine").GetInstanceNames()
                .Where(n=>n.EndsWith("engtype_3D")).Take(128).Select(n=>new PerformanceCounter("GPU Engine","Utilization Percentage",n,true)).ToArray();
            var adapter=new PerformanceCounterCategory("GPU Adapter Memory").GetInstanceNames().FirstOrDefault();
            if(adapter!=null)vram=new PerformanceCounter("GPU Adapter Memory","Dedicated Usage",adapter,true);
        }catch{}
    }
    public object Metrics(){
        GetSystemTimes(out var idle,out var kernel,out var user);
        var total=kernel+user;
        var cpu=lastTotal==0||lastTotal==total?"—":Percent(Math.Clamp(100f*(1f-(float)(idle-lastIdle)/(total-lastTotal)),0,100));
        lastTotal=total;lastIdle=idle;
        var mem=new MemoryInfo{size=(uint)Marshal.SizeOf<MemoryInfo>()};GlobalMemoryStatusEx(ref mem);
        long r=0,t=0;
        try{
            foreach(var n in NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up && n.NetworkInterfaceType!=NetworkInterfaceType.Loopback)){
                var stat=n.GetIPv4Statistics();r+=stat.BytesReceived;t+=stat.BytesSent;
            }
        }catch{}
        var now=Environment.TickCount64;
        var sec=Math.Max(.1,(now-stamp)/1000d);
        var network=stamp==0?"측정 중":$"↓ {Rate(Math.Max(0,r-rx)/sec)}\n↑ {Rate(Math.Max(0,t-tx)/sec)}";
        var rxRate=Math.Max(0,r-rx)/sec;var txRate=Math.Max(0,t-tx)/sec;
        rx=r;tx=t;stamp=now;
        try{
            reads??=new PerformanceCounter("PhysicalDisk","Disk Read Bytes/sec","_Total",true);
            writes??=new PerformanceCounter("PhysicalDisk","Disk Write Bytes/sec","_Total",true);
            read=reads.NextValue();write=writes.NextValue();
        }catch{}
        if(tick%60==0) InitGpu();
        if(tick++%5==0){
            try{
                disk=string.Join("\n",DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed&&d.IsReady).Select(d=>$"{d.Name[0]}  여유 {d.AvailableFreeSpace/1073741824d:0.#} GB"));
                ports=string.Join("  ",SerialPort.GetPortNames());if(ports=="")ports="연결 없음";
            }catch{}
            temps="온도 미지원";maxTemp=0;Sensors();
            try{
                using var search=new ManagementObjectSearcher(@"root\LibreHardwareMonitor","SELECT Name, Value FROM Sensor WHERE SensorType='Temperature'");
                using var list=search.Get();
                var values=list.Cast<ManagementObject>().Where(x=>x["Name"]?.ToString() is "CPU Package" or "GPU Core" or "Core (Tctl/Tdie)").Take(2)
                    .Select(x=>$"{(x["Name"].ToString()!.StartsWith("GPU")?"GPU":"CPU")} {x["Value"]:0}°").ToArray();
                if(values.Length>0){
                    temps=string.Join("  ",values);
                    foreach(var m in System.Text.RegularExpressions.Regex.Matches(temps,@"(\d+)°").Cast<System.Text.RegularExpressions.Match>())maxTemp=Math.Max(maxTemp,int.Parse(m.Groups[1].Value));
                }
            }catch{}
        }
        try{
            if(counters.Length>0)gpu=Percent(Math.Min(100,counters.Sum(c=>c.NextValue())));
            if(vram!=null)gpuMem=$"VRAM {vram.NextValue()/1073741824:0.0} GB";
        }catch{gpu="—";}
        double Number(string text)=>double.TryParse(text.TrimEnd('%'),out var n)?n:0;
        var span=TimeSpan.FromMilliseconds(now);
        var chart=new{stats=Trace("cpu",Number(cpu)),ram=Trace("ram",mem.load),gpu=Trace("gpu",hardware==""?Number(gpu):Number(hardware.Split(' ')[1])),disk=Trace("disk",(read+write)/1024),network=Trace("network",(rxRate+txRate)/1024)};
        return new{chart,maxTemp,uptime=$"{span.Days}일 {span.Hours}시간 {span.Minutes}분",stats=$"CPU  {cpu} · {clock}\nRAM  {mem.load}%\n{(mem.total-mem.free)/1073741824d:0.0} / {mem.total/1073741824d:0.0} GB",
            gpu=hardware!=""?hardware:$"GPU 3D  {gpu}\n{gpuMem}\n{temps}",network,disk=$"읽기 {Rate(read)} · 쓰기 {Rate(write)}\n{disk}",ports,temperature=temps};
    }
    GlobalSystemMediaTransportControlsSessionManager? manager;
    string last="",art="",name="",artist="";
    public async Task<object> Now(){
        try{
            manager??=await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            var s=manager.GetCurrentSession();
            if(s!=null){
                var timeline=s.GetTimelineProperties();var info=s.GetPlaybackInfo();
                bool playing=info.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                var p=await s.TryGetMediaPropertiesAsync();
                name=p.Title;artist=p.Artist;
                if(last!=name+artist){
                    last=name+artist;art="";
                    if(p.Thumbnail!=null)try{
                        using var file=await p.Thumbnail.OpenReadAsync();
                        using var input=file.AsStreamForRead();using var img=Image.FromStream(input);
                        using var thumb=new Bitmap(img,72,72);using var output=new MemoryStream();
                        thumb.Save(output,ImageFormat.Jpeg);art=Convert.ToBase64String(output.ToArray());
                    }catch{}
                }
                var pos=timeline.Position.TotalSeconds+(playing?(DateTimeOffset.UtcNow-timeline.LastUpdatedTime).TotalSeconds:0);
                return new{name,artist,art,playing,source=s.SourceAppUserModelId,
                    duration=(int)timeline.EndTime.TotalSeconds,position=(int)Math.Max(0,pos)};
            }
        }catch{}
        return new {playing=false,name="재생 중인 미디어 없음"};
    }
    public async Task<bool> Seek(int seconds){
        var s=manager?.GetCurrentSession();
        return s!=null && seconds>=0 && seconds<=s.GetTimelineProperties().EndTime.TotalSeconds &&
            await s.TryChangePlaybackPositionAsync(TimeSpan.FromSeconds(seconds).Ticks);
    }
}
