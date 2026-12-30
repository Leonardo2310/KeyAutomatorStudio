using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
public static class StudioIcons
{
    static void Box(Graphics g, Color c, float x, float y, float w, float h, float r)
    {
        using (var brush = new SolidBrush(c))
        using (var path = new GraphicsPath())
        {
            float d = 2*r;
            path.AddArc(x,y,d,d,180,90); path.AddArc(x+w-d,y,d,d,270,90);
            path.AddArc(x+w-d,y+h-d,d,d,0,90); path.AddArc(x,y+h-d,d,d,90,90);
            path.CloseFigure(); g.FillPath(brush,path);
        }
    }

    static byte[] ImageData(int size, string state)
    {
        using (var bmp = new Bitmap(size,size))
        using (var g = Graphics.FromImage(bmp))
        using (var output = new MemoryStream())
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(size/64f,size/64f);
            Box(g, Color.FromArgb(119,168,237), 1,6,61,47,10);
            Box(g, Color.FromArgb(29,38,54), 3,8,57,43,8);
            var key = Color.FromArgb(224,238,255);
            for (int row=0; row<2; row++)
                for (int i=0; i<(row==0?5:3); i++)
                    Box(g,key,8+10*i,14+11*row,7,7,1.6f);
            Box(g,Color.FromArgb(96,174,255),8,36,22,7,2);
            g.FillEllipse(Brushes.MidnightBlue,28,24,36,36);
            Color fill = state=="Running" ? Color.SeaGreen : state=="Recording" ?
                Color.Crimson : state=="Error" ? Color.DarkOrange : Color.FromArgb(26,106,242);
            using(var badge = new SolidBrush(fill)) g.FillEllipse(badge,30,26,32,32);
            if (state=="Recording") g.FillEllipse(Brushes.White,38,34,16,16);
            else if (state=="Error") {
                Box(g,Color.White,43,31,6,14,2);
                g.FillEllipse(Brushes.White,43,47,6,6);
            } else g.FillPolygon(Brushes.White,new Point[]{new Point(41,32),new Point(56,42),new Point(41,52)});
            bmp.Save(output,ImageFormat.Png);
            return output.ToArray();
        }
    }

    public static void Make(string folder,string state)
    {
        int[] sizes = {16,20,24,32,40,48,64,96,128,256};
        using (var writer = new BinaryWriter(File.Create(Path.Combine(folder,state+".ico"))))
        {
            writer.Write((ushort)0);writer.Write((ushort)1);writer.Write((ushort)sizes.Length);
            int offset = 6+sizes.Length*16;
            var images = new byte[sizes.Length][];
            for(int i=0;i<sizes.Length;i++)
            {
                images[i]=ImageData(sizes[i],state);
                if(state=="Studio" && sizes[i]==128) File.WriteAllBytes(Path.Combine(folder,"Studio.png"),images[i]);
                writer.Write((byte)sizes[i]); writer.Write((byte)sizes[i]); writer.Write((ushort)0);
                writer.Write((ushort)1); writer.Write((ushort)32);
                writer.Write(images[i].Length); writer.Write(offset);
                offset+=images[i].Length;
            }
            foreach(var image in images) writer.Write(image);
        }
    }
}
