using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Net.NetworkInformation;
using Forms=System.Windows.Forms;
namespace FlowDeck;
internal sealed partial class Shell{
    static readonly Dictionary<string,string> Types=new(){
        ["launch"]="프로그램 실행",["key"]="단축키",["text"]="텍스트 입력",["prompt"]="AI 프롬프트",["plugin"]="플러그인",["macro"]="멀티 액션 매크로",["url"]="웹사이트",["path"]="폴더 열기",["folder"]="하위 버튼 폴더",["profile"]="프로필 전환",["back"]="이전 화면",
        ["transport"]="미디어 명령",["mic"]="마이크 전환",["media"]="미디어 제어",["volume"]="볼륨 슬라이더",["now"]="지금 재생 중",["mixer"]="오디오 패널",["appVolume"]="앱별 볼륨",["output"]="출력 장치 전환",["dial"]="볼륨 다이얼",["meter"]="오디오 레벨",["preset"]="오디오 프리셋",
        ["obs"]="OBS 녹화 상태",["caps"]="Caps Lock",["settings"]="Windows 소리 설정",["stats"]="CPU · RAM",["gpu"]="GPU · 온도",["network"]="네트워크",["disk"]="저장 공간",["ports"]="COM 포트",["adb"]="ADB 도구",["ssh"]="SSH 접속",["window"]="창 배치",["lock"]="화면 잠금"
    };
    static readonly Dictionary<string,string[]> Choices=new(){
        ["transport"]=["toggle","prev","next","mute","up","down"],["adb"]=["devices","screenshot","logcat"],["window"]=["left","right","full","next"]
    };
    int section;
    string selectedPad="";
    readonly Grid inspectorHost=GridOf("*","a,*");
    void Inspector(){
        foreach(var entry in Dashboard.Kinds)Types.TryAdd(entry.Key,entry.Value);
        if(inspectorHost.Children.Count>1)((ScrollViewer)inspectorHost.Children[1]).Content=null;
        props.Children.Clear();inspectorHost.Children.Clear();
        var header=new StackPanel();
        header.Children.Add(Txt("버튼 설정",20,Ink,true));
        Put(inspectorHost,header);Put(inspectorHost,SidebarScroll(props),0,1);
        if(Current is not {} k){Label(props,"버튼을 선택해 주세요.");props.Children.Add(Btn("프로그램 추가",()=>Library(false),true));return;}
        if(selectedPad!=k.Id){selectedPad=k.Id;section=0;}
        var tabs=GridOf("*,*,*,*");tabs.Margin=new Thickness(0,9,0,6);
        string[] labels=["동작","디자인","아이콘","상태"];
        for(int i=0;i<labels.Length;i++){
            int index=i;
            var tab=Btn(labels[i],()=>{section=index;Inspector();},section==index);
            tab.Padding=new Thickness(2,7,2,7);Put(tabs,tab,i);
        }
        header.Children.Add(tabs);
        if(section==3){DynamicSettings(k);return;}
        if(section==1){LayoutSettings(k);return;}
        if(section==2){IconSettings(k);return;}
        if(multi.Count>1)props.Children.Add(Btn("선택 "+multi.Count+"개 일괄 편집",BatchPanel,true));
        Label(props,"이름");var name=Field(k.Name);name.MaxLength=30;props.Children.Add(name);
        name.TextChanged+=(_,_)=>{if(Current?.Id==k.Id && name.Text.Trim()!="")Replace(Current with{Name=name.Text.Trim()},false);};
        Label(props,"동작 유형");var type=Pick(Types.Values,Types.Keys.ToList().IndexOf(k.Kind));props.Children.Add(type);
        type.SelectionChanged+=(_,_)=>{
            string kind=Types.Keys.ElementAt(type.SelectedIndex);
            if(kind=="launch"){Library(true);Inspector();return;}
            string value=kind switch{
                "output"=>AudioCenter.Outputs().FirstOrDefault(x=>x.selected)?.id??"",
                "appVolume"=>AudioCenter.Sessions().FirstOrDefault(x=>x.id>0)?.name??"",
                "preset"=>AudioCenter.Slots[0],
                "timer"=>"60","key"=>"Ctrl+C","url"=>"https://","macro"=>"key Ctrl+N\nwait 400\ntext 작업 메모",
                "folder" or "profile"=>data.Pages.FirstOrDefault(p=>p.Folder==(kind=="folder")&&p.Id!=page.Id)?.Id??"",
                _=>Choices.TryGetValue(kind,out var options)?options[0]:""};
            var label=Dashboard.Kinds.TryGetValue(kind,out var typeName)?typeName:kind is "output" or "appVolume" or "dial" or "meter" or "preset" or "mixer"?Types[kind]:Current!.Name;
            Replace(Current! with{Name=label,Kind=kind,Cycle=null,Extra=null,Value=value,Space=null,Working="",Args="",Port=0,Repeat=0,DoubleTap="",Hold="",Alternate="",LiveGif=false,Projects=null});
        };
        void Select(string[] labels,string[] values){
            if(values.Length==0){Label(props,"먼저 새 폴더 또는 프로필을 만드세요.");return;}
            var pick=Pick(labels,Array.IndexOf(values,k.Value));props.Children.Add(pick);
            if(!values.Contains(k.Value))Replace(Current! with{Value=values[0]},false);
            pick.SelectionChanged+=(_,_)=>Replace(Current! with{Value=values[pick.SelectedIndex]});
        }
        if(k.Kind=="plugin"){props.Children.Add(Btn("플러그인 연결",()=>PluginsPanel(k),true));}else if(k.Kind=="launch"){
            props.Children.Add(Btn("프로그램 바꾸기",()=>Library(true),true));
            var path=Txt(k.Value,11,Sub);path.ToolTip=k.Value;props.Children.Add(path);
        }else if(k.Kind is "folder" or "profile"){
            var choices=data.Pages.Where(p=>p.Folder==(k.Kind=="folder") && p.Id!=page.Id).ToArray();
            Select(choices.Select(p=>p.Name).ToArray(),choices.Select(p=>p.Id).ToArray());
        }else if(k.Kind=="output"){
            var choices=AudioCenter.Outputs();
            var pick=Pick(new[]{"장치 선택"}.Concat(choices.Select(x=>x.name)),Array.FindIndex(choices,x=>x.id==k.Value)+1);
            props.Children.Add(pick);
            if(pick.SelectedIndex==0)Label(props,"저장된 장치가 연결되지 않았습니다.");
            pick.SelectionChanged+=(_,_)=>{if(pick.SelectedIndex>0)Replace(Current! with{Value=choices[pick.SelectedIndex-1].id});};
        }else if(k.Kind=="preset"){
            Select(AudioCenter.Slots,AudioCenter.Slots);
            Label(props,"태블릿 오디오 패널에서 현재 설정을 저장하세요.");
        }else if(k.Kind=="appVolume"){
            var sessions=AudioCenter.Sessions().Where(x=>x.id>0).Select(x=>x.name).ToArray();
            var pick=Pick(new[]{"오디오 앱 선택"}.Concat(sessions),Array.IndexOf(sessions,k.Value)+1);
            props.Children.Add(pick);
            pick.SelectionChanged+=(_,_)=>{if(pick.SelectedIndex>0)Replace(Current! with{Value=sessions[pick.SelectedIndex-1]});};
            Label(props,"프로세스 이름 · 예: chrome");
            var app=Field(k.Value);props.Children.Add(app);
            app.TextChanged+=(_,_)=>Replace(Current! with{Value=System.Text.RegularExpressions.Regex.Replace(app.Text.Trim(),@"(?i)\.exe$","")},false);
        }else if(Choices.TryGetValue(k.Kind,out var values)){
            Select(k.Kind switch{"transport"=>["재생 / 정지","이전","다음","음소거","볼륨 +","볼륨 −"],"adb"=>["연결 기기","화면 캡처","로그 저장"],_=>["왼쪽 절반","오른쪽 절반","전체","다음 모니터"]},values);
        }else if(k.Kind is "key" or "macro" or "text" or "prompt" or "url" or "path" or "ssh"){
            Label(props,k.Kind switch{"key"=>"키 조합 · 직접 누르거나 입력","macro"=>"한 줄에 한 단계","ssh"=>"호스트 또는 SSH 별칭",_=>"내용"});
            var v=Field(k.Value);
            if(k.Kind is "macro" or "text" or "prompt"){v.AcceptsReturn=true;v.Height=125;v.TextWrapping=TextWrapping.Wrap;v.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;}
            if(k.Kind=="key")v.PreviewKeyDown+=(_,e)=>{
                var key=e.Key==Key.System?e.SystemKey:e.Key;
                if(key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)return;
                var mod=Keyboard.Modifiers;
                var combo=(mod.HasFlag(ModifierKeys.Control)?"Ctrl+":"")+(mod.HasFlag(ModifierKeys.Shift)?"Shift+":"")+(mod.HasFlag(ModifierKeys.Alt)?"Alt+":"")+(mod.HasFlag(ModifierKeys.Windows)?"Win+":"")+
                    (key is >=Key.D0 and <=Key.D9?key.ToString()[1..]:key.ToString());
                if(KeyCombination.TryParse(combo,out var parsed)){v.Text=combo;e.Handled=true;}
            };
            v.TextChanged+=(_,_)=>{if(Current?.Id==k.Id)Replace(Current with{Value=v.Text},false);};
            props.Children.Add(v);
            if(k.Kind=="macro"){
                props.Children.Add(Btn("멀티 액션 편집 · 녹화",()=>SequenceDialog(k.Id,v.Text),true));
                var steps=Pick(new[]{"launch "+System.IO.Path.Combine(Environment.SystemDirectory,"notepad.exe"),"key Ctrl+C","wait 500","text 안녕하세요","volume 40","url https://","profile 기본","transport toggle","path C:\\"},0);
                props.Children.Add(steps);props.Children.Add(Btn("단계 추가",()=>v.AppendText("\n"+steps.SelectedItem)));
            }
        }
        if(Dashboard.Kinds.ContainsKey(k.Kind))ToolOptions(k);
        else if(k.Kind=="obs"){
            Label(props,"OBS WebSocket · localhost 4455");
            var password=new PasswordBox{Padding=new Thickness(6)};
            props.Children.Add(password);
            props.Children.Add(Btn("OBS 암호 저장",()=>{
                if(password.Password.Length==0)return;
                var protectedValue=SecretStore.Protect(password.Password);
                if(protectedValue==null){Note("암호 저장 실패");return;}
                data.ObsSecret=protectedValue;password.Clear();data.Save();Note("OBS 암호 저장 완료");
            }));
            props.Children.Add(Btn("저장한 암호 삭제",()=>{data.ObsSecret=null;data.Save();Note("OBS 암호 삭제 완료");}));
        }else SmartOptions(k);
        if(k.Kind=="key"||k.Kind=="transport"&&k.Value is "up" or "down" or "next" or "prev"){
            Label(props,"길게 눌러 반복");
            int[] delays=[0,400,200,100];var repeat=Pick(["끄기","느리게","보통","빠르게"],Array.IndexOf(delays,k.Repeat));
            repeat.SelectionChanged+=(_,_)=>Replace(Current! with{Repeat=delays[repeat.SelectedIndex],DoubleTap="",Hold="",Alternate=""});props.Children.Add(repeat);
        }
    }
    void LayoutSettings(Pad k){
        Label(props,"가로   ×   세로");
        var width=Pick(Enumerable.Range(1,page.Columns).Select(i=>i+"칸"),k.W-1);var height=Pick(Enumerable.Range(1,page.Rows).Select(i=>i+"칸"),k.H-1);
        var sizes=GridOf("*,12,*");Put(sizes,width);Put(sizes,height,2);props.Children.Add(sizes);
        width.SelectionChanged+=(_,_)=>Replace(Current! with{W=width.SelectedIndex+1});
        height.SelectionChanged+=(_,_)=>Replace(Current! with{H=height.SelectedIndex+1});
        Effects(k);
        Label(props,"포인트 색상");var palette=new WrapPanel();
        foreach(var tone in ColorsByName){
            var b=Btn(k.Tone==tone.Key?"✓":"",()=>Batch(t=>t with{Tone=tone.Key}));
            b.Width=b.Height=30;b.Padding=new Thickness(0);b.Foreground=White;b.Background=B(tone.Value);palette.Children.Add(b);
        }
        props.Children.Add(palette);
        props.Children.Add(Btn("모서리 · 그림자 · 애니메이션",()=>StyleDialog(k)));
    }
    void IconSettings(Pad k){
        Label(props,k.Name);
        SuggestIcon(k);
        IconChooser(k);
        if(k.Kind=="launch")props.Children.Add(Btn("프로그램 아이콘 복원",()=>Replace(Current! with{Image=Apps.Icon(k.Value)})));
        props.Children.Add(Btn("이미지 · 움직이는 GIF",()=>{
            var dlg=new Microsoft.Win32.OpenFileDialog{Filter="이미지|*.gif;*.png;*.svg;*.jpg;*.jpeg;*.ico"};
            if(dlg.ShowDialog(this)!=true)return;
            if(FlowDeckIconImage.TryFromFile(dlg.FileName,out var image,out var error))Replace(Current! with{Image=image});
            else Note(error);
        }));
    }
    void NewPage(bool folder){EditPage(new Page{Folder=folder,Name=folder?"새 폴더":"새 프로필"},true);}
    void ProfileOptions()=>EditPage(page,false);
    void EditPage(Page target,bool create){
        var w=Popup("프로필 및 폴더",460,570);var panel=new StackPanel{Margin=new Thickness(22)};w.Content=Scroll(panel);
        Label(panel,target.Folder?"폴더 이름":"프로필 이름");var name=Field(target.Name);panel.Children.Add(name);
        var path=Field(target.App);var auto=new CheckBox{Content="활성 프로그램에 맞춰 자동 전환",IsChecked=data.Auto,Margin=new Thickness(0,10,0,18)};
        if(!target.Folder){
            Label(panel,"연결할 프로그램 이름 · 예: Code.exe, devenv.exe");
            var selectApp=Pick(new[]{"실행 중인 프로그램 선택"}.Concat(programs.Where(a=>a.Running).Select(a=>a.Name)),0);
            selectApp.SelectionChanged+=(_,_)=>{if(selectApp.SelectedIndex>0)path.Text=selectApp.SelectedItem.ToString();};
            panel.Children.Add(selectApp);panel.Children.Add(path);panel.Children.Add(auto);
        }
        var resize=PageOptions(target,panel);
        var row=Row(Btn("저장",()=>{
            if(name.Text.Trim()==""||data.Pages.Any(p=>p!=target&&p.Name==name.Text.Trim())){MessageBox.Show("겹치지 않는 이름을 입력하세요.");return;}
            if(!resize())return;
            target.Name=name.Text.Trim();target.App=path.Text.Trim();data.Auto=auto.IsChecked==true;
            if(create){
                data.Pages.Add(target);
                if(target.Folder){
                    target.Add(new Pad("뒤로","back","","back"));
                    if(page.Add(new Pad(target.Name,"folder",target.Id,"folder",Tone:"amber"))==null)Note("폴더를 만들었습니다. 원하는 버튼에 폴더 동작을 지정하세요.");
                }
            }
            page=target;chosen=page.Keys.FirstOrDefault()?.Id??"";data.Active=page.Id;
            Commit();Refresh();server.Apply(page.Id);w.Close();
        },true));
        if(!create&&(target.Folder||data.Pages.Count(p=>!p.Folder)>1))row.Children.Add(Btn("삭제",()=>{
            if(MessageBox.Show("해당 배치와 연결된 이동 버튼도 지울까요?","삭제",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            data.Pages.Remove(target);foreach(var p in data.Pages)p.Keys.RemoveAll(k=>(k.Kind is "folder" or "profile") && k.Value==target.Id);
            CleanLinks();page=data.Pages.First(p=>!p.Folder);data.Active=page.Id;chosen="";Commit();server.Apply(page.Id);Refresh();w.Close();
        }));
        panel.Children.Add(row);w.ShowDialog();
    }
}
