using System.Windows;
using System.Windows.Controls;
using Screen=System.Windows.Forms.Screen;
namespace FlowDeck;

public record WindowSlot(string File,string Display,double X,double Y,double W,double H,bool Maximized,int Wait=300);
public record Workspace(WindowSlot[] Windows,string Profile="",string Preset="",string Output="");
internal record LiveWindow(nint Handle,uint Pid,string Title,WindowSlot Slot){
    public string Key=>Pid+"-"+Handle;
}
internal static class DesktopWindows{
    delegate bool Visit(nint hwnd,nint arg);
    [DllImport("user32.dll")]static extern bool EnumWindows(Visit callback,nint arg);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll")]static extern bool IsIconic(nint h);
    [DllImport("user32.dll")]static extern bool IsZoomed(nint h);
    [DllImport("user32.dll")]static extern bool ShowWindowAsync(nint h,int cmd);
    [DllImport("user32.dll")]static extern bool SetForegroundWindow(nint h);
    [DllImport("user32.dll")]static extern bool PostMessage(nint h,uint msg,nint a,nint b);
    [DllImport("user32.dll")]static extern bool SetWindowPos(nint h,nint after,int x,int y,int w,int height,uint flags);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(nint h,out uint pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(nint h,StringBuilder title,int count);
    [DllImport("user32.dll")]static extern bool GetWindowRect(nint h,out Rect rect);
    [StructLayout(LayoutKind.Sequential)]struct Rect{public int Left,Top,Right,Bottom;}
    public static LiveWindow[] List(){
        var list=new List<LiveWindow>();
        EnumWindows((h,_)=>{
            try{
                if(!IsWindowVisible(h))return true;
                GetWindowThreadProcessId(h,out uint id);
                if(id==0||id==Environment.ProcessId)return true;
                var title=new StringBuilder(256);if(GetWindowText(h,title,256)==0||!GetWindowRect(h,out var r))return true;
                using var p=Process.GetProcessById((int)id);
                var file=p.MainModule?.FileName;
                if(file==null||title.ToString()=="Program Manager"||p.ProcessName is "TextInputHost" or "ShellExperienceHost" or "SearchHost")return true;
                var display=Screen.FromHandle(h);var a=display.WorkingArea;
                bool minimized=IsIconic(h);
                if(!minimized&&(r.Right-r.Left<80||r.Bottom-r.Top<50))return true;
                var slot=new WindowSlot(file,display.DeviceName,minimized?.1:(r.Left-a.X)/(double)a.Width,minimized?.1:(r.Top-a.Y)/(double)a.Height,
                    minimized?.8:(r.Right-r.Left)/(double)a.Width,minimized?.8:(r.Bottom-r.Top)/(double)a.Height,IsZoomed(h));
                list.Add(new(h,id,title.ToString(),slot));
            }catch{}
            return list.Count<64;
        },0);return list.ToArray();
    }
    static async Task Place(nint h,WindowSlot s,Screen display,CancellationToken ct){
        if(IsIconic(h)||IsZoomed(h)){ShowWindowAsync(h,9);await Task.Delay(130,ct);}
        var a=display.WorkingArea;
        int width=Math.Clamp((int)(a.Width*s.W),100,a.Width),height=Math.Clamp((int)(a.Height*s.H),80,a.Height);
        if(!SetWindowPos(h,0,a.Left+Math.Clamp((int)(a.Width*s.X),0,a.Width-width),a.Top+Math.Clamp((int)(a.Height*s.Y),0,a.Height-height),width,height,0x4014))throw new Exception("창 위치를 변경할 수 없습니다.");
        if(s.Maximized)ShowWindowAsync(h,3);
    }
    public static async Task Control(LiveWindow w,string op,CancellationToken ct){
        GetWindowThreadProcessId(w.Handle,out var pid);if(pid!=w.Pid)throw new Exception("창이 닫혔습니다.");
        var h=w.Handle;
        switch(op){
            case "open":if(IsIconic(h))ShowWindowAsync(h,9);if(!SetForegroundWindow(h))throw new Exception("Windows에서 창 전환을 허용하지 않았습니다.");break;
            case "min":ShowWindowAsync(h,6);break;
            case "max":ShowWindowAsync(h,IsZoomed(h)?9:3);break;
            case "close":if(!PostMessage(h,16,0,0))throw new Exception("닫기 요청 실패");break;
            case "next":
                var screens=Screen.AllScreens;
                if(screens.Length<2)throw new Exception("모니터가 한 대입니다.");
                int i=Array.FindIndex(screens,s=>s.DeviceName==w.Slot.Display);
                await Place(h,w.Slot,screens[(i+1)%screens.Length],ct);break;
            default:throw new InvalidDataException();
        }
    }
    public static async Task<string> Restore(Workspace space,Studio data,Action<string> select,CancellationToken ct){
        var used=new HashSet<nint>();var started=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int done=0;
        foreach(var slot in space.Windows.Take(32)){
            ct.ThrowIfCancellationRequested();
            try{
                LiveWindow? Match()=>List().FirstOrDefault(w=>!used.Contains(w.Handle)&&string.Equals(w.Slot.File,slot.File,StringComparison.OrdinalIgnoreCase));
                var window=Match();
                if(window==null&&Apps.Valid(slot.File)&&started.Add(slot.File)&&!AppWindows.Find(slot.File).running){
                    Commands.Open(slot.File);
                    for(int i=0;i<24&&window==null;i++){await Task.Delay(250,ct);window=Match();}
                }
                if(window!=null){
                    used.Add(window.Handle);
                    await Place(window.Handle,slot,Screen.AllScreens.FirstOrDefault(s=>s.DeviceName==slot.Display)??Screen.PrimaryScreen!,ct);
                    done++;
                }
            }catch(Exception) when(!ct.IsCancellationRequested){}
            await Task.Delay(Math.Clamp(slot.Wait,0,10000),ct);
        }
        if(space.Preset!=""&&data.AudioPresets.TryGetValue(space.Preset,out var preset))AudioCenter.Restore(preset);
        if(space.Output!="")AudioCenter.SelectOutput(space.Output);
        if(space.Profile!="")select(space.Profile);
        return $"창 {done}/{space.Windows.Length}개 복원";
    }
}

internal sealed partial class Shell{
    void WorkspaceDialog(Pad? pad=null){
        var w=Popup("워크스페이스",710,700);
        var g=GridOf("*","64,*,180,56");w.Content=g;g.Margin=new Thickness(18);
        var name=Field(pad?.Name??"내 작업 환경");Put(g,name);
        var items=new StackPanel();Put(g,Scroll(items),0,1);
        var slots=(pad?.Space?.Windows??DesktopWindows.List().Select(t=>t.Slot).ToArray()).ToList();
        void Render(){
            items.Children.Clear();
            foreach(var slot in slots.ToArray()){
                int i=items.Children.Count;
                var row=GridOf("*,85,110,a");
                var t=Txt(Path.GetFileNameWithoutExtension(slot.File),15,Ink,true);t.ToolTip=slot.File;Put(row,t);
                var wait=Field(slot.Wait.ToString());wait.ToolTip="실행 후 대기 시간(ms)";
                wait.TextChanged+=(_,_)=>{if(int.TryParse(wait.Text,out int n))slots[i]=slots[i] with{Wait=Math.Clamp(n,0,10000)};};
                Put(row,wait,1);
                Put(row,Txt(" ms   ·   "+slot.Display.Split("DISPLAY").Last(),12,Sub),2);
                void Move(int j){if(j<0||j>=slots.Count)return;(slots[i],slots[j])=(slots[j],slots[i]);Render();}
                Put(row,Row(Btn("↑",()=>Move(i-1)),Btn("↓",()=>Move(i+1)),Btn("×",()=>{slots.RemoveAt(i);Render();})),3);
                items.Children.Add(row);
            }
        }
        Render();
        var options=new StackPanel();Put(g,options,0,2);
        options.Children.Add(Row(Btn("현재 창 다시 읽기",()=>{slots=DesktopWindows.List().Select(t=>t.Slot).ToList();Render();}),
            Btn("프로그램 추가",()=>{var file=new Microsoft.Win32.OpenFileDialog{Filter="실행 파일|*.exe"};if(file.ShowDialog(w)==true){slots.Add(new(file.FileName,Screen.PrimaryScreen!.DeviceName,.1,.1,.8,.8,false));Render();}}),Txt("순서 · 대기(ms) · 모니터",12,Sub)));
        var profiles=data.Pages.Where(p=>!p.Folder).ToList();
        var profile=Pick(profiles.Select(p=>p.Name).Prepend("프로필 유지"),profiles.FindIndex(p=>p.Id==pad?.Space?.Profile)+1);
        var presets=data.AudioPresets.Keys.ToList();var audio=Pick(presets.Prepend("오디오 프리셋 유지"),presets.IndexOf(pad?.Space?.Preset??"")+1);
        var outputs=AudioCenter.Outputs().ToList();var output=Pick(outputs.Select(d=>d.name).Prepend("출력 장치 유지"),outputs.FindIndex(d=>d.id==pad?.Space?.Output)+1);
        options.Children.Add(profile);options.Children.Add(audio);options.Children.Add(output);
        Put(g,Btn("작업 환경을 버튼으로 저장",()=>{
            if(slots.Count is <1 or >32||name.Text.Trim()==""){MessageBox.Show(w,"이름과 1~32개 창을 지정하세요.");return;}
            var space=new Workspace(slots.ToArray(),profile.SelectedIndex>0?profiles[profile.SelectedIndex-1].Id:"",
                audio.SelectedIndex>0?presets[audio.SelectedIndex-1]:"",output.SelectedIndex>0?outputs[output.SelectedIndex-1].id:"");
            if(pad==null)Add(new Pad(name.Text.Trim(),"workspace","","code",Space:space));else Replace(pad with{Name=name.Text.Trim(),Space=space});
            w.Close();
        },true),0,3);
        w.ShowDialog();
    }
}
