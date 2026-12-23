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
    void AddAudioPage(){
        var name="오디오";int i=2;
        while(data.Pages.Any(p=>p.Name==name))name="오디오 "+i++;
        var p=new Page{Name=name};
        var outputs=AudioCenter.Outputs().OrderByDescending(d=>d.selected).Take(2).ToArray();
        var sessions=AudioCenter.Sessions().Where(x=>x.id>0).Select(x=>x.name).ToList();
        p.Add(new Pad("볼륨 다이얼","dial","","volume",W:2,H:2));
        p.Add(new Pad("오디오 패널","mixer","","volume",W:2,Tone:"mint"));
        p.Add(new Pad("레벨","meter","","mic",W:2,Tone:"violet"));
        foreach(var device in outputs)p.Add(new Pad(device.name,"output",device.id,"music",W:2));
        for(int j=outputs.Length;j<2;j++)p.Add(new Pad("오디오 패널","mixer","","volume",W:2));
        p.Add(new Pad("앱 볼륨","appVolume",sessions.FirstOrDefault()??"chrome","volume",W:2));
        foreach(var slot in AudioCenter.Slots)p.Add(new Pad(slot,"preset",slot,"star",Tone:"violet"));
        page=p;data.Pages.Add(p);data.Active=p.Id;chosen=p.Keys[0].Id;Commit();Refresh();server.Apply(page.Id);
    }
    void Navigation(){
        nav.Children.Clear();
        foreach(bool folder in new[]{false,true}){
            if(folder)Label(nav,"폴더");
            foreach(var p in data.Pages.Where(p=>p.Folder==folder)){
                var b=Btn("",()=>{page=p;chosen=p.Keys.FirstOrDefault()?.Id??"";data.Active=p.Id;Refresh();Commit();server.Apply(p.Id);});
                b.Content=Row(Symbol(folder?"folder":"code",16,p==page?Blue:Sub),Txt("   "+p.Name,14,p==page?Blue:Ink,true));
                b.HorizontalContentAlignment=HorizontalAlignment.Left;b.Background=p==page?B(data.Dark?"#203F65":"#E8EDFF"):White;b.BorderBrush=b.Background;b.Padding=new Thickness(10,6,6,6);
                EnableTransfer(b,p);nav.Children.Add(b);
            }
        }
    }
    Point grab;
    void RenderGrid(){
        title.Text=page.Name;board.Children.Clear();BoardSize();
        if(page.Style.Free)for(int i=0;i<page.Rows*page.Columns;i++)
            Put(board,new Border{IsHitTestVisible=false,BorderThickness=new Thickness(.6),BorderBrush=B("#5595A5D4")},i%page.Columns,i/page.Columns);
        for(int i=0;i<page.Columns*page.Rows;i++){
            int x=i%page.Columns,y=i/page.Columns;
            if(page.Keys.Any(t=>x>=t.X&&x<t.X+t.W&&y>=t.Y&&y<t.Y+t.H))continue;
            var empty=new Border{Background=B("#35FFFFFF"),CornerRadius=new CornerRadius(14),Margin=new Thickness(5),Child=Txt("＋",22,B("#909ED4"))};
            ((TextBlock)empty.Child).HorizontalAlignment=HorizontalAlignment.Center;
            empty.MouseLeftButtonUp+=(_,_)=>Library(false,x,y);
            Put(board,empty,x,y);
        }
        foreach(var k in page.Keys){
            var selected=k.Id==chosen||multi.Contains(k.Id);
            var c=ColorsByName.GetValueOrDefault(k.Tone,"#3256F5");
            var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            if(k.Image!="")stack.Children.Add(Animation.View(k.Image,39,k.Speed));
            else if(k.Kind=="media")stack.Children.Add(Row(Symbol("back",20),Txt("   "),Symbol("play",29),Txt("   "),Symbol("media",20)));
            else stack.Children.Add(Symbol(k.Icon,34,B(c)));
            if(k.Kind=="media")stack.HorizontalAlignment=HorizontalAlignment.Center;
            var label=Txt(k.Name,14,Ink,true);label.MaxWidth=125*k.W;label.TextAlignment=k.Align==1?TextAlignment.Left:k.Align==2?TextAlignment.Right:TextAlignment.Center;
            label.Margin=new Thickness(5,k.Side==0?9:0,5,0);
            if(k.Side!=0){stack.Orientation=Orientation.Horizontal;stack.HorizontalAlignment=k.Align==1?HorizontalAlignment.Left:k.Align==2?HorizontalAlignment.Right:HorizontalAlignment.Center;}
            stack.Children.Insert(k.Side==2?0:stack.Children.Count,label);
            if(k.Kind=="volume")stack.Children.Add(new ProgressBar{Value=65,Height=6,Foreground=Blue,Margin=new Thickness(12,12,12,0)});
            if(k.Kind=="key"){var hint=Txt(k.Value,11,Sub);hint.TextAlignment=TextAlignment.Center;stack.Children.Add(hint);}
            var tile=new Border{CornerRadius=new CornerRadius(k.Radius>0?k.Radius:16),Margin=new Thickness(5),BorderThickness=new Thickness(selected?2.5:1),BorderBrush=selected?Blue:White,
                Background=new LinearGradientBrush(data.Dark?Color.FromRgb(45,58,83):System.Windows.Media.Colors.White,data.Dark?Color.FromRgb(30,41,65):Color.FromRgb(242,245,255),70),Child=new Viewbox{Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Child=stack,Margin=new Thickness(4)},Cursor=Cursors.Hand,ClipToBounds=true,
                Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=10,ShadowDepth=3,Opacity=.13*Math.Clamp(k.Shade,0,200)/100d,Color=Color.FromRgb(59,73,136)}};
            Point start=new();
            tile.MouseLeftButtonDown+=(_,e)=>{start=e.GetPosition(board);grab=e.GetPosition(tile);tile.CaptureMouse();};
            tile.MouseMove+=(_,e)=>{if(tile.IsMouseCaptured && e.LeftButton==MouseButtonState.Pressed && (e.GetPosition(board)-start).Length>6){
                tile.ReleaseMouseCapture();DragDrop.DoDragDrop(tile,new DataObject("FlowDeck",k.Id),DragDropEffects.Move);
            }};
            tile.MouseLeftButtonUp+=(_,_)=>{if(tile.IsMouseCaptured){tile.ReleaseMouseCapture();Choose(k);}};
            Decorate(tile,k,c);
            if(page.Style.Gap>0)tile.Margin=new Thickness(Math.Clamp(page.Style.Gap,1,24)/2d);
            if(page.Style.Glass>=0)tile.Background.Opacity=1-Math.Clamp(page.Style.Glass,0,65)/100d;
            if(page.Style.Free){
                tile.SizeChanged+=(_,_)=>tile.RenderTransform=new TranslateTransform(
                    (Math.Clamp(k.Fx??k.X,0,page.Columns-k.W)-k.X)*board.ActualWidth/page.Columns,
                    (Math.Clamp(k.Fy??k.Y,0,page.Rows-k.H)-k.Y)*board.ActualHeight/page.Rows);
            }
            Put(board,tile,k.X,k.Y,k.W,k.H);
        }
        board.AllowDrop=true;board.Drop-=BoardDrop;board.Drop+=BoardDrop;
    }
    void BoardDrop(object sender,DragEventArgs e){
        var pos=e.GetPosition(board);int x=(int)(pos.X*page.Columns/board.ActualWidth),y=(int)(pos.Y*page.Rows/board.ActualHeight);
        if(e.Data.GetData("FlowDeckApp") is string exe&&Apps.Valid(exe)){Register(exe,false,x,y);return;}
        if(e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length>0){Register(files[0],false,x,y);return;}
        if(e.Data.GetData("FlowDeck") is string id && (page.Style.Free?page.Place(id,(pos.X-grab.X-(page.Style.Gap>0?page.Style.Gap/2d:5))*page.Columns/board.ActualWidth,(pos.Y-grab.Y-(page.Style.Gap>0?page.Style.Gap/2d:5))*page.Rows/board.ActualHeight):page.Move(id,x,y))){chosen=id;Commit();Refresh();}
        else Note("빈칸 또는 같은 크기의 버튼으로 옮겨 주세요.");
    }
    void Add(Pad t,int x=-1,int y=-1){
        Pad? k;
        if(x>=0){
            k=(t with{X=x,Y=y}).Fresh();
            if(!page.Fits(k)){Note("빈칸에 놓아 주세요.");return;}
            page.Keys.Add(k);
        }else k=page.Add(t);
        if(k==null){
                var next=new Page{Name="프로필 "+(data.Pages.Count+1)};
                k=next.Add(t);
                if(k==null){Note("버튼 크기를 확인하세요.");return;}
                data.Pages.Add(next);page=next;data.Active=page.Id;server.Apply(page.Id);
            }
        chosen=k.Id;Commit();Refresh();Note(k.Name+" 등록 완료");
    }
    void Replace(Pad k,bool rebuild=true){
        int i=page.Keys.FindIndex(t=>t.Id==k.Id);
        if(i<0||!page.Fits(k)){Note("인접한 빈칸이 필요합니다.");Inspector();return;}
        page.Keys[i]=k;Commit();RenderGrid();if(rebuild)Inspector();
    }
    void CleanLinks(){
        var valid=data.Pages.SelectMany(p=>p.Keys).Select(t=>t.Id).ToHashSet();
        string Resolve(string id)=>id is "@projects" or "@new"||valid.Contains(id)?id:"";
        foreach(var p in data.Pages)for(int i=0;i<p.Keys.Count;i++){
            var t=p.Keys[i];p.Keys[i]=t with{DoubleTap=Resolve(t.DoubleTap),Hold=Resolve(t.Hold),Alternate=Resolve(t.Alternate),Cycle=t.Cycle?.Where(valid.Contains).ToArray(),Extra=t.Extra?.Map(Resolve)};
        }
    }
    void Delete(){if(Current is {} k){page.Keys.RemoveAll(t=>t.Id==k.Id||multi.Contains(t.Id));multi.Clear();CleanLinks();chosen="";Commit();Refresh();}}
    Window Popup(string caption,int width,int height){
        var w=new Window{Title=caption,Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=width,Height=Math.Min(height,SystemParameters.WorkArea.Height),
            Resources=Resources,Foreground=Ink,Background=B(data.Dark?"#111A2A":"#F5F7FE"),FontFamily=FontFamily,FontSize=14};
        w.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape)w.Close();};return w;
    }
    void Register(string path,bool change,int x=-1,int y=-1){
        if(!Apps.Valid(path)){Note("EXE 또는 프로그램 바로가기를 선택하세요.");return;}
        var name=System.IO.Path.GetFileNameWithoutExtension(path);var icon=Apps.Icon(path);
        var existing=page.Keys.FirstOrDefault(k=>k.Kind=="launch"&&string.Equals(path,k.Value,StringComparison.OrdinalIgnoreCase));
        if(!change&&existing!=null){chosen=existing.Id;Refresh();Note("이미 등록된 프로그램을 선택했습니다.");return;}
        if(change && Current is {} c)Replace(c with{Name=name,Kind="launch",Value=path,Image=icon,Icon="star",Repeat=0,DoubleTap="",Hold="",Alternate="",LiveGif=false,Projects=null});
        else {
            if(x<0&&page.Keys.Sum(k=>k.W*k.H)==page.Columns*page.Rows){
                page=new Page{Name="프로그램 "+(data.Pages.Count+1)};data.Pages.Add(page);data.Active=page.Id;server.Apply(page.Id);
            }
            Add(new Pad(name,"launch",path,"star",Image:icon),x,y);
        }
    }
    void Library(bool change,int x=-1,int y=-1){
        var w=Popup("프로그램 선택",680,630);
        var g=GridOf("*","48,54,*");g.Margin=new Thickness(20);w.Content=g;
        Put(g,Txt(change?"선택한 버튼에 프로그램 연결":"프로그램을 누르면 바로 등록됩니다",19,Ink,true));
        var search=Field();search.ToolTip="이름 검색";var top=GridOf("*,a");Put(g,top,0,1);Put(top,search);
        Put(top,Btn("파일 찾기",()=>{
            var dlg=new Microsoft.Win32.OpenFileDialog{Filter="프로그램|*.exe;*.lnk",DereferenceLinks=false};
            if(dlg.ShowDialog(w)==true){w.Close();Register(dlg.FileName,change,x,y);}
        }),1);
        var list=new StackPanel();var scroll=Scroll(list);Put(g,scroll,0,2);
        async void Show(){
            string filter=search.Text;list.Children.Clear();scroll.ScrollToTop();
            var found=programs.Where(a=>a.Name.Contains(filter,StringComparison.OrdinalIgnoreCase)).ToArray();
            foreach(var a in found){
                var b=Btn("",()=>{w.Close();Register(a.Path,change,x,y);});
                var r=GridOf("44,*,a");
                var im=Put(r,new Image{Width=28,Height=28});
                Put(r,Txt(a.Name,15,Ink,true),1);Put(r,Txt(a.Running?"실행 중":"＋",13,a.Running?B("#009C7B"):Blue),2);
                b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.Content=r;b.ToolTip=a.Path;
                list.Children.Add(b);
                _=Task.Run(()=>Apps.Icon(a.Path)).ContinueWith(t=>Dispatcher.InvokeAsync(()=>{if(t.IsCompletedSuccessfully)im.Source=Apps.Image(t.Result);}));
                if(list.Children.Count%20==0){await Task.Delay(45);if(!w.IsVisible||filter!=search.Text)return;}
            }
            if(found.Length==0)Label(list,"검색 결과가 없습니다. 파일 찾기를 사용하세요.");
        }
        search.TextChanged+=(_,_)=>Show();
        w.Loaded+=async (_,_)=>{search.Focus();programs.Clear();programs.AddRange(await Task.Run(Apps.Scan));Show();};
        w.ShowDialog();
    }
}
