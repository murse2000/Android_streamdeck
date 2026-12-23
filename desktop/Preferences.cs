using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace FlowDeck;

internal sealed record DeckBackup(int Format,List<Page> Pages,string Active,bool Auto,bool Pinned,Dictionary<string,AudioPreset>? AudioPresets=null){
    public static string Export(Studio studio)=>JsonSerializer.Serialize(new DeckBackup(1,studio.Pages,studio.Active,studio.Auto,studio.Pinned,studio.AudioPresets),Studio.Json);
    public static DeckBackup Parse(string json){
        var b=JsonSerializer.Deserialize<DeckBackup>(json,Studio.Json);
        if(b==null||b.Format!=1||b.Pages==null||b.Pages.Count is 0 or >512||!b.Pages.Any(p=>!p.Folder))throw new InvalidDataException();
        if(b.AudioPresets?.Any(x=>!AudioCenter.Slots.Contains(x.Key)||x.Value.output==null||x.Value.apps==null||x.Value.volume is <0 or >100||x.Value.apps.Any(a=>a.name==null||a.volume is <0 or >100))==true)throw new InvalidDataException();
        var ids=new HashSet<string>();
        foreach(var p in b.Pages){
            if(!Guid.TryParseExact(p.Id,"N",out _)||!ids.Add(p.Id)||string.IsNullOrWhiteSpace(p.Name)||p.App==null||!PageSizes.Valid(p.Columns,p.Rows)||p.Keys.Count>p.Columns*p.Rows||p.Background==null||p.Background.Length>1200000)throw new InvalidDataException();
            if(p.Style is not {Gap:>=0 and <=24,Blur:>=0 and <=30,Glass:>=-1 and <=65,Theme:>=0 and <=3})throw new InvalidDataException();
            if(p.Background!=""){
                var img=Apps.Image(p.Background);
                if(img==null||img.PixelWidth>1200||img.PixelHeight>1200)throw new InvalidDataException();
            }
            foreach(var k in p.Keys){
                if(!Guid.TryParseExact(k.Id,"N",out _)||!ids.Add(k.Id)||k.W is <1 or >8||k.H is <1 or >4||k.X>7||k.Y>3||!p.Fits(k)
                    ||k.Name==null||k.Kind==null||k.Value==null||k.Icon==null||k.Tone==null||k.DoubleTap==null||k.Hold==null||k.Alternate==null||
                    k.Projects?.Any(s=>string.IsNullOrWhiteSpace(s)||!Path.IsPathFullyQualified(s))==true)throw new InvalidDataException();
                if(k.Radius is <0 or >38||k.Shade is <0 or >200||k.Speed is <50 or >200||k.Cycle?.Length>8||k.Fps is not (0 or 5 or 10 or 15 or 30 or 60))throw new InvalidDataException();
                if(k.Side is <0 or >2||k.Align is <0 or >2||k.Fx is <0 or >8||k.Fy is <0 or >4)throw new InvalidDataException();
                if(k.Image.Length==0)continue;
                if(k.Image.Length>450000)throw new InvalidDataException();
                var split=k.Image.Split(':');
                bool animated=split.Length==3&&split[0]=="anim";
                if(!animated&&split.Length!=1)throw new InvalidDataException();
                var bytes=Convert.FromBase64String(split[^1]);
                if(bytes.Length<24||!bytes.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}))throw new InvalidDataException();
                int width=System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16,4));
                int height=System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20,4));
                if(animated){
                    var times=split[1].Split(',');
                    if(times.Length is <1 or >24||times.Any(t=>int.Parse(t) is <50 or >3000)||width!=56*times.Length||height!=56)throw new InvalidDataException();
                }else if(width is <1 or >256||height is <1 or >256)throw new InvalidDataException();
                var img=Apps.Image(split[^1]);
                if(img?.PixelWidth!=width||img.PixelHeight!=height)throw new InvalidDataException();
            }
        }
        if(!b.Pages.Any(p=>p.Id==b.Active))throw new InvalidDataException();
        return b;
    }
    public void Apply(Studio studio){
        var previous=new DeckBackup(1,studio.Pages,studio.Active,studio.Auto,studio.Pinned,studio.AudioPresets);
        void Set(DeckBackup b){studio.Pages=b.Pages;studio.Active=b.Active;studio.Auto=b.Auto;studio.Pinned=b.Pinned;studio.AudioPresets=b.AudioPresets??studio.AudioPresets;}
        Set(this);
        try{studio.Save();}catch{Set(previous);throw;}
    }
}
internal sealed partial class Shell {
    Window? previewWindow;
    void Preview(){
        if(previewWindow!=null){previewWindow.Activate();return;}
        var w=Popup("Flow Deck  ·  실시간 미리보기",930,640);previewWindow=w;
        var g=GridOf("*","50,*,38");g.Margin=new Thickness(14,0,14,0);w.Content=g;
        var header=GridOf("*,a");Put(g,header);
        Put(header,Txt("태블릿 미리보기",20,Ink,true));
        var state=Put(header,Txt("연결 대기",13,Blue,true),1);
        var image=new Image{Stretch=System.Windows.Media.Stretch.Uniform};
        Put(g,Card(image,6),0,1);
        Put(g,Txt("덱 화면만 표시합니다. 창을 닫으면 전송이 중지됩니다.",13,Sub),0,2);
        server.Frame=null;server.Preview=true;
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(250)};
        var last=DateTime.MinValue;
        timer.Tick+=(_,_)=>{
            var frame=Interlocked.Exchange(ref server.Frame,null);
            if(frame!=null)try{
                var bytes=Convert.FromBase64String(frame);
                using var stream=new MemoryStream(bytes);
                var decoder=new System.Windows.Media.Imaging.JpegBitmapDecoder(stream,System.Windows.Media.Imaging.BitmapCreateOptions.DelayCreation,System.Windows.Media.Imaging.BitmapCacheOption.None);
                var bitmap=decoder.Frames[0];
                if(bitmap.PixelWidth==900&&bitmap.PixelHeight<=900){
                    image.Source=Apps.Image(frame);last=DateTime.UtcNow;
#if DEBUG
                    if(args.Contains("--qa")&&args.Contains("--preview-test"))File.WriteAllBytes(Path.Combine(Studio.Root,"tablet.jpg"),bytes);
#endif
                }
            }catch{image.Source=null;}
            var live=server.Status=="연결됨"&&(DateTime.UtcNow-last).TotalSeconds<3;
            state.Text=live?"●  실시간":server.Status=="연결됨"?"덱 화면 대기 · Android 1.1 이상":"태블릿 연결 대기";
            if(!live)image.Source=null;
        };
        w.Closed+=(_,_)=>{timer.Stop();server.Preview=false;server.Frame=null;previewWindow=null;};
        timer.Start();w.Show();
    }
    void Preferences(){
        var w=Popup("Flow Deck 설정",540,450);
        var panel=new StackPanel{Margin=new Thickness(24)};w.Content=Scroll(panel);
        panel.Children.Add(Txt("일반 설정",21,Ink,true));
        const string startup=@"Software\Microsoft\Windows\CurrentVersion\Run";
        const string entry="FlowDeck.Desktop";
        using var run=Registry.CurrentUser.OpenSubKey(startup);
        var auto=new CheckBox{Content="Windows 로그인 시 트레이에서 자동 시작",IsChecked=run?.GetValue(entry)!=null,Margin=new Thickness(0,20,0,20)};
        auto.Click+=(_,_)=>{
            try{
                using var key=Registry.CurrentUser.CreateSubKey(startup);
                if(auto.IsChecked==true)key.SetValue(entry,"\""+Environment.ProcessPath+"\" --tray");
                else key.DeleteValue(entry,false);
            }catch{auto.IsChecked=auto.IsChecked!=true;MessageBox.Show(w,"자동 시작 설정을 저장하지 못했습니다.");}
        };
        panel.Children.Add(auto);
        var updates=new CheckBox{Content="GitHub 새 버전 자동 확인 · 설치 전 알림",IsChecked=data.CheckUpdates,Margin=new Thickness(0,6,0,6)};
        updates.Click+=(_,_)=>{data.CheckUpdates=updates.IsChecked==true;data.Save();};panel.Children.Add(updates);
        panel.Children.Add(Btn("지금 Windows 업데이트 확인",()=>{_=UpdateDesktop(true);}));
        var restore=new CheckBox{Content="재연결 시 기존 공유 복원 · PC 앱 실행 중에만",IsChecked=data.RestoreStreams,Margin=new Thickness(0,6,0,6)};
        restore.Click+=(_,_)=>{data.RestoreStreams=restore.IsChecked==true;data.Save();};panel.Children.Add(restore);
        var audio=new CheckBox{Content="태블릿에서 PC 전체 출력 소리 재생 허용 · 잠금 시 해제",IsChecked=server.AllowAudio,Margin=new Thickness(0,6,0,12)};
        audio.Click+=(_,_)=>server.AllowAudio=audio.IsChecked==true&&!server.Locked;panel.Children.Add(audio);
        var box=new StackPanel();
        box.Children.Add(Txt("프로필 백업 및 복원",17,Ink,true));
        var help=Txt("아이콘과 매크로, 입력 문구 및 로컬 경로가 포함됩니다. 연결 정보와 AI 인증 키는 제외됩니다. 신뢰하는 백업만 복원하세요.",13,Sub);
        help.TextWrapping=TextWrapping.Wrap;help.Margin=new Thickness(0,10,0,14);box.Children.Add(help);
        box.Children.Add(Row(Btn("백업 저장",()=>{
            var save=new SaveFileDialog{Filter="Flow Deck|*.json",FileName=$"FlowDeck-{DateTime.Now:yyyyMMdd-HHmmss}.json"};
            if(save.ShowDialog(w)!=true)return;
            try{
                if(save.FileName.Equals(Studio.DataFile,StringComparison.OrdinalIgnoreCase)||save.FileName.StartsWith(Path.Combine(Studio.Root,"flowdeck")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException();
                File.WriteAllText(save.FileName,DeckBackup.Export(data));
                MessageBox.Show(w,"백업을 저장했습니다.");
            }catch{MessageBox.Show(w,"백업 파일을 저장할 수 없습니다.");}
        },true),Btn("복원하기",()=>{
            var open=new OpenFileDialog{Filter="Flow Deck|*.json"};
            if(open.ShowDialog(w)!=true)return;
            try{
                if(new FileInfo(open.FileName).Length>128*1024*1024)throw new InvalidDataException();
                var backup=DeckBackup.Parse(File.ReadAllText(open.FileName));
                if(MessageBox.Show(w,$"프로필과 폴더 {backup.Pages.Count}개, 버튼 {backup.Pages.Sum(p=>p.Keys.Count)}개로 교체할까요?\n기존 배치는 자동으로 백업됩니다.","배치 복원",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                FlowDeckStore.WriteAtomic(Path.Combine(Studio.Root,"Backups",$"before-{DateTime.Now:yyyyMMdd-HHmmss-fff}.json"),DeckBackup.Export(data));
                backup.Apply(data);page=data.Pages.First(p=>p.Id==data.Active);chosen=page.Keys.FirstOrDefault()?.Id??"";
                server.ResetLayout();RememberEdit();Refresh();Note("프로필을 복원했습니다.");w.Close();
            }catch{MessageBox.Show(w,"백업 형식이나 파일 접근 권한을 확인하세요.");}
        })));
        box.Children.Add(Btn("버전별 자동 백업 복원",()=>HistoryDialog(w)));
        box.Children.Add(Btn("자동 백업 폴더 열기",()=>{
            var path=Path.Combine(Studio.Root,"Backups");Directory.CreateDirectory(path);Commands.Open(path);
        }));
        panel.Children.Add(Card(box,16));
        panel.Children.Add(Btn("닫기",w.Close));w.ShowDialog();
    }
}
