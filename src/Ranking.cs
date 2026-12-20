using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace SecondMe
{
    static class Ranking
    {
        public const int Width=350;
        const int RowHeight=52,SiteHeight=19;
        const int Ink=0xFFF8EB, Muted=0xD4DAE3, Mint=0x93EBCF;
        static readonly int[] accents={0xF6833B,0x29AC99,0x9485D9};
        static readonly int[] badges={0xFFE6C9,0xD6F3EB,0xEAE4FC};
        static readonly int[] digits={0xAC4718,0x096E64,0x65529B};
        public static int Height(UsageItem[] items)
        {
            if(items.Length==0) return 166;
            int h=94;
            foreach(var item in items) h+=RowHeight+(String.IsNullOrEmpty(item.Domain)?0:SiteHeight);
            return h;
        }
        static void Round(Graphics g,Color color,float x,float y,float w,float h,float r)
        {
            using(var path=new GraphicsPath())
            using(var b=new SolidBrush(color))
            {
                float d=Math.Min(2*r,Math.Min(w,h));
                path.AddArc(x,y,d,d,180,90); path.AddArc(x+w-d,y,d,d,270,90);
                path.AddArc(x+w-d,y+h-d,d,d,0,90); path.AddArc(x,y+h-d,d,d,90,90);
                path.CloseFigure(); g.FillPath(b,path);
            }
        }
        static void Label(Graphics g,string value,int size,int color,float x,float y,float w,float h,
            StringAlignment align=StringAlignment.Near,bool bold=false,bool number=false)
        {
            using(var font=new Font(number?"Segoe UI":"Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
            using(var brush=new SolidBrush(Fox.ColorOf(color)))
            using(var format=new StringFormat {Alignment=align, LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap})
                g.DrawString(value,font,brush,new RectangleF(x,y,w,h),format);
        }
        internal static string Duration(long ticks)
        {
            if(ticks<TimeSpan.TicksPerSecond) return "< 1秒";
            var time=TimeSpan.FromTicks(ticks);
            if(time.TotalHours>=1) return (int)time.TotalHours+"小时 "+time.Minutes.ToString("00")+"分";
            if(time.Minutes>0) return time.Minutes+"分 "+time.Seconds.ToString("00")+"秒";
            return time.Seconds+"秒";
        }
        public static void Card(Graphics g,UsageItem[] items,string status)
        {
            int h=Height(items);
            for(int pad=9;pad>0;pad--)
                Round(g,Color.FromArgb(3+(9-pad),52,31,27),10-pad,13-pad,330+pad*2,h-23+2*pad,21+pad);
            Round(g,Color.FromArgb(232,31,37,48),10,9,330,h-20,21);
            // Small clock in the title
            using(var pen=new Pen(Fox.ColorOf(0xFFAA62),2.4f) {StartCap=LineCap.Round,EndCap=LineCap.Round})
            {
                g.DrawEllipse(pen,31,29,19,19);
                g.DrawLine(pen,40.5f,33.5f,40.5f,39); g.DrawLine(pen,40.5f,39,44,41);
            }
            Label(g,"今日前三",18,Ink,57,21,129,34,StringAlignment.Near,true);
            bool live=status=="记录中";
            Round(g,Fox.ColorOf(live?0x274841:0x424956),212,26,74,25,13);
            Round(g,Fox.ColorOf(live?Mint:Muted),222,35,7,7,4);
            Label(g,status,12,live?Mint:Muted,231,25,49,26,StringAlignment.Center);
            using(var p=new Pen(Fox.ColorOf(Muted),1.8f) {StartCap=LineCap.Round,EndCap=LineCap.Round})
            {
                g.DrawLine(p,304,34,313,43); g.DrawLine(p,313,34,304,43);
            }
            using(var p=new Pen(Fox.ColorOf(0x48515F))) g.DrawLine(p,30,65,320,65);
            if(items.Length==0)
            {
                Label(g,"今天还没有使用时长",15,Ink,20,76,310,30,StringAlignment.Center,true);
                Label(g,live?"切到一个程序后，我会开始计时":"在时间线里开启记录，就能看到排行",13,Muted,20,107,310,26,StringAlignment.Center);
            }
            int y=78;
            for(int i=0;i<items.Length;i++)
            {
                Round(g,Fox.ColorOf(badges[i]),30,y+3,30,30,10);
                Label(g,(i+1).ToString(),16,digits[i],30,y+2,30,30,StringAlignment.Center,true,true);
                Label(g,items[i].Program,15,Ink,70,y-4,153,28,StringAlignment.Near,true);
                Label(g,Duration(items[i].Ticks),14,Muted,221,y-4,101,28,StringAlignment.Far);
                if(!String.IsNullOrEmpty(items[i].Domain))
                {
                    Label(g,items[i].Domain,13,Mint,71,y+19,161,23);
                    Label(g,Duration(items[i].DomainTicks),12,Mint,233,y+19,89,23,StringAlignment.Far);
                    y+=SiteHeight;
                }
                Round(g,Fox.ColorOf(0x495362),73,y+28,245,6,3);
                Round(g,Fox.ColorOf(accents[i]),73,y+28,Math.Max(6,245f*items[i].Ticks/items[0].Ticks),6,3);
                y+=RowHeight;
            }
        }
        public static Bitmap Render(int scale,UsageItem[] items,string status,Point fox,Point card,bool blink,bool happy)
        {
            int w=items==null?Fox.Canvas.Width:Width;
            int h=Fox.Canvas.Height+(items==null?0:Height(items));
            var bitmap=new Bitmap(w*scale,h*scale,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(bitmap))
            {
                g.Clear(Color.FromArgb(0,0,0,0));
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                g.ScaleTransform(scale,scale);
                if(items!=null)
                {
                    var state=g.Save();
                    g.TranslateTransform(card.X,card.Y); Card(g,items,status); g.Restore(state);
                }
                g.TranslateTransform(fox.X,fox.Y);
                Fox.Draw(g,blink,happy);
            }
            return bitmap;
        }
    }
}
