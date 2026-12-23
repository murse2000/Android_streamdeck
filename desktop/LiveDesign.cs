using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Interop;
namespace FlowDeck;
internal sealed partial class Shell{
    void StyleDialog(Pad k){
        var w=Popup("버튼 디자인",420,530);var panel=new StackPanel{Margin=new Thickness(22)};w.Content=Scroll(panel);
        var stage=Card(new Grid(),22);stage.Background=B("#DFE9FD");panel.Children.Add(stage);
        var tile=Card(Txt(k.Name,17,Ink,true),18);tile.Height=95;
        ((Grid)stage.Child).Children.Add(tile);
        Slider FieldFor(string name,int val,int min,int max,int step){
            Label(panel,name);
            var slider=new Slider{Value=val,Minimum=min,Maximum=max,TickFrequency=step,IsSnapToTickEnabled=true,Margin=new Thickness(0,5,0,12)};
            slider.Value=val;panel.Children.Add(slider);return slider;
        }
        var radius=FieldFor("모서리 · 0은 기본값",k.Radius,0,38,1);
        var shade=FieldFor("그림자 강도",k.Shade,0,200,5);
        var speed=FieldFor("움직이는 아이콘 속도",k.Speed,50,200,10);
        var summary=Txt("",13,Sub);panel.Children.Add(summary);
        Pad Update(Pad t)=>t with{Radius=radius.Value==0?0:Math.Max(6,(int)radius.Value),Shade=(int)shade.Value,Speed=(int)speed.Value};
        void PreviewStyle(){
            var s=Update(k);server.DesignPreview=s;server.InvalidatePreview();
            tile.CornerRadius=new CornerRadius(s.Radius==0?16:s.Radius);
            tile.Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=12,Opacity=s.Shade*.002,ShadowDepth=4};
            tile.Child=Row(Animation.View(k.Image.StartsWith("anim:")?k.Image:MotionIcon("star"),36,s.Speed),Txt("  "+k.Name,15,Ink,true));
            summary.Text=$"모서리 {s.Radius}   ·   그림자 {s.Shade}%   ·   속도 {s.Speed}%";
        }
        foreach(var slider in new[]{radius,shade,speed})slider.ValueChanged+=(_,_)=>PreviewStyle();
        w.Closed+=(_,_)=>{server.DesignPreview=null;server.InvalidatePreview();};
        PreviewStyle();panel.Children.Add(Btn("적용",()=>{if(Current?.Id==k.Id)Batch(Update);w.Close();},true));w.ShowDialog();
    }
    void VideoTest(){
        var k=page.Keys.FirstOrDefault(t=>t.Kind=="screen"&&!t.Guard&&server.Source(t)==null);
        if(k==null){Note("공유 대상이 비어 있는 미니 화면을 선택하세요.");return;}
        var w=Popup("Flow Deck  ·  영상 테스트",840,500);
        var g=new Grid{Background=new LinearGradientBrush(Color.FromRgb(17,51,140),Color.FromRgb(13,161,197),25)};
        w.Content=g;
        var text=Txt("",36,White,true);text.HorizontalAlignment=HorizontalAlignment.Center;g.Children.Add(text);
        var track=new ProgressBar{Height=12,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(36),Foreground=White,Background=B("#55FFFFFF")};g.Children.Add(track);
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(16)};
        int taps=0;w.MouseLeftButtonDown+=(_,_)=>taps++;
        timer.Tick+=(_,_)=>{text.Text=$"Flow Deck   {DateTime.Now:HH:mm:ss.fff}   ·   {taps}";track.Value=Environment.TickCount64%3000/30d;};
        w.Show();timer.Start();
        var win=new LiveWindow(new WindowInteropHelper(w).Handle,(uint)Environment.ProcessId,"영상 테스트",new WindowSlot(Environment.ProcessPath!,"",0,0,1,1,false));
        var source=new MiniSource("screen",win.Key,Window:win);
        server.Share(k,source);Inspector();
        w.Closed+=(_,_)=>{timer.Stop();if(server.Source(k)?.Window==win)server.Share(k,null);Inspector();};
    }
}
