using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace AIControlCenter {
    internal static class ThemePainting {
        internal static Bitmap ImageFor(VisualTheme theme,bool header){
            byte[] bytes=header?theme.Header:theme.Wallpaper;
            string resource=header && bytes==null?(theme.Art=="Lantern"?"ArcaneWorkshop.jpg":theme.Art=="Orbital"?"orbital.jpg":theme.Art=="Cottage"?"cottage.jpg":null):null;
            if(bytes==null && resource==null)return null;
            using(Stream s=bytes!=null?(Stream)new MemoryStream(bytes):typeof(ThemePainting).Assembly.GetManifestResourceStream(resource)){
                if(s==null)throw new InvalidDataException("Missing built-in artwork.");
                using(var image=Image.FromStream(s))return new Bitmap(image);
            }
        }
        internal static void Draw(Graphics g,Rectangle bounds,Bitmap image,VisualTheme t,int opacity){
            using(var b=new SolidBrush(t.ColorOf("Background")))g.FillRectangle(b,bounds);
            if(image==null||opacity<=0||bounds.Width<1||bounds.Height<1)return;
            double sx=(double)bounds.Width/image.Width,sy=(double)bounds.Height/image.Height;
            double scale=t.Mode=="Center"?1:t.Mode=="Fit"?Math.Min(sx,sy):Math.Max(sx,sy);
            int w=Math.Max(1,(int)(image.Width*scale)),h=Math.Max(1,(int)(image.Height*scale)),dx=bounds.Width-w,dy=bounds.Height-h;
            int x=bounds.X+(t.Position=="Left"?0:t.Position=="Right"?dx:dx/2);
            int y=bounds.Y+(t.Position=="Top"?0:t.Position=="Bottom"?dy:dy/2);
            using(var attr=new ImageAttributes()){
                var m=new ColorMatrix();m.Matrix33=opacity/100f;attr.SetColorMatrix(m);attr.SetWrapMode(WrapMode.TileFlipXY);
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.DrawImage(image,new Rectangle(x,y,w,h),0,0,image.Width,image.Height,GraphicsUnit.Pixel,attr);
            }
        }
    }
    internal sealed class ThemeSample:Control {
        VisualTheme sample;Bitmap art;byte[] lastHeader;string lastArt;
        internal ThemeSample(){DoubleBuffered=true;Height=80;Dock=DockStyle.Top;AccessibleName="Theme preview";}
        internal void SetSample(VisualTheme t){if(lastHeader!=t.Header || lastArt!=t.Art){var next=ThemePainting.ImageFor(t,true);if(art!=null)art.Dispose();art=next;lastHeader=t.Header;lastArt=t.Art;}sample=t;Invalidate();}
        protected override void OnPaint(PaintEventArgs e){
            if(sample==null)return;
            ThemePainting.Draw(e.Graphics,ClientRectangle,art,sample,sample.Opacity);
            var card=new Rectangle(12,9,Math.Min(250,Width-24),Height-18);
            using(var b=new SolidBrush(sample.ColorOf("Panel")))e.Graphics.FillRectangle(b,card);
            using(var b=new SolidBrush(sample.ColorOf("Accent")))e.Graphics.FillRectangle(b,card.X,card.Y,3,card.Height);
            TextRenderer.DrawText(e.Graphics,sample.Name,Font,new Point(26,15),sample.ColorOf("Text"));
            TextRenderer.DrawText(e.Graphics,"Service log",Font,new Point(26,38),sample.ColorOf("Muted"));
            using(var b=new SolidBrush(sample.ColorOf("Meter")))e.Graphics.FillRectangle(b,26,Height-16,76,3);
        }
        protected override void Dispose(bool disposing){if(disposing && art!=null)art.Dispose();base.Dispose(disposing);}
    }
}
