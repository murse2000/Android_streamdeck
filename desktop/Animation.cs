using System.Drawing.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
namespace FlowDeck;

// Encode an icon once on import. Both clients share the same bounded atlas and frame timings.
internal static class Animation {
    public static bool Read(string path,out string data,out string error){
        data=error="";
        using var gif=System.Drawing.Image.FromFile(path);
        if((long)gif.Width*gif.Height>16000000){error="GIF 크기가 너무 큽니다.";return false;}
        var count=gif.GetFrameCount(FrameDimension.Time);
        if(count<2){
            // GDI+ treats some non-looping GIFs as single-frame. Retain every WIC frame.
            using var source=File.OpenRead(path);
            var decoder=new GifBitmapDecoder(source,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnDemand);
            int n=Math.Min(24,decoder.Frames.Count);
            if(n<2)return FlowDeckIconImage.TryFromImage(gif,out data,out error);
            var visual=new System.Windows.Media.DrawingVisual();
            using(var dc=visual.RenderOpen()){
                for(int j=0;j<n;j++)dc.DrawImage(decoder.Frames[j],new System.Windows.Rect(j*56,0,56,56));
            }
            var bitmap=new RenderTargetBitmap(56*n,56,96,96,System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render(visual);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bitmap));
            using var ms=new MemoryStream();enc.Save(ms);
            data="anim:"+string.Join(",",Enumerable.Repeat("220",n))+":"+Convert.ToBase64String(ms.ToArray());
            return true;
        }
        var times=gif.PropertyIdList.Contains(0x5100)?gif.GetPropertyItem(0x5100)?.Value:null;
        int frames=Math.Min(count,24);
        int Delay(int n)=>times!=null && times.Length>=4*n+4?Math.Clamp(BitConverter.ToInt32(times,n*4)*10,50,3000):100;
        using var atlas=new System.Drawing.Bitmap(56*frames,56);
        using var g=System.Drawing.Graphics.FromImage(atlas);
        var scale=56f/Math.Max(gif.Width,gif.Height);var w=gif.Width*scale;var h=gif.Height*scale;
        var durations=new List<int>();
        for(int i=0;i<frames;i++){
            var idx=i*count/frames;
            gif.SelectActiveFrame(FrameDimension.Time,idx);
            g.DrawImage(gif,i*56+(56-w)/2,(56-h)/2,w,h);
            durations.Add(Math.Min(3000,Enumerable.Range(idx,(i+1)*count/frames-idx).Sum(Delay)));
        }
        g.Flush();
        using var stream=new MemoryStream();atlas.Save(stream,ImageFormat.Png);
        data="anim:"+string.Join(",",durations)+":"+Convert.ToBase64String(stream.ToArray());
        return true;
    }
    public static System.Windows.Controls.Image View(string data,int size,int speed=100){
        var img=new System.Windows.Controls.Image{Width=size,Height=size};
        if(!data.StartsWith("anim:")){img.Source=Apps.Image(data);return img;}
        var parts=data.Split(':');var timings=parts[1].Split(',').Select(int.Parse).ToArray();
        var sheet=Apps.Image(parts[2])!;
        var frames=new List<BitmapSource>();
        int index=0;
        for(int i=0;i<timings.Length;i++){
            var frame=new CroppedBitmap(sheet,new System.Windows.Int32Rect(i*56,0,56,56));frame.Freeze();
            frames.Add(frame);
        }
        img.Source=frames[0];
        var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(timings[0]*100d/Math.Clamp(speed,50,200))};
        timer.Tick+=(_,_)=>{index=(index+1)%frames.Count;img.Source=frames[index];timer.Interval=TimeSpan.FromMilliseconds(timings[index]*100d/Math.Clamp(speed,50,200));};
        img.Loaded+=(_,_)=>timer.Start();
        img.Unloaded+=(_,_)=>timer.Stop();
        return img;
    }
}
