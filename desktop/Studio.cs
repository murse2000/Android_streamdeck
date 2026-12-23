namespace FlowDeck;

public record CanvasStyle(bool Free=false,int Gap=0,int Blur=0,int Glass=-1,int Theme=0,bool Motion=false);
public record Actions(string Left="",string Right="",string Up="",string Down="",string When="",string Then="",string Link=""){
    public Actions Map(Func<string,string> f)=>new(f(Left),f(Right),f(Up),f(Down),f(When),f(Then),f(Link));
    public bool Swipe=>Left+Right+Up+Down!="";
}
public record Pad(string Name,string Kind,string Value,string Icon="key",int X=0,int Y=0,int W=1,int H=1,
    string Tone="blue",string Image="",string Id="",int Repeat=0,bool Smart=true,bool LiveGif=false,string DoubleTap="",string Hold="",string Alternate="",string[]? Projects=null,bool Glow=false,bool Gradient=false,Workspace? Space=null,int Port=0,string Args="",string Working="",Actions? Extra=null,int Side=0,int Align=0,double? Fx=null,double? Fy=null,int Fps=0,bool Guard=false,string OnIcon="",string Badge="",string[]? Cycle=null,int Radius=0,int Shade=100,int Speed=100) {
    public Pad Fresh()=>this with {Id=Guid.NewGuid().ToString("N")};
    public bool Hits(Pad b)=> X<b.X+b.W && b.X<X+W && Y<b.Y+b.H && b.Y<Y+H;
}

public class Page {
    public string Id {get;set;}=Guid.NewGuid().ToString("N");
    public string Name {get;set;}="새 프로필";
    public string App {get;set;}="";
    public bool Folder {get;set;}
    public int Columns {get;set;}=6;
    public int Rows {get;set;}=3;
    public string Background {get;set;}="";
    public CanvasStyle Style {get;set;}=new();
    public bool Place(string id,double x,double y){
        var i=Keys.FindIndex(k=>k.Id==id);
        if(!Style.Free||i<0||!double.IsFinite(x+y))return false;
        double Snap(double v,int max)=>Math.Clamp(Math.Abs(v-Math.Round(v))<.055?Math.Round(v):v,0,max);
        var k=Keys[i];Keys[i]=k with{Fx=Snap(x,Columns-k.W),Fy=Snap(y,Rows-k.H)};return true;
    }
    public List<Pad> Keys {get;set;}=new();
    public bool Fits(Pad k)=>k.X>=0&&k.Y>=0&&k.W>=1&&k.H>=1&&k.X+k.W<=Columns&&k.Y+k.H<=Rows &&
        Keys.All(b=>b.Id==k.Id||!k.Hits(b));
    public bool Move(string id,int x,int y){
        var i=Keys.FindIndex(k=>k.Id==id);
        if(i<0)return false;
        var a=Keys[i];var target=a with {X=x,Y=y};
        if(Fits(target)){Keys[i]=target;return true;}
        var j=Keys.FindIndex(b=>b.X==x&&b.Y==y&&b.W==a.W&&b.H==a.H);
        if(j<0)return false;
        Keys[i]=target; Keys[j]=Keys[j] with {X=a.X,Y=a.Y};return true;
    }
    public Pad? Add(Pad t){
        for(int i=0;i<Columns*Rows;i++){
            var k=(t with{Fx=null,Fy=null,X=i%Columns,Y=i/Columns}).Fresh();
            if(Fits(k)){Keys.Add(k);return k;}
        }
        return null;
    }
}

