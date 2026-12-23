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
internal sealed partial class Shell:Window {
    [STAThread] public static void Main(string[] args){
        if(args is ["--watch-update",var parent]&&int.TryParse(parent,out int prior)){WatchUpdate(prior);return;}
        if(args is ["--after-update",var pid]&&int.TryParse(pid,out int old)&&old!=Environment.ProcessId)
            try{using var previous=Process.GetProcessById(old);previous.WaitForExit(15000);}catch(ArgumentException){}
        using var mutex=new Mutex(true,"Local\\FlowDeckDesktop"+(args.Contains("--qa")?"QA":""),out bool first);
        if(!first){MessageBox.Show("트레이에서 Flow Deck을 열어 주세요.");return;}
        var app=new Application();
        app.DispatcherUnhandledException+=(_,e)=>{if(args.Contains("--qa"))File.WriteAllText(System.IO.Path.Combine(Studio.Root,"error.txt"),e.Exception.ToString());else MessageBox.Show(e.Exception.Message,"Flow Deck");e.Handled=true;};
        app.Run(new Shell(args));
    }
    static readonly Brush Ink=B("#16203A"),Blue=B("#176AEE"),Sub=B("#66728B"),Line=B("#DFE5F2"),White=B("#FFFFFF");
    static Brush B(string value)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
    static TextBlock Txt(string t,double size=14,Brush? color=null,bool bold=false)=>new(){
        Text=t,FontSize=size,Foreground=color??Ink,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
        TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
    static Button Btn(string text,Action click,bool primary=false){
        var b=new Button{Content=text,Background=primary?Blue:White,Foreground=primary?Brushes.White:Ink,BorderBrush=primary?Blue:Line,
            FontWeight=FontWeights.SemiBold,Padding=new Thickness(12,8,12,8),Cursor=Cursors.Hand,Margin=new Thickness(3)};
        b.Click+=(_,_)=>click();return b;
    }
    static Grid GridOf(string cols,string rows="*"){
        GridLength L(string s)=>s=="*"?new GridLength(1,GridUnitType.Star):s=="a"?GridLength.Auto:new GridLength(int.Parse(s));
        var g=new Grid();
        foreach(var s in cols.Split(','))g.ColumnDefinitions.Add(new ColumnDefinition{Width=L(s)});
        foreach(var s in rows.Split(','))g.RowDefinitions.Add(new RowDefinition{Height=L(s)});
        return g;
    }
    static T Put<T>(Grid g,T c,int x=0,int y=0,int w=1,int h=1) where T:UIElement{
        Grid.SetColumn(c,x);Grid.SetRow(c,y);Grid.SetColumnSpan(c,w);Grid.SetRowSpan(c,h);g.Children.Add(c);return c;
    }
    static StackPanel Row(params UIElement[] items){var r=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};foreach(var i in items)r.Children.Add(i);return r;}
    static Border Card(UIElement child,int pad=14)=>new(){CornerRadius=new CornerRadius(18),Background=White,BorderBrush=Line,BorderThickness=new Thickness(1),Child=child,Padding=new Thickness(pad)};
    static ScrollViewer Scroll(UIElement c)=>new(){Content=c,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    static ScrollViewer SidebarScroll(UIElement content)=>new(){
        Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,
        HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,PanningMode=PanningMode.VerticalOnly
    };
    static TextBox Field(string text="")=>new(){Text=text,Padding=new Thickness(9,8,9,8),BorderBrush=Line,Foreground=Ink,VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(0,4,0,7)};
    static ComboBox Pick(IEnumerable<string> names,int selected){
        var c=new ComboBox{ItemsSource=names.ToArray(),Padding=new Thickness(8,7,8,7),Margin=new Thickness(0,4,0,8)};
        c.SelectedIndex=Math.Max(0,selected);return c;
    }
    static void Label(Panel panel,string text){
        var l=Txt(text,13,Sub,true);l.Margin=new Thickness(0,9,0,2);panel.Children.Add(l);
    }
    static readonly Dictionary<string,string> Symbols=new(){
        ["cancel"]="\uE71A",["macro"]="\uE8B1",["timer"]="\uE916",["folder"]="\uE8B7",["chrome"]="\uE774",["term"]="\uE756",["code"]="\uE943",["note"]="\uE8A5",
        ["media"]="\uE893",["mute"]="\uE74F",["volume"]="\uE767",["mic"]="\uE720",["copy"]="\uE8C8",
        ["paste"]="\uE77F",["key"]="\uE765",["find"]="\uE721",["play"]="\uE768",["save"]="\uE74E",
        ["back"]="\uE892",["star"]="\uE735",["shot"]="\uE722",["music"]="\uE8D6"};
    static readonly Dictionary<string,string> ColorsByName=new(){["blue"]="#3256F5",["mint"]="#089880",["violet"]="#8152D9",["rose"]="#ED506B",["amber"]="#E99D15",["slate"]="#37445F"};
    static TextBlock Symbol(string id,double size,Brush? color=null){
        var t=Txt(Symbols.GetValueOrDefault(id,"\uE765"),size,color??Blue);
        t.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");t.HorizontalAlignment=HorizontalAlignment.Center;return t;
    }
    readonly Studio data=Studio.Load();
    readonly Bridge server;
    readonly StackPanel nav=new(),props=new();
    readonly Grid board=GridOf("*,*,*,*,*,*","*,*,*");
    readonly TextBlock title=Txt("",25,null,true),status=Txt("",13,Sub,true),info=Txt("",13,Sub);
    readonly Forms.NotifyIcon tray;
    readonly string[] args;
    Page page;
    string chosen="";
    bool quitting;
    Action? qaTheme;
    readonly List<Installed> programs=[];
    public Shell(string[] argv){
        args=argv;
        server=new(data);server.Moved+=()=>{RememberEdit();Refresh();};page=data.Pages.FirstOrDefault(p=>p.Id==data.Active)??data.Pages.First();
        chosen=page.Keys.FirstOrDefault()?.Id??"";
        InitEditing();Title="Flow Deck Desktop"; Width=Math.Min(1360,SystemParameters.WorkArea.Width);Height=Math.Min(850,SystemParameters.WorkArea.Height);
        MinWidth=980;MinHeight=650;WindowStartupLocation=WindowStartupLocation.CenterScreen;
        FontFamily=new FontFamily("Segoe UI Variable Text, Malgun Gothic");FontSize=14;UseLayoutRounding=true;
        const string baseStyles="""
        <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
        <Style TargetType="Button"><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
        <Border CornerRadius="9" Background="{TemplateBinding Background}" Padding="{TemplateBinding Padding}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="1">
        <ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" VerticalAlignment="Center"/></Border>
        <ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter Property="BorderBrush" Value="#7589FF"/><Setter Property="Opacity" Value=".84"/></Trigger>
        <Trigger Property="IsPressed" Value="True"><Setter Property="Opacity" Value=".62"/></Trigger></ControlTemplate.Triggers>
        </ControlTemplate></Setter.Value></Setter></Style>
        <Style TargetType="ComboBox">
          <Setter Property="MinHeight" Value="34"/><Setter Property="MaxDropDownHeight" Value="340"/>
          <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ComboBox">
            <Grid>
              <ToggleButton x:Name="toggle" Focusable="False" ClickMode="Press" IsChecked="{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}">
                <ToggleButton.Template><ControlTemplate TargetType="ToggleButton">
                  <Border x:Name="base" Background="#F3F6FC" BorderBrush="#DFE6F5" BorderThickness="1" CornerRadius="10">
                    <Path Data="M0,0 L4,4 L8,0" Stroke="#546589" StrokeThickness="1.5" HorizontalAlignment="Right" VerticalAlignment="Center" Margin="0,0,12,0"/>
                  </Border>
                  <ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="base" Property="Background" Value="#EAF0FF"/></Trigger>
                    <Trigger Property="IsChecked" Value="True"><Setter TargetName="base" Property="BorderBrush" Value="#4777ED"/></Trigger></ControlTemplate.Triggers>
                </ControlTemplate></ToggleButton.Template>
              </ToggleButton>
              <TextBlock Text="{Binding SelectionBoxItem, RelativeSource={RelativeSource TemplatedParent}}" Margin="10,0,28,0" IsHitTestVisible="False" VerticalAlignment="Center" Foreground="#172845" TextTrimming="CharacterEllipsis"/>
              <Popup x:Name="PART_Popup" IsOpen="{TemplateBinding IsDropDownOpen}" Placement="Bottom" AllowsTransparency="True" Focusable="False">
                <Border Background="White" BorderBrush="#CFDAF4" BorderThickness="1" CornerRadius="12" Padding="5" MinWidth="{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}" MaxHeight="{TemplateBinding MaxDropDownHeight}" MaxWidth="560">
                  <ScrollViewer CanContentScroll="True" VerticalScrollBarVisibility="Auto"><ItemsPresenter/></ScrollViewer>
                </Border>
              </Popup>
            </Grid>
          </ControlTemplate></Setter.Value></Setter>
        </Style>
        <Style TargetType="ComboBoxItem">
          <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ComboBoxItem">
            <Border x:Name="row" Padding="10,7" Background="Transparent" CornerRadius="7"><ContentPresenter/></Border>
            <ControlTemplate.Triggers>
              <Trigger Property="IsSelected" Value="True"><Setter TargetName="row" Property="Background" Value="#EAF1FF"/><Setter Property="Foreground" Value="#145CEA"/></Trigger>
              <Trigger Property="IsHighlighted" Value="True"><Setter TargetName="row" Property="Background" Value="#DDE8FF"/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate></Setter.Value></Setter>
        </Style>
        <Style TargetType="CheckBox">
          <Setter Property="Cursor" Value="Hand"/>
          <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="CheckBox">
            <DockPanel Background="Transparent" MinHeight="24">
              <Border x:Name="track" Width="32" Height="19" Margin="0,0,6,0" CornerRadius="10" Background="#C5CFE3">
                <Ellipse x:Name="knob" Width="15" Height="15" Fill="White" HorizontalAlignment="Left" Margin="2,0"/>
              </Border>
              <ContentPresenter VerticalAlignment="Center" TextElement.Foreground="#263755" TextElement.FontSize="13"/>
            </DockPanel>
            <ControlTemplate.Triggers>
              <Trigger Property="IsChecked" Value="True"><Setter TargetName="track" Property="Background" Value="#2675F8"/><Setter TargetName="knob" Property="HorizontalAlignment" Value="Right"/></Trigger>
              <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="track" Property="BorderBrush" Value="#122F64"/><Setter TargetName="track" Property="BorderThickness" Value="1"/></Trigger>
              <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value=".45"/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate></Setter.Value></Setter>
        </Style>
        <Style TargetType="TextBox"><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="TextBox">
          <Border x:Name="field" BorderThickness="1" BorderBrush="#DFE6F5" CornerRadius="10" Background="#FAFBFF"><ScrollViewer x:Name="PART_ContentHost" VerticalAlignment="{TemplateBinding VerticalContentAlignment}"/></Border>
          <ControlTemplate.Triggers><Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="field" Property="BorderBrush" Value="#3378FA"/></Trigger></ControlTemplate.Triggers>
        </ControlTemplate></Setter.Value></Setter></Style>
        </ResourceDictionary>
        """;
        var root=GridOf("*","72,*,36");Content=root;
        Foreground=Ink;
        var header=GridOf("a,*,a");header.Background=White;
        var logo=GridOf("14,14","14,14");logo.Margin=new Thickness(24,0,12,0);logo.VerticalAlignment=VerticalAlignment.Center;
        for(int i=0;i<4;i++)Put(logo,new Border{Margin=new Thickness(1),CornerRadius=new CornerRadius(3),Background=i==3?B("#7797FF"):Blue},i%2,i/2);
        Put(header,Row(logo,Txt("Flow Deck",24,Ink,true),Txt("     │    ",18,Line),status));
        var fold=Btn("프로필",()=>{});fold.ToolTip="프로필 목록 접기 / 펼치기";
        var theme=Btn("테마",()=>{});theme.ToolTip="밝게 / 어둡게";
        var actions=Row(fold,theme,Btn("도구",ToolsMenu),Btn("AI 사용량",UsagePanel),Btn("QR 연결",Pair),Btn("태블릿에 적용",()=>{Commit();server.Apply(page.Id);Note(server.Status=="연결됨"?"태블릿에 적용했습니다.":"저장했습니다. 연결 후 전송합니다.");},true));
        actions.Margin=new Thickness(0,0,18,0);Put(header,actions,2);Put(root,header);
        var body=GridOf("186,*,10,302");body.Margin=new Thickness(16,16,16,0);Put(root,body,0,1);
        var sidebar=GridOf("*","a,*,a");
        var heading=GridOf("*,a");Put(heading,Txt("프로필",17,null,true));Put(heading,Btn("＋",()=>NewPage(false)),1);
        Put(sidebar,heading);Put(sidebar,SidebarScroll(nav),0,1);
        var bottom=new StackPanel();
        bottom.Children.Add(Btn("오디오 덱 추가",AddAudioPage));
        bottom.Children.Add(Btn("새 폴더",()=>NewPage(true)));
        bottom.Children.Add(Btn("매크로 만들기",()=>Add(new Pad("새 매크로","macro","key Ctrl+N\nwait 400\ntext 작업 메모","code",Tone:"violet"))));
        bottom.Children.Add(Btn("실시간 미리보기",Preview));
        bottom.Children.Add(Btn("설정 · 백업",Preferences));Put(sidebar,bottom,0,2);var rail=Put(body,Card(sidebar,11));
        var shortcuts=Btn("추가 · 설정  ▾",()=>{
            var menu=new ContextMenu();
            foreach(var action in bottom.Children.OfType<Button>()){
                var item=new MenuItem{Header=action.Content};
                item.Click+=(_,_)=>action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));menu.Items.Add(item);
            }
            menu.IsOpen=true;
        });
        Put(sidebar,shortcuts,0,2);
        void FitNavigation(){
            bool collapse=ActualHeight<750;
            shortcuts.Visibility=collapse?Visibility.Visible:Visibility.Collapsed;
            bottom.Visibility=collapse?Visibility.Collapsed:Visibility.Visible;
        }
        SizeChanged+=(_,_)=>FitNavigation();FitNavigation();
        var mid=GridOf("*","78,*,14,70");mid.Margin=new Thickness(18,0,18,0);Put(body,mid,1);
        var desc=GridOf("*,a","a,*");Put(desc,title);var profileButton=Btn("프로필 설정",ProfileOptions);
        profileButton.VerticalAlignment=VerticalAlignment.Center;Put(desc,profileButton,1);
        Put(desc,Txt("버튼을 드래그해 옮기거나 프로그램을 빈칸에 놓으세요.",13,Sub),0,1,2);Put(mid,desc);
        var glass=Card(board,8);glass.Background=new LinearGradientBrush(Color.FromRgb(219,231,255),Color.FromRgb(228,221,255),42);
        Put(mid,glass,0,1);
        var bar=GridOf("a,*,a");Put(bar,Row(Btn("＋ 프로그램",()=>Library(false),true),Btn("동작 추가",()=>Add(new Pad("단축키","key","Ctrl+C","key")))));
        Put(bar,Row(Btn("실행 앱",RunningApps),Btn("복제",()=>{if(Current is {} k)Add(k);}),Btn("삭제",Delete)),2);Put(mid,Card(new Viewbox{Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Child=bar,HorizontalAlignment=HorizontalAlignment.Left},9),0,3);
        Put(body,Card(inspectorHost,15),3);
        var splitter=Put(body,new GridSplitter{HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Stretch,
            ResizeDirection=GridResizeDirection.Columns,ResizeBehavior=GridResizeBehavior.PreviousAndNext,
            Background=Brushes.Transparent,ShowsPreview=true,ToolTip="버튼 설정 너비 조절"},2);
        body.ColumnDefinitions[1].MinWidth=412;
        body.ColumnDefinitions[3].MinWidth=278;
        splitter.DragCompleted+=(_,_)=>{data.InspectorWidth=(int)body.ColumnDefinitions[3].ActualWidth;data.Save();};
        void Fit(){
            bool compact=ActualWidth<1170;
            mid.Margin=new Thickness(data.Narrow?0:compact?8:18,0,0,0);
            body.Margin=new Thickness(compact?8:16,12,compact?8:16,0);
            rail.Visibility=data.Narrow?Visibility.Collapsed:Visibility.Visible;
            fold.Content=data.Narrow?"프로필 ›":"‹ 프로필";
            body.ColumnDefinitions[0].Width=new GridLength(data.Narrow?0:compact?164:186);
            body.ColumnDefinitions[3].MaxWidth=Math.Max(278,Math.Min(500,ActualWidth-body.ColumnDefinitions[0].Width.Value-485));
            body.ColumnDefinitions[3].Width=new GridLength(data.InspectorWidth>0?Math.Clamp(data.InspectorWidth,278,500):compact?278:302);
            mid.RowDefinitions[0].Height=new GridLength(ActualHeight<740?68:78);
        }
        SizeChanged+=(_,_)=>Fit();Fit();
        fold.Click+=(_,_)=>{data.Narrow=!data.Narrow;Fit();data.Save();};
        void Palette(){
            ApplyPalette(baseStyles,root,glass);
            theme.Content=data.Dark?"밝게":"어둡게";
        }
        Palette();
        theme.Click+=(_,_)=>{data.Dark=!data.Dark;Palette();Refresh();data.Save();};
        if(args.Contains("--qa"))qaTheme=()=>theme.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        info.Margin=new Thickness(23,0,12,0);Put(root,info,0,2);
        tray=new Forms.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!)??System.Drawing.SystemIcons.Application,Text="Flow Deck Desktop",Visible=!argv.Contains("--qa")};
        var menu=new Forms.ContextMenuStrip();menu.Items.Add("열기",null,(_,_)=>ShowMain());menu.Items.Add("종료",null,(_,_)=>{quitting=true;Close();});
        tray.ContextMenuStrip=menu;tray.DoubleClick+=(_,_)=>ShowMain();
        Closing+=(_,e)=>{if(!quitting && !args.Contains("--qa")){e.Cancel=true;Hide();}};
        void Session(object sender,Microsoft.Win32.SessionSwitchEventArgs e){
            if(e.Reason==Microsoft.Win32.SessionSwitchReason.SessionLock){server.Locked=true;server.CancelSequence();server.Revoke();}
            if(e.Reason==Microsoft.Win32.SessionSwitchReason.SessionUnlock)server.Locked=false;
        }
        Microsoft.Win32.SystemEvents.SessionSwitch+=Session;
        Closed+=(_,_)=>{Microsoft.Win32.SystemEvents.SessionSwitch-=Session;tray.Dispose();};
        Loaded+=async (_,_)=>{
            if(args.Contains("--tray"))Hide();
            Refresh();
            if(!args.Contains("--qa")){data.Checkpoint();StartUpdates();}
            var scan=Task.Run(Apps.Scan);
            if(args.Contains("--qa")){data.Address="127.0.0.1";data.Port=18877;data.Enabled=true;}
            try{
                if(args is ["--setup",var address,var serial] && !File.Exists(Studio.DataFile) && Addresses().Contains(address)){
                    data.Address=address;data.Serial=serial;data.Enabled=true;
                    await server.Start();data.Save();
                    if(address=="127.0.0.1")await new Commands(data,_=>{}).Adb("reverse",CancellationToken.None);
                    await PairDevice(serial);
                }else if(data.Enabled){
                    await server.Start();
                    if(data.Address=="127.0.0.1"&&!args.Contains("--qa"))await new Commands(data,_=>{}).Adb("reverse",CancellationToken.None);
                    if(args is ["--pair-device",var device])await PairDevice(device);
                }
            }catch(Exception ex){Note(ex.Message);}
            programs.AddRange(await scan);
            if(args is ["--updated",var signal]&&signal.StartsWith("Local\\FlowDeckReady")&&EventWaitHandle.TryOpenExisting(signal,out var ready)){
                using(ready)ready.Set();
            }
            if(args.Contains("--restored"))Note("업데이트 시작 실패로 이전 버전을 복원했습니다.");
            if(args.Contains("--qa")){File.WriteAllText(Path.Combine(Studio.Root,"error.txt"),"");await Verify();}
        };
        var retry=new DispatcherTimer{Interval=TimeSpan.FromSeconds(12)};
        retry.Tick+=async (_,_)=>{
            if(!server.Running||server.Status=="연결됨"||args.Contains("--qa")||server.Locked)return;
            if(data.Address!="127.0.0.1"){
                if(server.LocalOnly&&server.HasAddress()){
                    retry.Stop();
                    try{await server.Stop();await server.Start();}catch(Exception ex){Note(ex.Message);}finally{retry.Start();}
                    return;
                }
                if(!data.UsbFallback||!File.Exists(data.Adb)||data.Serial=="")return;
                retry.Stop();
                try{
                    string serial=data.Serial.StartsWith("adb-")?data.Serial.Split('-').ElementAtOrDefault(1)??"":data.Serial;
                    var devices=await new Commands(data,_=>{}).Adb("devices",CancellationToken.None);
                    if(devices.Split('\n').Any(line=>{
                        var parts=line.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
                        return parts.Length>=2&&parts[0]==serial&&parts[1]=="device";
                    }))
                        await new Commands(new Studio{Adb=data.Adb,Serial=serial,Port=data.Port},_=>{}).Adb("reverse",CancellationToken.None);
                }catch(Exception ex){Note(ex.Message);}finally{retry.Start();}return;
            }
            retry.Stop();
            try{await new Commands(data,_=>{}).Adb("reverse",CancellationToken.None);}catch(Exception ex){Note(ex.Message);}
            finally{retry.Start();}
        };
        retry.Start();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
        timer.Tick+=(_,_)=>{if(!args.Contains("--qa"))_=ScanRules();server.Usage.Tick(server.Status=="연결됨"&&!args.Contains("--qa"));status.MaxWidth=ActualWidth<1150?88:200;status.Text="●  "+server.Status+(server.Status=="연결됨"&&server.Battery!=""?"   "+server.Battery:"");status.Foreground=server.Status=="연결됨"?B("#008862"):Sub;};timer.Start();
        Note("Ctrl + 클릭으로 여러 버튼 선택    ·    Ctrl + Z 실행 취소    ·    우클릭으로 편집");
    }
    void ShowMain(){Show();WindowState=WindowState.Normal;Activate();}
    void Note(string text)=>info.Text=text;
    Pad? Current=>page.Keys.FirstOrDefault(k=>k.Id==chosen);
    void Refresh(){Navigation();RenderGrid();Inspector();}
    void Commit(){server.Prune();data.Save();RememberEdit();server.Apply();}
}
