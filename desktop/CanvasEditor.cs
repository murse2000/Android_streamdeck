using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Screen=System.Windows.Forms.Screen;
namespace FlowDeck;
internal sealed partial class Shell {
    void AddTemplate(bool focus){
        var p=new Page{Name=focus?"집중 작업":"스튜디오",Style=new(Theme:focus?2:1,Glass:24,Gap:11,Motion:!focus)};
        var name=p.Name;
        for(int i=2;data.Pages.Any(t=>t.Name==p.Name);i++)p.Name=name+" "+i;
        void Tile(string title,string kind,string icon,int w=1,int h=1,string tone="blue",string value="")=>
            p.Add(new Pad(title,kind,value,icon,W:w,H:h,Tone:tone));
        Tile("AI 에이전트","agents","star",3,2,"violet");
        if(focus){
            Tile("집중 25분","timer","timer",2,1,"mint","1500");Tile("저장","key","save",value:"Ctrl+S");
            Tile("재생","media","music",3);Tile("볼륨","volume","volume",2);
            Tile("복사","key","copy",value:"Ctrl+C");Tile("붙여넣기","key","paste",value:"Ctrl+V");
        }else{
            Tile("미니 화면","screen","shot",3,2);Tile("웹캠","camera","shot");
            Tile("작업 로그","tail","term",2,1,"slate");Tile("1분","timer","timer",1,1,"mint","60");
        }
        Tile("멀티 액션","macro","macro",value:"wait 1000");Tile("중지","cancel","cancel",tone:"rose");
        page=p;data.Pages.Add(p);data.Active=p.Id;chosen=p.Keys[0].Id;Commit();Refresh();server.Apply(p.Id);
    }
    void StudioOptions(Pad k){
        if(k.Kind=="cycle")CycleOptions(k);
        if(k.Kind=="timer"){
            Label(props,"카운트다운 · 초 (1~86400)");
            var f=Field(k.Value);props.Children.Add(f);
            f.LostKeyboardFocus+=(_,_)=>{if(Current?.Id==k.Id&&int.TryParse(f.Text,out var n))Replace(Current with{Value=Math.Clamp(n,1,86400).ToString()},false);};
        }
        if(k.Kind=="agents")Label(props,"프로젝트 · 작업 기록 · 사용량");
        if(k.Kind is not ("screen" or "camera" or "tail"))return;
        var source=server.Source(k);
        Label(props,source==null?"이 PC에서 공유할 소스 선택":"공유 허용됨 · PC 잠금 시 해제");
        if(source!=null)props.Children.Add(Txt(source.Window?.Title??(source.Kind=="screen"?source.Crop.ToString():source.Kind=="camera"?"비디오 입력":source.Target.StartsWith("job:")?"빌드 · 서버 출력":Path.GetFileName(source.Target)),12,Sub));
        void Share(MiniSource? s){if(Current?.Id==k.Id){server.Share(k,s);Inspector();}}
        if(k.Kind=="screen"){
            int[] rates=[0,5,10,15,30,60];
            var speed=Pick(["자동 · 15 / 확대 30 FPS","5 FPS","10 FPS","15 FPS","30 FPS","60 FPS · 지원 기기"],Array.IndexOf(rates,k.Fps));
            props.Children.Add(speed);
            speed.SelectionChanged+=(_,_)=>{if(Current?.Id==k.Id&&speed.SelectedIndex>=0)Replace(Current with{Fps=rates[speed.SelectedIndex]},false);};
            var reconnect=new CheckBox{Content="같은 앱 재실행 시 다시 공유",IsChecked=source?.Reconnect==true,Margin=new Thickness(0,4,0,6)};
            reconnect.ToolTip="동일한 실행 파일의 창이 하나일 때만 다시 공유합니다. 마우스 권한은 초기화됩니다.";
            reconnect.Click+=(_,_)=>{if(source?.Window!=null)Share(source with{Reconnect=reconnect.IsChecked==true});};
            props.Children.Add(reconnect);
            var mouse=new CheckBox{Content="클릭 · 드래그 · 휠 허용",IsChecked=source?.Control==true};
            props.Children.Add(mouse);
            mouse.Click+=(_,_)=>{if(source!=null)Share(source with{Control=mouse.IsChecked==true});};
            props.Children.Add(Btn("프로그램 창 선택",()=>{
                var w=Popup("공유할 창 선택",540,510);var panel=new StackPanel{Margin=new Thickness(18)};w.Content=Scroll(panel);
                foreach(var item in DesktopWindows.List())panel.Children.Add(Btn(item.Title,()=>{
                    Share(new("screen",item.Key,Window:item,Control:mouse.IsChecked==true,Reconnect:reconnect.IsChecked==true));w.Close();
                }));
                w.ShowDialog();
            }));
            props.Children.Add(Btn("드래그로 공유 영역 선택",()=>{
                var selection=PickRegion();
                if(selection!=null)Share(selection with{Control=mouse.IsChecked==true});
            }));
            props.Children.Add(Btn("모니터 영역 지정",()=>{
                var w=Popup("공유할 화면 영역",440,420);var panel=new StackPanel{Margin=new Thickness(22)};w.Content=Scroll(panel);
                var displays=Screen.AllScreens;var select=Pick(displays.Select(s=>$"{s.DeviceName}   {s.Bounds.Width} × {s.Bounds.Height}"),0);
                panel.Children.Add(select);Label(panel,"모니터 왼쪽 위 기준 X, Y, 너비, 높이 (px)");
                var f=Field("0,0,640,360");panel.Children.Add(f);
                Label(panel,"이 영역에 나타나는 다른 창도 공유됩니다.");
                panel.Children.Add(Btn("영역 공유",()=>{
                    var a=f.Text.Split(',');var b=displays[select.SelectedIndex];
                    if(a.Length!=4||!int.TryParse(a[0],out int x)||!int.TryParse(a[1],out int y)||!int.TryParse(a[2],out int width)||!int.TryParse(a[3],out int height)||
                        width<2||height<2||x<0||y<0||(long)x+width>b.Bounds.Width||(long)y+height>b.Bounds.Height){MessageBox.Show("모니터 내부 좌표를 입력하세요.");return;}
                    Share(new("screen",b.DeviceName,new(b.Bounds.X+x,b.Bounds.Y+y,width,height),Control:mouse.IsChecked==true));w.Close();
                },true));w.ShowDialog();
            }));
        }else if(k.Kind=="tail"){
            props.Children.Add(Btn("터미널 · 로그 파일 선택",()=>{
                var d=new Microsoft.Win32.OpenFileDialog{Filter="로그|*.txt;*.log;*.out"};
                if(d.ShowDialog(this)==true)Share(new("tail",d.FileName));
            }));
            foreach(var job in data.Pages.SelectMany(p=>p.Keys).Where(t=>t.Kind is "local" or "build"))
                props.Children.Add(Btn("출력 · "+job.Name,()=>Share(new("tail","job:"+job.Id))));
        }else{
            var camera=Btn("웹캠 선택",()=>{});props.Children.Add(camera);
            camera.Click+=async (_,_)=>{
                try{
                    var devices=await Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(Windows.Devices.Enumeration.DeviceClass.VideoCapture);
                    if(devices.Count==0){Note("카메라 없음");return;}
                    var menu=new ContextMenu();
                    foreach(var d in devices){var item=new MenuItem{Header=d.Name};item.Click+=(_,_)=>Share(new("camera",d.Id));menu.Items.Add(item);}
                    menu.IsOpen=true;
                }catch{Note("카메라 권한을 확인하세요.");}
            };
        }
        if(source!=null)props.Children.Add(Btn("공유 해제",()=>Share(null)));
    }
    Func<CanvasStyle> CanvasOptions(Page p,StackPanel panel){
        var s=p.Style;
        Label(panel,"캔버스 · 테마");
        var theme=Pick(new[]{"기본","오로라","민트","피치"},Math.Clamp(s.Theme,0,3));panel.Children.Add(theme);
        var free=new CheckBox{Content="자유 배치 · 정렬선",IsChecked=s.Free,Margin=new Thickness(6)};
        var motion=new CheckBox{Content="움직이는 배경",IsChecked=s.Motion,Margin=new Thickness(6)};
        panel.Children.Add(Row(free,motion));
        Slider SliderFor(string title,int current,int min,int max){
            var t=Txt(title,13,Sub);panel.Children.Add(t);
            var slider=new Slider{Minimum=min,Maximum=max,Value=current,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(0,6,0,10)};
            void Show()=>t.Text=title+"   "+(slider.Value==min&&min<=0?"기본":slider.Value.ToString("0"));
            slider.ValueChanged+=(_,_)=>Show();Show();panel.Children.Add(slider);return slider;
        }
        var gap=SliderFor("버튼 간격",s.Gap,0,24);var blur=SliderFor("배경 흐림",s.Blur,0,30);var glass=SliderFor("유리 투명도 %",s.Glass,-1,65);
        CanvasStyle CurrentStyle()=>new(free.IsChecked==true,(int)gap.Value,(int)blur.Value,(int)glass.Value,theme.SelectedIndex,motion.IsChecked==true);
        void Update(){server.CanvasPreview=(p.Id,CurrentStyle());server.InvalidatePreview();}
        foreach(var slider in new[]{gap,blur,glass})slider.ValueChanged+=(_,_)=>Update();
        free.Click+=(_,_)=>Update();motion.Click+=(_,_)=>Update();theme.SelectionChanged+=(_,_)=>Update();
        panel.Unloaded+=(_,_)=>{server.CanvasPreview=null;server.InvalidatePreview();};return CurrentStyle;
    }
    void DesignOptions(Pad k){
        Label(props,"아이콘 위치 · 이름 정렬");
        var side=Pick(new[]{"위","왼쪽","오른쪽"},k.Side);var align=Pick(new[]{"가운데","왼쪽","오른쪽"},k.Align);
        var positions=GridOf("*,10,*");Put(positions,side);Put(positions,align,2);props.Children.Add(positions);
        side.SelectionChanged+=(_,_)=>Batch(t=>t with{Side=side.SelectedIndex});
        align.SelectionChanged+=(_,_)=>Batch(t=>t with{Align=align.SelectedIndex});
    }
    void SuggestIcon(Pad k){
        string suggestion=(k.Name+" "+k.Kind).ToLowerInvariant() switch{
            var n when n.Contains("복사")=>"copy",var n when n.Contains("붙여")=>"paste",var n when n.Contains("저장")=>"save",
            var n when n.Contains("음악")||n.Contains("media")=>"music",var n when n.Contains("volume")||n.Contains("볼륨")=>"volume",
            var n when n.Contains("폴더")||n.Contains("folder")=>"folder",var n when n.Contains("mic")=>"mic",
            var n when n.Contains("tail")||n.Contains("터미널")=>"term",var n when n.Contains("screen")||n.Contains("camera")=>"shot",
            var n when n.Contains("agents")=>"star",var n when n.Contains("timer")=>"play",_=>k.Kind=="key"?"key":"code"};
        var button=Btn("",()=>Batch(t=>t with{Icon=suggestion,Image=""}));
        button.Content=Row(Symbol(suggestion,16),Txt("   추천 아이콘 적용",13));props.Children.Add(button);
    }
}
