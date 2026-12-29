using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
static class QuickIcon {
    static byte[] Draw(int n) {
        using(var image=new Bitmap(n,n,PixelFormat.Format32bppArgb))
        using(var g=Graphics.FromImage(image))
        using(var outline=new GraphicsPath())
        using(var grad=new LinearGradientBrush(new RectangleF(0,0,64,64),Color.FromArgb(67,138,249),Color.FromArgb(27,67,191),65f))
        using(var white=new Pen(Color.White,5.7f))
        using(var aqua=new Pen(Color.FromArgb(139,243,255),5.2f))
        using(var mem=new MemoryStream()) {
            g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(n/64f,n/64f);
            outline.AddArc(1,1,27,27,180,90);outline.AddArc(36,1,27,27,270,90);
            outline.AddArc(36,36,27,27,0,90);outline.AddArc(1,36,27,27,90,90);outline.CloseFigure();
            g.FillPath(grad,outline);
            white.StartCap=white.EndCap=aqua.StartCap=aqua.EndCap=LineCap.Round;white.LineJoin=LineJoin.Round;
            g.DrawLines(white,new[]{new PointF(17,19),new PointF(30,31.5f),new PointF(17,44)});
            g.DrawLine(aqua,34,44,48,44);
            image.Save(mem,ImageFormat.Png);return mem.ToArray();
        }
    }
    static void Main(string[] args) {
        int[] sizes={16,24,32,48,64,128,256};
        using(var w=new BinaryWriter(File.Create(args[0]))) {
            w.Write((short)0);w.Write((short)1);w.Write((short)sizes.Length);
            var data=Array.ConvertAll(sizes,Draw);
            int off=6+16*sizes.Length;
            for(int i=0;i<sizes.Length;i++){
                w.Write((byte)sizes[i]);w.Write((byte)sizes[i]);w.Write((short)0);w.Write((short)1);w.Write((short)32);
                w.Write(data[i].Length);w.Write(off);off+=data[i].Length;
            }
            foreach(var d in data)w.Write(d);
        }
    }
}
