using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls.Primitives;
namespace FlowDeck;
internal static class PageSizes{
    internal static readonly (int x,int y)[] All=[(4,3),(5,3),(6,3),(7,4),(8,4)];
    internal static bool Valid(int x,int y)=>All.Contains((x,y));
    internal static Page Clone(Page p)=>new(){Id=p.Id,Name=p.Name,App=p.App,Folder=p.Folder,Columns=p.Columns,Rows=p.Rows,Background=p.Background,Style=p.Style,Keys=[..p.Keys]};
    internal static bool Resize(Page page,int cols,int rows){
        if(!Valid(cols,rows))return false;
        var q=Clone(page);q.Columns=cols;q.Rows=rows;q.Keys=[];
        foreach(var k in page.Keys.OrderByDescending(k=>k.W*k.H)){
            if(q.Fits(k))q.Keys.Add(k);
            else if(q.Add(k)==null){
                q.Keys.Clear();
                foreach(var t in page.Keys.OrderByDescending(t=>t.W*t.H)){
                    if(q.Add(t)==null)return false;
                    q.Keys[^1]=q.Keys[^1] with{Id=t.Id};
                }
                break;
            }
            else q.Keys[^1]=q.Keys[^1] with{Id=k.Id};
        }
        page.Columns=cols;page.Rows=rows;page.Keys=page.Keys.Select(k=>q.Keys.First(t=>t.Id==k.Id)).ToList();return true;
    }
}
internal sealed partial class Shell{
    sealed record Snapshot(List<Page> Pages,string Active,bool Auto);
    Snapshot SnapshotNow()=>new(data.Pages.Select(PageSizes.Clone).ToList(),page.Id,data.Auto);
    Snapshot? lastEdit;
    readonly List<Snapshot> undo=[],redo=[];
    readonly HashSet<string> multi=[];
    Pad[] copied=[];
    void RememberEdit(){
        var next=SnapshotNow();
        if(lastEdit!=null){
            var a=lastEdit.Pages;
            var b=next.Pages;
            bool same=a.Count==b.Count&&next.Auto==lastEdit.Auto&&a.Zip(b).All(pair=>{
                var (x,y)=pair;return x.Id==y.Id&&x.Name==y.Name&&x.Columns==y.Columns&&x.Rows==y.Rows&&x.Style==y.Style&&x.Background==y.Background&&x.App==y.App&&x.Keys.SequenceEqual(y.Keys);
            });
            if(!same){undo.Add(lastEdit);if(undo.Count>40)undo.RemoveAt(0);redo.Clear();}
        }
        lastEdit=next;
    }
    void History(bool forward){
        var from=forward?redo:undo;
        if(from.Count==0){Note("이전 편집 기록이 없습니다.");return;}
        (forward?undo:redo).Add(SnapshotNow());
        var s=from[^1];from.RemoveAt(from.Count-1);
        data.Pages=s.Pages.Select(PageSizes.Clone).ToList();data.Auto=s.Auto;
        page=data.Pages.FirstOrDefault(p=>p.Id==s.Active)??data.Pages[0];data.Active=page.Id;
        lastEdit=s;multi.Clear();chosen=page.Keys.FirstOrDefault()?.Id??"";
        data.Save();server.ResetLayout();Refresh();Note(forward?"다시 실행":"실행 취소");
    }
    void InitEditing(){
        lastEdit=SnapshotNow();
        PreviewKeyDown+=(_,e)=>{
            if(Keyboard.FocusedElement is TextBoxBase or PasswordBox || Keyboard.Modifiers!=ModifierKeys.Control)return;
            e.Handled=true;
            switch(e.Key){
                case Key.Z:History(false);break;
                case Key.Y:History(true);break;
                case Key.C:CopyButtons();break;
                case Key.V:PasteButtons();break;
                default:e.Handled=false;break;
            }
        };
    }
    Pad[] Selected()=>page.Keys.Where(k=>k.Id==chosen||multi.Contains(k.Id)).ToArray();
    void CopyButtons(){copied=Selected();Note(copied.Length+"개 복사");}
    void PasteButtons(){
        if(copied.Length==0)return;
        var next=PageSizes.Clone(page);
        var map=new Dictionary<string,string>();
        foreach(var k in copied){
            if(next.Add(k) is not {} added){Note("붙여넣을 공간이 부족합니다.");return;}
            map[k.Id]=added.Id;
        }
        foreach(var k in next.Keys.Skip(page.Keys.Count))
            page.Keys.Add(k with{Cycle=k.Cycle?.Select(id=>map.GetValueOrDefault(id,id)).ToArray(),Extra=k.Extra?.Map(id=>map.GetValueOrDefault(id,id)),DoubleTap=map.GetValueOrDefault(k.DoubleTap,k.DoubleTap),Hold=map.GetValueOrDefault(k.Hold,k.Hold),Alternate=map.GetValueOrDefault(k.Alternate,k.Alternate)});
        chosen=page.Keys[^1].Id;multi.Clear();Commit();Refresh();
    }
    void Choose(Pad k){
        if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control)){
            if(chosen!="")multi.Add(chosen);
            if(!multi.Add(k.Id))multi.Remove(k.Id);
            chosen=multi.Contains(k.Id)?k.Id:multi.FirstOrDefault()??"";
        }else{multi.Clear();chosen=k.Id;}
        RenderGrid();Inspector();
    }
    void BoardSize(){
        multi.RemoveWhere(id=>!page.Keys.Any(k=>k.Id==id));
        board.ColumnDefinitions.Clear();board.RowDefinitions.Clear();
        for(int i=0;i<page.Columns;i++)board.ColumnDefinitions.Add(new());
        for(int i=0;i<page.Rows;i++)board.RowDefinitions.Add(new());
        board.Background=page.Background==""?(page.Style.Theme switch{1=>B("#DDE4FF"),2=>B("#D8F5EF"),3=>B("#FFE6D9"),_=>null}):new ImageBrush(Apps.Image(page.Background)){Stretch=Stretch.UniformToFill};
    }
    void EnableTransfer(Button b,Page dest){
        b.AllowDrop=true;
        b.Drop+=(_,e)=>{
            if(page==dest||e.Data.GetData("FlowDeck") is not string id)return;
            var source=page.Keys.FirstOrDefault(k=>k.Id==id);if(source==null)return;
            if(dest.Add(source) is not {} added){Note("대상 프로필에 공간이 부족합니다.");return;}
            dest.Keys[^1]=added with{Id=id};page.Keys.Remove(source);chosen="";multi.Clear();Commit();Refresh();Note(dest.Name+" 이동 완료");
        };
    }
    void Decorate(Border tile,Pad k,string color){
        if(k.Gradient)tile.Background=new LinearGradientBrush(data.Dark?Color.FromRgb(33,47,68):Colors.White,(Color)ColorConverter.ConvertFromString("#55"+color[1..]),55);
        if(k.Glow)tile.Effect=new System.Windows.Media.Effects.DropShadowEffect{Color=(Color)ColorConverter.ConvertFromString(color),ShadowDepth=0,Opacity=.8,BlurRadius=16};
        var menu=new ContextMenu();
        void Item(string name,Action fn){
            var item=new MenuItem{Header=name};item.Click+=(_,_)=>fn();menu.Items.Add(item);
        }
        menu.Opened+=(_,_)=>{if(!multi.Contains(k.Id)&&chosen!=k.Id){multi.Clear();chosen=k.Id;Inspector();}};
        Item("복사    Ctrl+C",CopyButtons);Item("붙여넣기    Ctrl+V",PasteButtons);
        Item("복제",()=>{CopyButtons();PasteButtons();});
        Item("선택 버튼 색상 맞추기",()=>Batch(t=>t with{Tone=k.Tone}));
        Item("삭제",Delete);Item("실행 취소    Ctrl+Z",()=>History(false));Item("다시 실행    Ctrl+Y",()=>History(true));
        tile.ContextMenu=menu;
        var grip=new Border{Width=18,Height=18,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,Background=Brushes.Transparent,Cursor=Cursors.SizeNWSE,Child=Txt("◢",12,Sub)};
        var grid=new Grid();var child=tile.Child;tile.Child=null;grid.Children.Add(child);grid.Children.Add(grip);tile.Child=grid;
        grip.MouseLeftButtonDown+=(_,e)=>{e.Handled=true;grip.CaptureMouse();};
        grip.MouseMove+=(_,e)=>{if(grip.IsMouseCaptured){var size=Dimensions(e.GetPosition(board));Note($"크기 {size.W} × {size.H}");}};
        Pad Dimensions(Point pt)=>k with{W=Math.Clamp((int)Math.Ceiling(pt.X*page.Columns/board.ActualWidth)-k.X,1,page.Columns-k.X),H=Math.Clamp((int)Math.Ceiling(pt.Y*page.Rows/board.ActualHeight)-k.Y,1,page.Rows-k.Y)};
        grip.MouseLeftButtonUp+=(_,e)=>{if(!grip.IsMouseCaptured)return;e.Handled=true;grip.ReleaseMouseCapture();multi.Clear();chosen=k.Id;Replace(Dimensions(e.GetPosition(board)));};
    }
    void Batch(Func<Pad,Pad> change){
        for(int i=0;i<page.Keys.Count;i++)if(page.Keys[i].Id==chosen||multi.Contains(page.Keys[i].Id))page.Keys[i]=change(page.Keys[i]);
        Commit();Refresh();
    }
    void Effects(Pad k){
        DesignOptions(k);
        var glow=new CheckBox{Content="발광",IsChecked=k.Glow,Margin=new Thickness(4)};
        var gradient=new CheckBox{Content="그라데이션",IsChecked=k.Gradient,Margin=new Thickness(4)};
        glow.Click+=(_,_)=>Batch(t=>t with{Glow=glow.IsChecked==true});
        gradient.Click+=(_,_)=>Batch(t=>t with{Gradient=gradient.IsChecked==true});
        props.Children.Add(Row(glow,gradient));
    }
    void IconChooser(Pad k){
        var search=Field();search.ToolTip="아이콘 이름 검색";
        var names=new Dictionary<string,string>{
            ["code"]="개발 코드",["chrome"]="인터넷 브라우저 크롬",["term"]="터미널 콘솔 로그",["key"]="키보드 단축키",["folder"]="폴더 탐색기",
            ["note"]="메모",["search"]="검색",["play"]="재생",["volume"]="볼륨 소리",["mute"]="음소거",["mic"]="마이크",["music"]="음악",
            ["find"]="검색 찾기",["copy"]="복사",["paste"]="붙여넣기",["save"]="저장",["timer"]="타이머",["macro"]="매크로",["cancel"]="중지",
            ["shot"]="화면 캡처",["star"]="즐겨찾기",["back"]="이전",["media"]="미디어 다음"};
        var list=new WrapPanel();
        var category=Pick(["전체","프로그램","미디어","편집","제어"],0);
        int Group(string key)=>key switch{
            "folder" or "code" or "chrome" or "term" or "note"=>1,
            "mic" or "music" or "volume" or "mute" or "play" or "media"=>2,
            "copy" or "paste" or "save" or "find" or "key"=>3,_=>4};
        void Icons(){
            list.Children.Clear();
            foreach(var pair in Symbols.Where(x=>(x.Key+" "+names.GetValueOrDefault(x.Key)).Contains(search.Text.Trim(),StringComparison.OrdinalIgnoreCase))){
                if(category.SelectedIndex>0&&category.SelectedIndex!=Group(pair.Key))continue;
                var button=Btn("",()=>Batch(t=>t with{Icon=pair.Key,Image=""}));
                if(k.Icon==pair.Key)button.Background=B("#DDE6FF");
                button.ToolTip=pair.Key;button.Content=Symbol(pair.Key,18);button.Padding=new Thickness(6);list.Children.Add(button);
            }
        }
        category.SelectionChanged+=(_,_)=>Icons();search.TextChanged+=(_,_)=>Icons();Icons();
        props.Children.Add(Btn("아이콘 선택 · 검색",()=>{
            var w=Popup("아이콘 선택",390,425);
            var panel=new StackPanel{Margin=new Thickness(20)};
            panel.Children.Add(category);panel.Children.Add(search);panel.Children.Add(list);w.Content=Scroll(panel);
            RoutedEventHandler close=(_,_)=>w.Close();list.AddHandler(Button.ClickEvent,close);
            w.Loaded+=(_,_)=>search.Focus();w.ShowDialog();list.RemoveHandler(Button.ClickEvent,close);panel.Children.Clear();
        }));
        props.Children.Add(Btn("움직이는 아이콘",()=>{
            var w=Popup("모션 아이콘",430,290);var icons=new WrapPanel{Margin=new Thickness(22)};w.Content=icons;
            foreach(var key in new[]{"music","play","volume","star","mic","code","folder","term","key","save","shot","find"}){
                var image=MotionIcon(key);
                var b=Btn("",()=>{Batch(t=>t with{Image=image});w.Close();});b.Content=Animation.View(image,45);icons.Children.Add(b);
            }
            w.ShowDialog();
        }));
    }
    static string MotionIcon(string key){
        var v=new DrawingVisual();
        using(var dc=v.RenderOpen()){
            for(int i=0;i<12;i++){
                double t=i*Math.PI/6;
                var glyph=new FormattedText(Symbols[key],System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),FontStyles.Normal,FontWeights.Normal,FontStretches.Normal),35+4*Math.Sin(t),Blue,1);
                dc.DrawText(glyph,new Point(56*i+(56-glyph.Width)/2,(56-glyph.Height)/2-4*Math.Cos(t)));
            }
        }
        var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap(672,56,96,96,PixelFormats.Pbgra32);
        bmp.Render(v);var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        using var stream=new MemoryStream();encoder.Save(stream);
        return "anim:"+string.Join(",",Enumerable.Repeat("85",12))+":"+Convert.ToBase64String(stream.ToArray());
    }
    Func<bool> PageOptions(Page p,StackPanel panel){
        Label(panel,"격자 크기");
        var pick=Pick(PageSizes.All.Select(a=>$"{a.x} × {a.y}"),Array.IndexOf(PageSizes.All,(p.Columns,p.Rows)));
        panel.Children.Add(pick);
        var canvas=CanvasOptions(p,panel);var picture=p.Background;
        var status=Txt(picture==""?"기본 배경":"사진 사용",12,Sub);
        panel.Children.Add(Row(Btn("배경 사진",()=>{
            var dlg=new Microsoft.Win32.OpenFileDialog{Filter="사진|*.jpg;*.jpeg;*.png"};
            if(dlg.ShowDialog()!=true)return;
            using var source=System.Drawing.Image.FromFile(dlg.FileName);
            var scale=Math.Min(1,1200d/Math.Max(source.Width,source.Height));
            using var bmp=new System.Drawing.Bitmap(source,Math.Max(1,(int)(source.Width*scale)),Math.Max(1,(int)(source.Height*scale)));
            using var stream=new MemoryStream();bmp.Save(stream,System.Drawing.Imaging.ImageFormat.Jpeg);
            if(stream.Length>890000){MessageBox.Show("더 작은 사진을 선택하세요.");return;}
            picture=Convert.ToBase64String(stream.ToArray());status.Text="사진 사용";
        }),Btn("초기화",()=>{picture="";status.Text="기본 배경";}),status));
        return ()=>{
            var size=PageSizes.All[pick.SelectedIndex];
            if(!PageSizes.Resize(p,size.x,size.y)){MessageBox.Show("버튼이 들어가지 않습니다. 버튼 크기나 개수를 줄여 주세요.");return false;}
            p.Background=picture;p.Style=canvas();return true;
        };
    }
}
