using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
namespace FlowDeck;

internal sealed partial class Shell {
    void ActionOptions(Pad k){
        var panel=new StackPanel();
        var all=data.Pages.SelectMany(p=>p.Keys.Where(t=>t.Id!=k.Id).Select(t=>(t.Id,t.Kind,title:p.Name+" · "+t.Name))).ToList();
        var a=k.Extra??new();
        void Set(string label,string id,Func<Actions,string,Actions> update,bool app=false){
            var items=all.Where(x=>app?x.Kind=="launch":x.Kind is "launch" or "key" or "macro" or "timer" or "cancel" or "folder" or "profile" or "url" or "text" or "prompt" or "transport" or "mic" or "window" or "settings" or "caps" or "path" or "build" or "local").ToList();
            var select=Pick(items.Select(t=>t.title).Prepend("사용 안 함"),items.FindIndex(t=>t.Id==id)+1);
            Label(panel,label);panel.Children.Add(select);
            select.SelectionChanged+=(_,_)=>{
                if(Current?.Id==k.Id&&select.SelectedIndex>=0)Replace(Current with{Extra=update(Current.Extra??new(),select.SelectedIndex==0?"":items[select.SelectedIndex-1].Id)},false);
            };
        }
        Set("← 왼쪽",a.Left,(s,v)=>s with{Left=v});Set("→ 오른쪽",a.Right,(s,v)=>s with{Right=v});
        Set("↑ 위",a.Up,(s,v)=>s with{Up=v});Set("↓ 아래",a.Down,(s,v)=>s with{Down=v});
        Set("이 프로그램이 실행 중이면",a.When,(s,v)=>s with{When=v},true);
        Set("기본 동작 대신 실행",a.Then,(s,v)=>s with{Then=v});
        Set("성공 시 켜짐 표시 전환",a.Link,(s,v)=>s with{Link=v});
        props.Children.Add(new Expander{Foreground=Ink,Header="스와이프 · 조건 · 상태 연동",Content=panel,Margin=new Thickness(2,8,0,8)});
    }
    void SequenceDialog(string id,string value){
        var w=Popup("멀티 액션 편집기",660,600);
        var g=GridOf("*","54,*,52,54,54");g.Margin=new Thickness(20);w.Content=g;
        Put(g,Txt("실행 순서   ·   단계를 끌어서 이동",19,Ink,true));
        var steps=value.Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries).ToList();
        var list=new ListBox{AllowDrop=true,FontSize=15,Padding=new Thickness(8)};
        Put(g,list,0,1);
        var field=Field();Put(g,field,0,2);
        void Draw(int index){
            list.ItemsSource=steps.Select((s,i)=>$"{i+1:00}     {s}").ToArray();
            list.SelectedIndex=Math.Min(steps.Count-1,index);
            if(list.SelectedItem!=null)list.ScrollIntoView(list.SelectedItem);
        }
        list.SelectionChanged+=(_,_)=>{if(list.SelectedIndex>=0)field.Text=steps[list.SelectedIndex];};
        Draw(0);
        int from=-1;Point start=default;
        list.PreviewMouseLeftButtonDown+=(_,e)=>{start=e.GetPosition(list);from=list.ItemContainerGenerator.IndexFromContainer(ItemsControl.ContainerFromElement(list,(DependencyObject)e.OriginalSource)??list);};
        list.MouseMove+=(_,e)=>{if(from>=0&&e.LeftButton==MouseButtonState.Pressed&&(e.GetPosition(list)-start).Length>6){
            DragDrop.DoDragDrop(list,new DataObject("Sequence",from),DragDropEffects.Move);from=-1;}};
        list.Drop+=(_,e)=>{
            if(e.Data.GetData("Sequence") is not int i||i<0||i>=steps.Count)return;
            int to=list.ItemContainerGenerator.IndexFromContainer(ItemsControl.ContainerFromElement(list,(DependencyObject)e.OriginalSource)??list);
            var line=steps[i];steps.RemoveAt(i);if(to<0)to=steps.Count;steps.Insert(to,line);Draw(to);
        };
        var choice=Pick(new[]{"key Ctrl+C","waitwindow notepad.exe","if notepad.exe","else","end","repeat 3","breakif !notepad.exe","wait 500","text 안녕하세요","volume 40","transport toggle","url https://","profile 기본","mic","window left","launch "+Path.Combine(Environment.SystemDirectory,"notepad.exe")},0);
        choice.Width=255;Put(g,Row(choice,Btn("추가",()=>{steps.Add((string)choice.SelectedItem);Draw(steps.Count-1);}),
            Btn("수정",()=>{int i=list.SelectedIndex;if(i>=0&&field.Text.Trim()!=""){steps[i]=field.Text.Trim();Draw(i);}}),
            Btn("삭제",()=>{int i=list.SelectedIndex;if(i>=0){steps.RemoveAt(i);Draw(i);}})),0,3);
        Put(g,Row(Btn("키 · 클릭 녹화",()=>{var recorded=RecordInput(w,64-steps.Count);steps.AddRange(recorded);Draw(steps.Count-1);}),
            Btn("조건 도움말",()=>MessageBox.Show(w,"waitwindow 앱.exe  ·  표시 창을 최대 30초 대기\nif 앱.exe / else / end  ·  실행 분기\nrepeat 3 / breakif !앱.exe / end  ·  창이 사라지면 중단\n창 제목 일부도 가능합니다. 한 줄에 한 단계씩 입력하세요.")),Btn("취소",w.Close),Btn("순서 저장",()=>{
                if(steps.Count is <1 or >64){MessageBox.Show("1~64단계를 지정하세요.");return;}
                try{Flow.Parse(string.Join("\n",steps));}catch(Exception e){MessageBox.Show(w,e.Message);return;}
                if(Current?.Id==id)Replace(Current with{Value=string.Join("\n",steps)});w.Close();
            },true)),0,4);
        w.ShowDialog();
    }
    // Capture only input directed at a visible, local rehearsal surface.
    static List<string> RecordInput(Window owner,int limit){
        var commands=new List<string>();
        if(limit<1)return commands;
        var overlay=new Window{Owner=owner,WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=new SolidColorBrush(Color.FromArgb(36,24,60,150)),
            Left=SystemParameters.VirtualScreenLeft,Top=SystemParameters.VirtualScreenTop,Width=SystemParameters.VirtualScreenWidth,Height=SystemParameters.VirtualScreenHeight,Topmost=true};
        var title=Txt("●  연습 녹화  ·  실제 클릭 없이 단축키와 클릭 위치 기록   F8 완료   Esc 취소",18,White,true);
        overlay.Content=new Border{Child=title,VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Center,Padding=new Thickness(20),Background=Blue};
        var clock=Stopwatch.StartNew();
        void Append(string s){
            if(commands.Count>0&&commands.Count+1<limit&&clock.ElapsedMilliseconds>100)commands.Add("wait "+Math.Min(clock.ElapsedMilliseconds,30000));
            clock.Restart();commands.Add(s);
            title.Text=$"●  녹화 중   {commands.Count}단계   ·   F8 완료   Esc 취소";
            if(commands.Count>=limit)overlay.DialogResult=true;
        }
        overlay.PreviewKeyDown+=(_,e)=>{
            var k=e.Key==Key.System?e.SystemKey:e.Key;e.Handled=true;
            if(k==Key.Escape){overlay.DialogResult=false;return;}
            if(k==Key.F8){overlay.DialogResult=true;return;}
            if(e.IsRepeat||k is Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LeftCtrl or Key.RightCtrl or Key.LWin or Key.RWin)return;
            var m=Keyboard.Modifiers;
            var combo=(m.HasFlag(ModifierKeys.Control)?"Ctrl+":"")+(m.HasFlag(ModifierKeys.Shift)?"Shift+":"")+(m.HasFlag(ModifierKeys.Alt)?"Alt+":"")+(m.HasFlag(ModifierKeys.Windows)?"Win+":"")+(k is >=Key.D0 and <=Key.D9?k.ToString()[1..]:k.ToString());
            if(KeyCombination.TryParse(combo,out var parsed))Append("key "+combo);
            else title.Text="지원하지 않는 키   ·   F8 완료   Esc 취소";
        };
        overlay.MouseDown+=(_,e)=>{
            if(e.ChangedButton is not (MouseButton.Left or MouseButton.Right))return;
            var p=System.Windows.Forms.Cursor.Position;Append($"click {p.X},{p.Y},"+(e.ChangedButton==MouseButton.Right?"right":"left"));
        };
        return overlay.ShowDialog()==true?commands:[];
    }
}