public partial class Studio {
    public static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetCommandLineArgs().Contains("--qa")?"FlowDeck.Test":"FlowDeck.Desktop");
    public static string DataFile=>Path.Combine(Root,"studio.json");
    public static JsonSerializerOptions Json=new(JsonSerializerDefaults.Web){WriteIndented=true};
    public List<Page> Pages {get;set;}=new();
    public string Address {get;set;}="127.0.0.1";
    public int Port {get;set;}=8877;
    public Dictionary<string,AudioPreset> AudioPresets {get;set;}=new();
    public string AutoOutput {get;set;}="";
    public int TemperatureLimit {get;set;}=85;
    public int QuotaLimit {get;set;}=10;
    public bool ClockOnLock {get;set;}=true;
    public bool Auto {get;set;}=true;
    public bool Usage {get;set;}=true;
    public string[] HiddenServices {get;set;}=[];
    public string? ObsSecret {get;set;}
    public string? GoSecret {get;set;}
    public bool Enabled {get;set;}=false;
    public string Adb {get;set;}=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Android","Sdk","platform-tools","adb.exe");
    public string Serial {get;set;}="";
    public string Active {get;set;}="";
    public bool Pinned {get;set;}
    public bool UsbFallback {get;set;}=true;
    public bool RestoreStreams {get;set;}=true;
    public List<string> Extensions {get;set;}=[];
    public Dictionary<string,string> Bindings {get;set;}=new();
    public List<AutoRule> Rules {get;set;}=[];
    public Dictionary<string,string> LastRun {get;set;}=new();
    public bool Dark {get;set;}
    public bool Narrow {get;set;}
    public int InspectorWidth {get;set;}
    public bool CheckUpdates {get;set;}=true;
    public void Save(){
        Directory.CreateDirectory(Root);
        Checkpoint();
        FlowDeckStore.WriteAtomic(DataFile,JsonSerializer.Serialize(this,Json));
    }
    public static Studio Load(){
        if(!File.Exists(DataFile))return Defaults();
        var d=JsonSerializer.Deserialize<Studio>(File.ReadAllText(DataFile),Json)!;
        if(!d.Pages.Any(p=>!p.Folder))throw new InvalidDataException("프로필이 없습니다.");
        return d;
    }
    public static Studio Defaults(){
        var s=new Studio();
        Page New(string n,bool folder=false){var p=new Page{Name=n,Folder=folder};s.Pages.Add(p);return p;}
        var basic=New("기본");var dev=New("개발");var media=New("미디어");var sys=New("시스템");var tools=New("도구",true);
        s.Active=basic.Id;
        dev.App="Code";
        void Key(Page p,string n,string type,string v,string icon,string color="blue",int w=1,int h=1)=>
            p.Add(new Pad(n,type,v,icon,W:w,H:h,Tone:color,Image:type=="launch"?Apps.Icon(v):""));
        Key(basic,"탐색기","launch",Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"folder","amber");
        Key(basic,"개발 도구","folder",tools.Id,"code");
        Key(basic,"터미널","launch",Path.Combine(Environment.SystemDirectory,"cmd.exe"),"term","slate");
        Key(basic,"메모장","launch",Path.Combine(Environment.SystemDirectory,"notepad.exe"),"note");
        Key(basic,"브라우저","url","https://www.google.com","chrome");
        Key(basic,"마이크","mic","","mic","rose");
        Key(basic,"복사","key","Ctrl+C","copy");
        Key(basic,"붙여넣기","key","Ctrl+V","paste","mint");
        Key(basic,"볼륨","volume","","volume","violet",2);
        Key(basic,"재생","media","","media","blue",2);
        Key(basic,"음소거","transport","mute","mute","rose");
        Key(basic,"볼륨 낮춤","transport","down","volume");
        Key(basic,"볼륨 높임","transport","up","volume","violet");
        Key(basic,"이전 곡","transport","prev","back","slate");
        Key(basic,"재생 / 정지","transport","toggle","play");
        Key(basic,"다음 곡","transport","next","media","violet");
        Key(dev,"명령 팔레트","key","Ctrl+Shift+P","term");
        Key(dev,"찾기","key","Ctrl+P","find");Key(dev,"빌드","key","Ctrl+Shift+B","code","mint");
        Key(dev,"실행","key","F5","play");Key(dev,"중단","key","Shift+F5","mute","rose");
        Key(dev,"저장","key","Ctrl+S","save");
        Key(dev,"AI 코드 리뷰","prompt","이 변경의 오류 가능성과 누락된 테스트를 한국어로 검토해 줘.","star","violet",2);
        Key(dev,"새 문서","macro","key Ctrl+N\nwait 400\ntext 작업 메모","note","blue",2);
        Key(dev,"개발 도구","folder",tools.Id,"folder","amber",2);
        Key(media,"지금 재생 중","now","","music","violet",4,2);
        Key(media,"앱 믹서","mixer","","volume","mint",2,2);
        Key(media,"미디어","media","","media","blue",3);
        Key(media,"볼륨","volume","","volume","violet",3);
        Key(sys,"CPU · RAM","stats","","code","blue",2,2);
        Key(sys,"GPU · 온도","gpu","","star","violet",2,2);
        Key(sys,"네트워크","network","","find","mint",2,2);
        Key(sys,"저장 공간","disk","","folder","amber",2);
        Key(sys,"COM 포트","ports","","term","blue",2);
        Key(sys,"ADB 기기","adb","devices","code","mint",2);
        Key(tools,"COM 포트","ports","","term","mint",2);
        Key(tools,"ADB 기기","adb","devices","code","blue",2);
        Key(tools,"화면 캡처","adb","screenshot","shot","violet");
        Key(tools,"Logcat","adb","logcat","note","amber");
        Key(tools,"화면 잠금","lock","","key","rose");
        Key(tools,"왼쪽 창","window","left","back");Key(tools,"오른쪽 창","window","right","media");
        Key(tools,"뒤로","back","","back");
        return s;
    }
}
