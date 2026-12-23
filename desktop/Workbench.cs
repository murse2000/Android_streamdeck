using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
namespace FlowDeck;

internal sealed partial class Shell {
    void ApplyPalette(string xaml,Grid root,Border glass){
        bool dark=data.Dark;
        void Paint(Brush b,string light,string night)=>((SolidColorBrush)b).Color=(Color)ColorConverter.ConvertFromString(dark?night:light);
        Paint(Ink,"#16203A","#F2F6FF");Paint(White,"#FFFFFF","#1B2639");Paint(Line,"#DFE5F2","#394962");
        Paint(Sub,"#66728B","#B7C6E2");Paint(Blue,"#176AEE","#458DFF");
        root.Background=new LinearGradientBrush(dark?Color.FromRgb(15,22,37):Color.FromRgb(248,250,255),
            dark?Color.FromRgb(18,27,47):Color.FromRgb(235,238,252),65);
        glass.Background=new LinearGradientBrush(dark?Color.FromRgb(25,48,79):Color.FromRgb(219,231,255),
            dark?Color.FromRgb(43,38,80):Color.FromRgb(228,221,255),42);
        if(dark)xaml=xaml.Replace("#F3F6FC","#26354D").Replace("#FAFBFF","#223049").Replace("#DFE6F5","#40526D")
            .Replace("#172845","#EAF1FF").Replace("#263755","#EDF3FF").Replace("#EAF0FF","#324769")
            .Replace("Background=\"White\"","Background=\"#182338\"")
            .Replace("#145CEA","#143471").Replace("Value=\"#DDE8FF\"","Value=\"#384D68\"");
        Resources=(ResourceDictionary)XamlReader.Parse(xaml);
    }
    Window? runningWindow;
    void RunningApps(){
        if(runningWindow!=null){runningWindow.Activate();return;}
        var w=Popup("실행 중인 프로그램",355,525);runningWindow=w;
        w.WindowStartupLocation=WindowStartupLocation.Manual;
        w.Left=Left+12;w.Top=Top+80;
        var g=GridOf("*","48,*");g.Margin=new Thickness(12);w.Content=g;
        var list=new StackPanel();Put(g,Scroll(list),0,1);
        void Load(){
            list.Children.Clear();
            foreach(var app in DesktopWindows.List().DistinctBy(x=>x.Slot.File,StringComparer.OrdinalIgnoreCase)){
                var path=app.Slot.File;if(!Apps.Valid(path))continue;
                var b=Btn("",()=>Register(path,false));b.ToolTip=app.Title;b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                var row=GridOf("34,*");Put(row,new Image{Width=23,Height=23,Source=Apps.Image(Apps.Icon(path))});Put(row,Txt(Path.GetFileNameWithoutExtension(path)),1);b.Content=row;
                Point start=default;
                b.PreviewMouseLeftButtonDown+=(_,e)=>start=e.GetPosition(w);
                b.PreviewMouseMove+=(_,e)=>{
                    if(b.IsMouseCaptured&&e.LeftButton==MouseButtonState.Pressed&&(e.GetPosition(w)-start).Length>6){
                        b.ReleaseMouseCapture();DragDrop.DoDragDrop(b,new DataObject("FlowDeckApp",path),DragDropEffects.Copy);
                    }
                };
                list.Children.Add(b);
            }
        }
        Put(g,Row(Txt("빈칸으로 드래그 또는 클릭",13,Sub),Btn("새로 고침",Load)));Load();
        w.Closed+=(_,_)=>runningWindow=null;w.Show();
    }
    void BatchPanel(){
        var selected=Selected().Select(k=>k.Id).ToHashSet();
        if(selected.Count==0){Note("Ctrl을 누른 채 여러 버튼을 선택하세요.");return;}
        var w=Popup($"버튼 {selected.Count}개 편집",380,450);var panel=new StackPanel{Margin=new Thickness(22)};w.Content=Scroll(panel);
        Label(panel,"포인트 색상");
        var tones=ColorsByName.Keys.ToArray();var color=Pick(tones.Prepend("기존 색상 유지"),0);panel.Children.Add(color);
        ComboBox Option(string label){Label(panel,label);var c=Pick(["변경 안 함","켜기","끄기"],0);panel.Children.Add(c);return c;}
        var glow=Option("발광");var gradient=Option("그라데이션");var guard=Option("실행 잠금");
        bool Flag(ComboBox c,bool old)=>c.SelectedIndex==0?old:c.SelectedIndex==1;
        panel.Children.Add(Btn("선택한 버튼에 적용",()=>{
            for(int i=0;i<page.Keys.Count;i++){
                var t=page.Keys[i];if(!selected.Contains(t.Id))continue;
                page.Keys[i]=t with{Tone=color.SelectedIndex==0?t.Tone:tones[color.SelectedIndex-1],Glow=Flag(glow,t.Glow),Gradient=Flag(gradient,t.Gradient),Guard=Flag(guard,t.Guard)};
            }
            Commit();Refresh();w.Close();
        },true));w.ShowDialog();
    }
    void HistoryDialog(Window owner){
        var w=Popup("자동 백업 기록",510,490);w.Owner=owner;
        var panel=new StackPanel{Margin=new Thickness(18)};w.Content=Scroll(panel);
        Label(panel,"복원할 시점을 선택하세요. 현재 배치도 먼저 백업합니다.");
        foreach(var f in new DirectoryInfo(Studio.BackupRoot).GetFiles("*.json").OrderByDescending(f=>f.LastWriteTime)){
            panel.Children.Add(Btn(f.Name,()=>{
                try{
                    var b=DeckBackup.Parse(File.ReadAllText(f.FullName));
                    if(MessageBox.Show(w,$"프로필 {b.Pages.Count}개와 버튼 {b.Pages.Sum(p=>p.Keys.Count)}개로 복원할까요?","배치 복원",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                    data.Checkpoint(true);b.Apply(data);
                    page=data.Pages.First(p=>p.Id==data.Active);chosen="";multi.Clear();server.ResetLayout();RememberEdit();Refresh();w.Close();owner.Close();
                }catch{MessageBox.Show(w,"백업 파일을 확인하세요.");}
            }));
        }
        w.ShowDialog();
    }
}

public partial class Studio {
    public static string BackupRoot=>Directory.CreateDirectory(Path.Combine(Root,"Backups")).FullName;
    DateTime lastSnapshot;
    public void Checkpoint(bool force=false){
        if(!File.Exists(DataFile)||!force&&DateTime.UtcNow-lastSnapshot<TimeSpan.FromMinutes(15))return;
        try{
            var previous=Load();
            var name=$"auto-v3.0.0-{DateTime.Now:yyyyMMdd-HHmmss-fff}.json";
            FlowDeckStore.WriteAtomic(Path.Combine(BackupRoot,name),DeckBackup.Export(previous));
            lastSnapshot=DateTime.UtcNow;
            foreach(var f in new DirectoryInfo(BackupRoot).GetFiles("auto-v3.0.0-*.json").OrderByDescending(f=>f.LastWriteTimeUtc).Skip(30))f.Delete();
        }catch when(!force){lastSnapshot=DateTime.UtcNow.AddMinutes(-14);}
    }
}
