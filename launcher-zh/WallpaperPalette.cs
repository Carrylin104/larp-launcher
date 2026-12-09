using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace LarpLauncher
{
    // Samples one tiny local thumbnail per explicit picture selection. Never touches the source or
    // the network, and is not invoked by repaint/opacity changes. Histogram avoids averaging a
    // multi-coloured picture into gray. Transparent pixels contribute no invisible RGB hue.
    internal static class WallpaperPalette
    {
        public static string Match(ImageSource source)
        {
            var bm=source as BitmapSource;
            if(bm==null||bm.PixelWidth<1||bm.PixelHeight<1)return null;
            int w=Math.Min(40,bm.PixelWidth), h=Math.Min(32,bm.PixelHeight);
            BitmapSource small=bm;
            if(w!=bm.PixelWidth||h!=bm.PixelHeight) small=new TransformedBitmap(bm,new ScaleTransform(w/(double)bm.PixelWidth,h/(double)bm.PixelHeight));
            w=small.PixelWidth;h=small.PixelHeight;
            var straight=new FormatConvertedBitmap(small,PixelFormats.Bgra32,null,0);
            var px=new byte[w*h*4];straight.CopyPixels(px,w*4,0);
            var bins=new double[36];double amount=0,light=0,chromaWeight=0;
            for(int i=0;i<px.Length;i+=4){
                double a=px[i+3]/255.0;if(a<.08)continue;
                double b=px[i]/255.0,g=px[i+1]/255.0,r=px[i+2]/255.0;
                double hi=Math.Max(r,Math.Max(g,b)),lo=Math.Min(r,Math.Min(g,b)),c=hi-lo;
                amount+=a;light+=a*(.2126*r+.7152*g+.0722*b);
                if(c<.055||hi<.045)continue;
                double hue=hi==r?(g-b)/c:hi==g?2+(b-r)/c:4+(r-g)/c;
                hue=(hue*60+360)%360;int ix=(int)((hue+5)/10)%36;
                double weight=a*c*Math.Min(1,hi*5);chromaWeight+=weight;
                bins[ix]+=weight*.6;bins[(ix+35)%36]+=weight*.2;bins[(ix+1)%36]+=weight*.2;
            }
            if(amount<.01)return null;
            double y=light/amount;
            if(chromaWeight/amount<.048)return y>=.54?"mist":"graphite";
            int top=0;for(int i=1;i<36;i++)if(bins[i]>bins[top])top=i;
            int deg=top*10;
            if(deg>=65 && deg<158)return "grove";
            if(deg>=158&&deg<198)return y>.48?"salt":"deep";
            if(deg>=198&&deg<250)return y>.34?"blueprint":"deep";
            if(deg>=250&&deg<305)return "violet";
            if(deg>=305||deg<16)return "dusk";
            return y<.25?"dusk":"amber";
        }
    }
}