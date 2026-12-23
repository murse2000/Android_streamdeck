using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
namespace FlowDeck;

internal sealed partial class Shell {
    void UsagePanel(){
        var w=Popup("AI 사용량",650,630);
        var panel=new StackPanel{Margin=new Thickness(24)};
        w.Content=Scroll(panel);
        var usage=server.Usage;
        var title=GridOf("*,a");
        Put(title,Txt("AI 잔여량",23,Ink,true));
        var refresh=Put(title,Btn("새로고침",()=>usage.Tick(false,true)),1);
        panel.Children.Add(title);
        var master=new CheckBox{Content="AI 잔여량 조회 및 전송",IsChecked=data.Usage,Margin=new Thickness(2,16,0,6)};
        panel.Children.Add(master);
        panel.Children.Add(Txt("연결 중 3분마다 직접 조회합니다. 표시할 서비스를 선택하세요.",13,Sub));
        var checks=new List<CheckBox>();
        var messages=new List<TextBlock>();
        var bars=new List<Grid>();
        var hints=new[]{"Codex CLI","OpenCode 로그인 또는 Go 키","Claude Code","Antigravity CLI"};
        for(int i=0;i<DirectUsage.Names.Length;i++){
            var name=DirectUsage.Names[i];
            var g=GridOf("172,*,188","27,22");
            var check=Put(g,new CheckBox{Content=name,IsChecked=!data.HiddenServices.Contains(name),VerticalAlignment=VerticalAlignment.Center,FontWeight=FontWeights.SemiBold});
            checks.Add(check);
            Put(g,Txt(hints[i],11,Sub),0,1);
            bars.Add(Put(g,GridOf("*,*,*"),1,0,1,2));
            messages.Add(Put(g,Txt("",12,Sub),2,0,1,2));
            messages[i].TextAlignment=TextAlignment.Right;
            var card=Card(g,10);card.Margin=new Thickness(0,8,0,0);panel.Children.Add(card);
        }
        var key=new PasswordBox{Padding=new Thickness(8),MaxLength=1024};
        Label(panel,"OpenCode Go 키 · 기본값은 이 PC의 OpenCode 로그인");
        var row=GridOf("*,a");
        Put(row,key);
        var clear=Put(row,new CheckBox{Content="저장한 키 삭제",IsEnabled=data.GoSecret!=null,Margin=new Thickness(12,0,0,0),VerticalAlignment=VerticalAlignment.Center},1);
        panel.Children.Add(row);
        Label(panel,data.GoSecret==null?"자동 조회가 안 될 때만 입력하세요.":"저장된 키가 있습니다. 빈칸으로 두면 유지합니다.");
        var actions=Row(Btn("저장",()=>{
            string? secret=clear.IsChecked==true?null:data.GoSecret;
            if(!string.IsNullOrWhiteSpace(key.Password)){
                secret=SecretStore.Protect(key.Password.Trim());
                if(secret==null){MessageBox.Show(w,"키를 안전하게 저장할 수 없습니다.");return;}
            }
            data.GoSecret=secret;data.Usage=master.IsChecked==true;
            data.HiddenServices=DirectUsage.Names.Where((_,i)=>checks[i].IsChecked!=true).ToArray();
            data.Save();usage.Reset();usage.Tick(server.Status=="연결됨");w.Close();
        },true),Btn("닫기",w.Close));
        actions.Margin=new Thickness(0,8,0,0);actions.HorizontalAlignment=HorizontalAlignment.Right;
        panel.Children.Add(actions);
        void Update(){
            refresh.IsEnabled=data.Usage;
            for(int i=0;i<checks.Count;i++){
                checks[i].IsEnabled=master.IsChecked==true;
                messages[i].Text=usage.Enabled(i)?usage.Status(i):"꺼짐";
                var limits=usage.Snapshot.FirstOrDefault(x=>x.name==DirectUsage.Names[i])?.limits??[];
                var grid=bars[i];grid.Children.Clear();
                for(int j=0;j<limits.Length;j++){
                    var q=limits[j];
                    string label=q.period switch{"5H"=>"5시간","W"=>"주간",_=>"월간"};
                    var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(3)};
                    stack.Children.Add(Txt(label+" "+(q.remaining is int n?n+"%":"—"),11,Ink,true));
                    stack.Children.Add(new ProgressBar{Height=5,Margin=new Thickness(0,5,0,0),Maximum=100,Value=q.remaining??0,BorderThickness=new Thickness(0),Background=Line,Foreground=q.remaining<15?B("#DF4865"):Blue});
                    Put(grid,stack,j);
                }
            }
        }
        var tick=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
        tick.Tick+=(_,_)=>Update();w.Closed+=(_,_)=>tick.Stop();
        Update();tick.Start();w.ShowDialog();
    }
}
