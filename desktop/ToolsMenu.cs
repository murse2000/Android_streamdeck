using System.Windows;
using System.Windows.Controls;
namespace FlowDeck;
internal sealed partial class Shell {
    void ToolsMenu(){
        var menu=new ContextMenu();
        void Option(string title,Action f){var item=new MenuItem{Header=title};item.Click+=(_,_)=>f();menu.Items.Add(item);}
        Option("Android 앱 다운로드 QR",()=>Pair(true));
        Option("매크로 자동 실행",RulesPanel);Option("연결 진단 · 실행 기록",Health);Option("플러그인 관리",()=>PluginsPanel());
        Option("실행 앱 끌어놓기",RunningApps);Option("선택 버튼 일괄 편집",BatchPanel);
        Option("작업 환경 저장",()=>WorkspaceDialog());
        Option("도구 덱 추가",ToolPage);
        Option("다이내믹 덱 추가",DynamicPage);
        Option("미니 화면 전송 테스트",VideoTest);
        Option("스튜디오 덱 추가",()=>AddTemplate(false));Option("집중 작업 덱 추가",()=>AddTemplate(true));
        Option("화면 · 카메라 공유 모두 해제",()=>{server.Revoke();Inspector();Note("공유 해제 완료");});
        Option("매크로 중지",()=>server.CancelSequence());
        Option("자동화 설정",Automation);
        Option("이전 가상 데스크톱 버튼",()=>Add(new Pad("이전 화면","key","Win+Ctrl+Left","back")));
        Option("다음 가상 데스크톱 버튼",()=>Add(new Pad("다음 화면","key","Win+Ctrl+Right","media")));
        Option("프로필 복제",()=>{
            var p=PageSizes.Clone(page);p.Name+=" 복사본";p.Id=Guid.NewGuid().ToString("N");p.App="";
            var ids=p.Keys.ToDictionary(k=>k.Id,k=>k.Fresh().Id);
            p.Keys=p.Keys.Select(k=>k with{Id=ids[k.Id],Cycle=k.Cycle?.Select(id=>ids.GetValueOrDefault(id,id)).ToArray(),Extra=k.Extra?.Map(id=>ids.GetValueOrDefault(id,id)),DoubleTap=ids.GetValueOrDefault(k.DoubleTap,k.DoubleTap),Hold=ids.GetValueOrDefault(k.Hold,k.Hold),Alternate=ids.GetValueOrDefault(k.Alternate,k.Alternate)}).ToList();
            page=p;data.Active=p.Id;data.Pages.Add(p);chosen="";Commit();Refresh();server.Apply(p.Id);
        });
        Option("실행 취소    Ctrl+Z",()=>History(false));Option("다시 실행    Ctrl+Y",()=>History(true));
        Option("붙여넣기    Ctrl+V",PasteButtons);menu.IsOpen=true;
    }
    void ToolPage(){
        var p=new Page{Name="도구 센터",Columns=7,Rows=4};
        for(int i=2;data.Pages.Any(x=>x.Name==p.Name);i++)p.Name="도구 센터 "+i;
        void AddTool(string type,string name,string icon,string tone="blue",int width=1)=>p.Add(new Pad(name,type,"",icon,W:width,Tone:tone));
        AddTool("windows","실행 중인 창","code","blue",2);AddTool("recent","최근 앱","star","amber");AddTool("projects","프로젝트","folder","amber");AddTool("mixer","오디오","music","violet");AddTool("usb","USB · COM","term","mint");AddTool("android","ADB 기기","code","mint");
        AddTool("stats","CPU · RAM","code","blue",2);AddTool("gpu","GPU","star","violet",2);AddTool("network","네트워크","find","mint",2);AddTool("battery","태블릿","volume","mint");
        AddTool("disk","디스크","folder","amber",2);AddTool("uptime","PC 가동 시간","term","slate",2);AddTool("models","로컬 AI","star","violet",3);
        AddTool("repo","Git","code","blue",2);AddTool("remote","SSH","term","slate",2);AddTool("local","개발 서버","play","mint");AddTool("build","빌드","code");AddTool("workspace","작업 환경","folder","amber");
        page=p;data.Pages.Add(p);data.Active=p.Id;chosen=p.Keys[0].Id;Commit();Refresh();server.Apply(p.Id);
    }
    void ToolOptions(Pad k){
        StudioOptions(k);
        if(k.Kind=="workspace"){
            props.Children.Add(Btn("창 배치와 실행 순서 설정",()=>WorkspaceDialog(Current),true));return;
        }
        if(k.Kind is "repo" or "projects" or "local" or "build"){
            bool folder=k.Kind is "repo" or "projects";
            props.Children.Add(Btn(folder?"폴더 선택":"실행 파일 선택",()=>{
                if(folder){
                    var d=new Microsoft.Win32.OpenFolderDialog();if(d.ShowDialog(this)==true)Replace(Current! with{Value=d.FolderName});
                }else{
                    var d=new Microsoft.Win32.OpenFileDialog{Filter="프로그램|*.exe"};if(d.ShowDialog(this)==true)Replace(Current! with{Value=d.FileName});
                }
            }));
            var path=Txt(k.Value,12,Sub);path.ToolTip=k.Value;props.Children.Add(path);
        }
        if(k.Kind=="android"){
            props.Children.Add(Btn("설치할 APK 지정",()=>{
                var d=new Microsoft.Win32.OpenFileDialog{Filter="Android|*.apk"};
                if(d.ShowDialog(this)==true)Replace(Current! with{Value=d.FileName});
            }));
            Label(props,Path.GetFileName(k.Value));
        }
        void Input(string label,string initial,Func<Pad,string,Pad> update){
            Label(props,label);var field=Field(initial);
            field.LostKeyboardFocus+=(_,_)=>{if(Current?.Id==k.Id&&initial!=field.Text)Replace(update(Current,field.Text.Trim()),false);};
            props.Children.Add(field);
        }
        if(k.Kind=="remote"){
            Input("SSH 별칭 · Linux 상태 자동 조회",k.Value,(p,v)=>p with{Value=v});
            Label(props,"키 로그인 및 등록된 호스트 필요");
        }
        if(k.Kind is "local" or "build"){
            Input("실행 인수",k.Args,(p,v)=>p with{Args=v});
            props.Children.Add(Btn("작업 폴더 선택",()=>{
                var d=new Microsoft.Win32.OpenFolderDialog();if(d.ShowDialog(this)==true)Replace(Current! with{Working=d.FolderName});
            }));
            props.Children.Add(Txt(k.Working,11,Sub));
            if(k.Kind=="local")Input("TCP 포트",k.Port.ToString(),(p,v)=>p with{Port=int.TryParse(v,out int port)&&port is >0 and <=65535?port:0});
        }
    }
    void Automation(){
        var w=Popup("자동화 설정",480,430);var panel=new StackPanel{Margin=new Thickness(22)};w.Content=Scroll(panel);
        panel.Children.Add(Txt("연결 중 자동화",22,Ink,true));
        Label(panel,"연결되면 기본 출력으로 전환할 장치");
        var outputs=AudioCenter.Outputs().ToList();
        var pick=Pick(outputs.Select(d=>d.name).Prepend("자동 전환 끔"),outputs.FindIndex(o=>o.id==data.AutoOutput)+1);panel.Children.Add(pick);
        Label(panel,"CPU · GPU 온도 경고 (°C) · 0은 끔");var temp=Field(data.TemperatureLimit.ToString());panel.Children.Add(temp);
        Label(panel,"AI 잔여량 경고 (%) · 0은 끔");var quota=Field(data.QuotaLimit.ToString());panel.Children.Add(quota);
        var clock=new CheckBox{Content="PC 잠금 시 태블릿 시계 표시",IsChecked=data.ClockOnLock,Margin=new Thickness(0,12,0,14)};panel.Children.Add(clock);
        panel.Children.Add(Btn("저장",()=>{
            if(!int.TryParse(temp.Text,out var t)||t is <0 or >120||!int.TryParse(quota.Text,out var q)||q is <0 or >100){MessageBox.Show("경고 수치를 확인하세요.");return;}
            data.AutoOutput=pick.SelectedIndex>0?outputs[pick.SelectedIndex-1].id:"";data.TemperatureLimit=t;data.QuotaLimit=q;data.ClockOnLock=clock.IsChecked==true;data.Save();w.Close();
        },true));w.ShowDialog();
    }
}
