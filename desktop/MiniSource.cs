using System.Drawing;
using System.Windows.Automation;
using System.Drawing.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Screen=System.Windows.Forms.Screen;
namespace FlowDeck;

internal record MiniSource(string Kind,string Target,Rectangle Crop=default,LiveWindow? Window=null,bool Control=false,bool Reconnect=false){
    [DllImport("user32.dll")]static extern bool PrintWindow(nint h,nint dc,uint flags);
    [DllImport("user32.dll")]static extern bool GetWindowRect(nint h,out Bounds r);
    [DllImport("user32.dll")]static extern bool IsIconic(nint h);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(nint h,out uint pid);
    [DllImport("user32.dll")]static extern nint WindowFromPoint(Point p);
    [DllImport("user32.dll")]static extern nint GetAncestor(nint h,uint flags);
    [DllImport("user32.dll")]static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]static extern bool SetCursorPos(int x,int y);
    [DllImport("user32.dll")]static extern void mouse_event(uint flags,int x,int y,int data,nuint extra);
    [StructLayout(LayoutKind.Sequential)]struct Bounds{public int L,T,R,B;}
    public static void Click(int x,int y,bool right){
        if(!Screen.AllScreens.Any(s=>s.Bounds.Contains(x,y))||!SetCursorPos(x,y))throw new Exception("클릭 위치 확인");
        mouse_event(right?8u:2u,0,0,0,0);mouse_event(right?16u:4u,0,0,0,0);
    }
    public bool Closed(){
        if(Window==null)return false;
        GetWindowThreadProcessId(Window.Handle,out var pid);return pid!=Window.Pid;
    }
    public Rectangle Area(){
        if(Window is {} w){
            GetWindowThreadProcessId(w.Handle,out var pid);
            if(pid==w.Pid&&IsWindowVisible(w.Handle)&&!IsIconic(w.Handle)&&GetWindowRect(w.Handle,out var b))return Rectangle.FromLTRB(b.L,b.T,b.R,b.B);
        }else if(Screen.AllScreens.Any(s=>s.DeviceName==Target&&s.Bounds.Contains(Crop)))return Crop;
        throw new Exception("창 또는 화면 영역을 다시 선택하세요.");
    }
    public static void Release()=>mouse_event(4,0,0,0,0);
    public void Touch(int u,int v,bool right)=>Touch(u,v,right?"right":"left");
    public void Touch(int u,int v,string op){
        if(!Control||Kind!="screen"||u is <0 or >10000||v is <0 or >10000)throw new Exception("PC에서 마우스 허용 필요");
        var r=Area();var p=new Point(r.X+u*(r.Width-1)/10000,r.Y+v*(r.Height-1)/10000);
        if(Window is {} w&&(GetForegroundWindow()!=w.Handle||GetAncestor(WindowFromPoint(p),2)!=w.Handle))throw new Exception("선택한 창을 맨 앞으로 가져오세요.");
        if(op is "left" or "right"){Click(p.X,p.Y,op=="right");return;}
        if(!SetCursorPos(p.X,p.Y))throw new Exception("마우스 위치 오류");
        if(op=="down")mouse_event(2,0,0,0,0);
        if(op is "scrollUp" or "scrollDown")mouse_event(2048,0,0,op=="scrollUp"?120:-120,0);
    }
    public int Progress(){
        try{
            if(Window==null)return -1;
            Area();
            var node=AutomationElement.FromHandle(Window.Handle).FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ProgressBar));
            if(node!=null&&node.TryGetCurrentPattern(RangeValuePattern.Pattern,out var p)){
                var v=((RangeValuePattern)p).Current;
                if(v.Maximum>v.Minimum)return Math.Clamp((int)Math.Round(100*(v.Value-v.Minimum)/(v.Maximum-v.Minimum)),0,100);
            }
        }catch{}
        return -1;
    }
    public Bitmap Snapshot(){
        var r=Area();
        if(r.Width<2||r.Height<2||(long)r.Width*r.Height>20000000)throw new Exception();
        var bmp=new Bitmap(r.Width,r.Height,PixelFormat.Format32bppRgb);
        try{
        using(var g=Graphics.FromImage(bmp)){
            if(Window==null)g.CopyFromScreen(r.Location,Point.Empty,r.Size);
            else{
                var dc=g.GetHdc();
                try{if(!PrintWindow(Window.Handle,dc,2))throw new Exception();}
                finally{g.ReleaseHdc(dc);}
            }
        }
        return bmp;
        }catch{bmp.Dispose();throw;}
    }
    public string Capture(int size){
        using var bmp=Snapshot();var r=bmp.Size;
        var scale=Math.Min(1,size/(double)Math.Max(r.Width,r.Height));
        using var thumb=new Bitmap(bmp,Math.Max(1,(int)(r.Width*scale)),Math.Max(1,(int)(r.Height*scale)));
        using var ms=new MemoryStream();thumb.Save(ms,ImageFormat.Jpeg);return Convert.ToBase64String(ms.ToArray());
    }
}
internal sealed class CameraFeed : IDisposable {
    readonly MediaCapture capture=new();
    MediaFrameReader? reader;
    public async Task Open(string id){
        await capture.InitializeAsync(new MediaCaptureInitializationSettings{StreamingCaptureMode=StreamingCaptureMode.Video,VideoDeviceId=id,
            MemoryPreference=MediaCaptureMemoryPreference.Cpu,SharingMode=MediaCaptureSharingMode.SharedReadOnly});
        var source=capture.FrameSources.Values.First(f=>f.Info.SourceKind==MediaFrameSourceKind.Color);
        reader=await capture.CreateFrameReaderAsync(source,Windows.Media.MediaProperties.MediaEncodingSubtypes.Bgra8);
        if(await reader.StartAsync()!=MediaFrameReaderStartStatus.Success)throw new Exception();
    }
    public async Task<string> Frame(int width){
        using var frame=reader!.TryAcquireLatestFrame();
        using var bmp=frame?.VideoMediaFrame?.SoftwareBitmap;
        if(bmp==null)return "";
        using var stream=new InMemoryRandomAccessStream();
        var encoder=await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId,stream);
        encoder.SetSoftwareBitmap(bmp);
        encoder.BitmapTransform.ScaledWidth=(uint)Math.Min(width,bmp.PixelWidth);
        encoder.BitmapTransform.ScaledHeight=(uint)Math.Max(1,encoder.BitmapTransform.ScaledWidth*bmp.PixelHeight/bmp.PixelWidth);
        await encoder.FlushAsync();
        if(stream.Size>1500000)return "";
        using var input=new DataReader(stream.GetInputStreamAt(0));await input.LoadAsync((uint)stream.Size);
        var bytes=new byte[stream.Size];input.ReadBytes(bytes);return Convert.ToBase64String(bytes);
    }
    public void Dispose(){reader?.Dispose();capture.Dispose();}
}
