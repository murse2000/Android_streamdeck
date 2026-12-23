using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Forms=System.Windows.Forms;
namespace FlowDeck;
internal sealed partial class Shell {
    MiniSource? PickRegion(){
        var overlay=new Window{Owner=this,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
            AllowsTransparency=true,Background=new SolidColorBrush(Color.FromArgb(75,6,12,30)),Topmost=true,
            Left=SystemParameters.VirtualScreenLeft,Top=SystemParameters.VirtualScreenTop,
            Width=SystemParameters.VirtualScreenWidth,Height=SystemParameters.VirtualScreenHeight,Cursor=Cursors.Cross};
        var canvas=new Canvas();
        var box=new Border{BorderBrush=White,BorderThickness=new Thickness(2),Background=B("#303889FF")};
        var label=Txt("한 모니터 안에서 공유할 영역을 드래그하세요   ·   Esc 취소",16,White,true);
        var tag=Card(label,12);tag.Background=Blue;Canvas.SetTop(tag,36);Canvas.SetLeft(tag,48);
        canvas.Children.Add(box);canvas.Children.Add(tag);overlay.Content=canvas;
        System.Drawing.Point a=default;
        MiniSource? result=null;
        overlay.KeyDown+=(_,e)=>{if(e.Key==Key.Escape)overlay.Close();};
        overlay.MouseLeftButtonDown+=(_,_)=>{a=Forms.Cursor.Position;overlay.CaptureMouse();};
        System.Drawing.Rectangle Region(){
            var b=Forms.Cursor.Position;return new(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Abs(a.X-b.X),Math.Abs(a.Y-b.Y));
        }
        overlay.MouseMove+=(_,_)=>{
            if(!overlay.IsMouseCaptured)return;
            var r=Region();var tl=overlay.PointFromScreen(new(r.Left,r.Top));var br=overlay.PointFromScreen(new(r.Right,r.Bottom));
            Canvas.SetLeft(box,tl.X);Canvas.SetTop(box,tl.Y);box.Width=br.X-tl.X;box.Height=br.Y-tl.Y;
            label.Text=$"{r.Width} × {r.Height}   ·   놓으면 이 영역의 모든 창을 공유합니다";
        };
        overlay.MouseLeftButtonUp+=(_,_)=>{
            if(!overlay.IsMouseCaptured)return;
            overlay.ReleaseMouseCapture();var r=Region();
            var screen=Forms.Screen.AllScreens.FirstOrDefault(s=>s.Bounds.Contains(r));
            if(screen==null||r.Width<32||r.Height<32){label.Text="한 화면 안에서 32 × 32 이상으로 다시 지정하세요";return;}
            result=new("screen",screen.DeviceName,r);overlay.Close();
        };
        overlay.ShowDialog();return result;
    }
}
