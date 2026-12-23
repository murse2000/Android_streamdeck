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
internal sealed partial class Shell {
    async Task PairDevice(string serial){
        if(!server.Running || string.IsNullOrWhiteSpace(serial))throw new Exception("ADB 기기 번호와 연결 서버를 확인하세요.");
        var psi=new ProcessStartInfo(data.Adb){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(var a in new[]{"-s",serial,"shell"})psi.ArgumentList.Add(a);
        using var p=Process.Start(psi)!;
        var stdout=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();
        await p.StandardInput.WriteLineAsync("am start -n dev.flow.deck/.MainActivity -d '"+server.Qr+"' >/dev/null 2>&1 && echo FLOW_OK");
        p.StandardInput.Close();
        await p.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(12));
        if(!(await stdout).Contains("FLOW_OK"))throw new Exception("기기 연결과 앱 설치를 확인하세요.");
    }
    static List<string> Addresses()=>NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up)
            .SelectMany(n=>n.GetIPProperties().UnicastAddresses).Select(a=>a.Address)
            .Where(a=>a.AddressFamily==System.Net.Sockets.AddressFamily.InterNetwork)
            .Where(a=>{var b=a.GetAddressBytes();return b[0]==10||b[0]==192&&b[1]==168||b[0]==172&&b[1]>=16&&b[1]<=31;})
            .Select(a=>a.ToString()).Distinct().Append("127.0.0.1").ToList();
    static Image QrImage(string payload){
        var png=Apps.Image(Convert.ToBase64String(FlowDeckQr.CreatePng(payload,8)));
        var image=new Image{Source=png,Width=264,Height=264,SnapsToDevicePixels=true};
        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.NearestNeighbor);
        return image;
    }
    void Pair()=>Pair(false);
    void Pair(bool download){
        var w=Popup("Flow Deck 연결 설정",760,625);var g=GridOf("*,*");g.Margin=new Thickness(22);w.Content=g;
        var left=new StackPanel{Margin=new Thickness(0,0,16,0)};Put(g,Scroll(left));
        var right=GridOf("*","a,*");
        var tabs=GridOf("*,*");Put(right,tabs);
        var panel=new StackPanel{Margin=new Thickness(8,12,8,0)};
        Put(right,Scroll(panel),0,1);Put(g,Card(right),1);
        left.Children.Add(Txt("태블릿 연결",21,Ink,true));
        var addresses=Addresses();
        Label(left,"Wi-Fi / USB 테더링 주소");
        var addr=Pick(addresses.Select(a=>a=="127.0.0.1"?"ADB (USB / 무선) · 127.0.0.1":a),data.Enabled?addresses.IndexOf(data.Address):0);
        left.Children.Add(addr);
        Label(left,"포트");var port=Field(data.Port.ToString());left.Children.Add(port);
        Label(left,"ADB 실행 파일");var adb=Field(data.Adb);left.Children.Add(adb);
        Label(left,"ADB 기기 번호 · 한 대일 때 생략");var serial=Field(data.Serial);left.Children.Add(serial);
        var fallback=new CheckBox{Content="Wi-Fi 끊김 시 USB ADB도 허용",IsChecked=data.UsbFallback,Margin=new Thickness(0,5,0,6)};
        left.Children.Add(fallback);
        var message=Txt("",13,Sub);message.TextWrapping=TextWrapping.Wrap;
        void Code(){
            tabs.Children.Clear();
            Put(tabs,Btn("PC 연결",()=>{download=false;Code();},!download));
            Put(tabs,Btn("앱 다운로드",()=>{download=true;Code();},download),1);
            panel.Children.Clear();
            if(download){
                string url=FlowDeckQr.AndroidInstallUrl;
                var title=Txt("Android  ·  "+FlowDeckQr.ReleaseTag,18,Ink,true);
                title.HorizontalAlignment=HorizontalAlignment.Center;
                title.Margin=new Thickness(0,0,0,10);panel.Children.Add(title);
                panel.Children.Add(QrImage(url));
                var help=Txt("태블릿 기본 카메라로 스캔하면 GitHub에서 APK를 받습니다. 설치 후 Flow Deck에서 PC 연결 QR을 스캔하세요.",13,Sub);
                help.TextWrapping=TextWrapping.Wrap;help.TextTrimming=TextTrimming.None;
                help.Margin=new Thickness(0,12,0,8);panel.Children.Add(help);
                var copy=Btn("다운로드 링크 복사",()=>{Clipboard.SetText(url);message.Text="APK 다운로드 링크를 복사했습니다.";});
                copy.ToolTip=url;panel.Children.Add(copy);
                return;
            }
            if(!server.Running){Label(panel,"왼쪽에서 연결을 시작하세요.");return;}
            panel.Children.Add(Txt(data.Address+":"+data.Port,18,Blue,true));
            panel.Children.Add(QrImage(server.Qr));
            var pin=Txt(server.Fingerprint,13);pin.TextWrapping=TextWrapping.Wrap;pin.FontFamily=new FontFamily("Consolas");
            Label(panel,"인증서 지문");panel.Children.Add(pin);
            var tip=Txt("태블릿 설정에서 QR을 촬영한 후 지문을 확인하세요. 이 QR은 공유하지 마세요.",13,Sub);tip.Margin=new Thickness(0,15,0,0);tip.TextWrapping=TextWrapping.Wrap;panel.Children.Add(tip);
        }
        async void Connect(bool rotate){
            try{
                if(!int.TryParse(port.Text,out int n)||n is <1024 or >65535)throw new Exception("포트 범위는 1024~65535입니다.");
                left.IsEnabled=false;
                await server.Stop();data.Enabled=false;
                data.UsbFallback=fallback.IsChecked==true;data.Address=addresses[addr.SelectedIndex];data.Port=n;data.Adb=adb.Text.Trim();data.Serial=serial.Text.Trim();
                if(rotate)server.Rotate();
                await server.Start();data.Enabled=true;data.Save();download=false;Code();
                message.Text=data.Address=="127.0.0.1"?await new Commands(data,_=>{}).Adb("reverse",CancellationToken.None):"서버 실행 중 · 동일 네트워크에서 연결하세요.";
            }catch(Exception ex){message.Text=ex.Message;Code();}finally{left.IsEnabled=true;}
        }
        left.Children.Add(Btn("저장하고 연결 QR 생성",()=>Connect(false),true));
        left.Children.Add(Row(Btn("서버 중지",async ()=>{await server.Stop();data.Enabled=false;data.Save();Code();message.Text="중지됨";}),
            Btn("토큰 재발급",()=>{if(MessageBox.Show("기존 연결을 해제하고 새 토큰을 만들까요?","재발급",MessageBoxButton.YesNo)==MessageBoxResult.Yes)Connect(true);})));
        left.Children.Add(Btn("지정한 ADB 기기에 연결 요청",async ()=>{
            try{await PairDevice(serial.Text.Trim());message.Text="태블릿에서 지문을 확인해 주세요.";}catch(Exception ex){message.Text=ex.Message;}
        }));
        left.Children.Add(message);Code();
        if(args.Contains("--qa")&&args.Contains("--qr-test")&&download){
            w.ContentRendered+=(_,_)=>{
                var bitmap=new RenderTargetBitmap((int)g.ActualWidth,(int)g.ActualHeight,96,96,PixelFormats.Pbgra32);
                var visual=new DrawingVisual();
                using(var dc=visual.RenderOpen())dc.DrawRectangle(new VisualBrush(g),null,new Rect(g.RenderSize));
                bitmap.Render(visual);
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var file=File.Create(Path.Combine(Studio.Root,"download-qr.png"));encoder.Save(file);w.Close();
            };
        }
        w.ShowDialog();
    }
    async Task Verify(){
        var path=Studio.Root;
        data.Pages.RemoveAll(p=>p.Name=="검증");page=data.Pages[0];data.Active=page.Id;chosen=page.Keys[0].Id;Refresh();
        await Task.Delay(700);
        void Snap(string file){
            UpdateLayout();
            var target=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
            target.Render((Visual)Content);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(target));
            using var stream=File.Create(System.IO.Path.Combine(path,file));png.Save(stream);
        }
        Snap("preview.png");
        if(args.Contains("--qr-test"))Pair(true);
        var test=programs.First(a=>a.Name.Equals("notepad",StringComparison.OrdinalIgnoreCase));
        page=new Page{Name="검증"};data.Pages.Add(page);
        Register(test.Path,false);var app=Current!;
        if(args.Contains("--editor-test")){
            for(section=0;section<4;section++){
                Inspector();Snap($"inspector-{section}.png");
                if(props.ActualHeight>inspectorHost.RowDefinitions[1].ActualHeight+1)throw new Exception("inspector overflow "+section);
            }
            section=0;Inspector();
            qaTheme?.Invoke();await Task.Delay(180);Snap("dark.png");qaTheme?.Invoke();
            var ow=Width;var oh=Height;Width=980;Height=650;await Task.Delay(350);
            for(section=0;section<4;section++){
                Inspector();Snap($"compact-{section}.png");
                if(props.ActualHeight>inspectorHost.RowDefinitions[1].ActualHeight+1)throw new Exception("compact overflow "+section);
            }
            Width=ow;Height=oh;section=0;Inspector();await Task.Delay(350);
        }
        var gif=System.IO.Path.Combine(path,"test.gif");
        var encoder=new GifBitmapEncoder();
        foreach(var color in new[]{System.Windows.Media.Colors.Blue,System.Windows.Media.Colors.Gold,System.Windows.Media.Colors.Teal}){
            var pic=new WriteableBitmap(32,32,96,96,PixelFormats.Bgra32,null);
            var bytes=Enumerable.Repeat(new[]{color.B,color.G,color.R,(byte)255},1024).SelectMany(a=>a).ToArray();
            pic.WritePixels(new Int32Rect(0,0,32,32),bytes,128,0);
            var meta=new BitmapMetadata("gif");
            meta.SetQuery("/grctlext/Delay",(ushort)35);
            encoder.Frames.Add(BitmapFrame.Create(pic,null,meta,null));
        }
        using(var fs=File.Create(gif))encoder.Save(fs);
        if(File.Exists(gif)&&FlowDeckIconImage.TryFromFile(gif,out var image,out _))
            Add(new Pad("GIF","key","Ctrl+C","star",Image:image));
        Add(new Pad("상태","stats","","code",W:2,H:2));Add(new Pad("믹서","mixer","","volume",W:2,H:2));
        Add(new Pad("매크로 검사","macro","wait 80\nprofile 시스템","key"));
        var macro=Current!;
        var second=page.Add(new Pad("교대","macro","wait 40","star"))!;
        page.Add(new Pad("스마트","macro","wait 40","code",DoubleTap:macro.Id,Alternate:second.Id));
        page.Keys[0]=app with{Hold="@projects",Projects=[Studio.Root]};
        Refresh();
        if(args.Contains("--editor-test")){
            var trial=PageSizes.Clone(page);
            if(PageSizes.Resize(trial,4,3)||trial.Columns!=6)throw new Exception("overflow");
            trial.Keys.RemoveAt(trial.Keys.Count-1);
            foreach(var size in PageSizes.All.Reverse()){
                if(!PageSizes.Resize(trial,size.x,size.y)||!trial.Keys.All(trial.Fits))throw new Exception("grid failure");
            }
            Commit();var before=page.Keys.Count;
            chosen=page.Keys[0].Id;CopyButtons();PasteButtons();History(false);
            if(page.Keys.Count!=before)throw new Exception("undo failure");
            History(true);if(page.Keys.Count!=before+1)throw new Exception("redo failure");
            History(false);

            ToolPage();if(page.Keys.Count!=18||page.Keys.Sum(k=>k.W*k.H)!=28)throw new Exception("template failure "+page.Keys.Count);
            page.Keys[0]=page.Keys[0] with{Image=MotionIcon("code"),Glow=true,Gradient=true};
            DeckBackup.Parse(DeckBackup.Export(data));
            Refresh();await Task.Delay(400);Snap("tools.png");
            History(false);
            var dash=new Dashboard(data);
            var gitPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Git","cmd","git.exe");
            if(File.Exists(gitPath)){
                var build=new Pad("검사","build",gitPath,Args:"--version").Fresh();
                await dash.Start(build,CancellationToken.None);
                for(int j=0;j<30&&dash.Messages.IsEmpty;j++)await Task.Delay(100);
                if(!dash.Log(build.Id).Contains("git version"))throw new Exception("no build output");
                    if(!dash.Messages.TryDequeue(out var msg)||!msg.Contains("완료"))throw new Exception("build failed");
            }
            if(Directory.Exists(Path.Combine(Environment.CurrentDirectory,".git"))){
                using var c=new CancellationTokenSource(5000);
                var repo=new Pad("repo","repo",Environment.CurrentDirectory).Fresh();
                var job=Task.Run(()=>dash.Monitor(()=>[repo],c.Token));
                await Task.Delay(800);
                using var doc=JsonDocument.Parse(JsonSerializer.Serialize(dash.States([repo])));
                if(!doc.RootElement[0].GetProperty("text").GetString()!.Contains("변경"))throw new Exception("git failure");
                c.Cancel();try{await job;}catch(OperationCanceledException){}
            }
            AddTemplate(false);
            if(page.Keys.Count!=7||page.Keys.Sum(k=>k.W*k.H)!=18)throw new Exception("studio template");
            page.Style=page.Style with{Free=true};
            if(!page.Place(page.Keys[0].Id,.25,.65)||page.Keys[0].Fx!=.25||page.Place(page.Keys[0].Id,double.NaN,2))throw new Exception("placement");
            if(LogBuffer.Progress("10%\n[89.25%]")!=89)throw new Exception("percentage");
            DeckBackup.Parse(DeckBackup.Export(data));
            DynamicPage();if(page.Keys.Count!=8||page.Keys[^1].Cycle?.Length!=2)throw new Exception("dynamic deck");DeckBackup.Parse(DeckBackup.Export(data));History(false);
            await Bridge.VerifyStudio();
            var agents=await Task.Run(AgentStatus.Read);
            if(agents.Split('\n').Length!=3)throw new Exception("agents");
            History(false);AddTemplate(true);DeckBackup.Parse(DeckBackup.Export(data));History(false);
            File.WriteAllText(Path.Combine(path,"qa20.txt"),"automation triggers plugins loopback204 reports replay adaptive37 dark theme timeline backup compact layout cycle guard adaptive video templates canvas build progress mobile creation swipe timer condition link cancel revoke ok\n"+agents);
            File.WriteAllText(Path.Combine(path,"qa17.txt"),"grids history motions templates git build ok; windows="+DesktopWindows.List().Length);
        }
        var saved=DeckBackup.Export(data);
        var restored=DeckBackup.Parse(saved);
        if(restored.Pages.Count!=data.Pages.Count||saved.Contains("goSecret")||saved.Contains("serial"))throw new InvalidDataException();
        try{DeckBackup.Parse(saved.Replace("\"x\": 0","\"x\": 99"));throw new Exception("invalid backup accepted");}catch(InvalidDataException){}
        var testStudio=new Studio{Address="127.0.0.1",GoSecret="test-secret",ObsSecret="obs-test"};
        var savedConfig=File.ReadAllText(Studio.DataFile);
        try{
            restored.Apply(testStudio);
            var loaded=Studio.Load();
            if(DeckBackup.Export(loaded)!=saved||loaded.GoSecret!="test-secret"||loaded.ObsSecret!="obs-test")throw new InvalidDataException();
        }finally{FlowDeckStore.WriteAtomic(Studio.DataFile,savedConfig);}
        if(args.Contains("--preview-test"))Preview();
        await Task.Delay(350);Snap("apps.png");await Task.Delay(240);Snap("apps2.png");await Task.Delay(200);Snap("apps3.png");
        var count=page.Keys.Count;
        data.Active=page.Id;server.Apply(page.Id);
        if(args.Contains("--test-pair"))await PairDevice("emulator-5570");
        File.WriteAllText(System.IO.Path.Combine(path,"verify.txt"),$"restore=ok hidden={!IsVisible} apps={programs.Count} icon={app.Image.Length} count={count} status={server.Status}");
    }
}
