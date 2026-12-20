using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace SecondMe
{
    // Original fox artwork in a 120 x 110 coordinate space.
    static class Fox
    {
        public static readonly Size Canvas=new Size(120,110);
        const int Ink=0x482C2B, Cream=0xFFF2D5, Orange=0xFF963F, Rust=0xCA5125, Teal=0x119B8A;
        internal static Color ColorOf(int rgb) { return Color.FromArgb(255,(rgb>>16)&255,(rgb>>8)&255,rgb&255); }
        static void Shape(Graphics g,int fill,float stroke,params float[] xy)
        {
            var points=new PointF[xy.Length/2];
            for(int i=0;i<points.Length;i++) points[i]=new PointF(xy[2*i],xy[2*i+1]);
            using(var path=new GraphicsPath())
            {
                path.AddBeziers(points);
                path.CloseFigure();
                using(var b=new SolidBrush(ColorOf(fill))) g.FillPath(b,path);
                if(stroke>0) using(var p=new Pen(ColorOf(Ink),stroke) {LineJoin=LineJoin.Round}) g.DrawPath(p,path);
            }
        }
        static void Oval(Graphics g,int fill,float x,float y,float w,float h)
        {
            using(var b=new SolidBrush(ColorOf(fill))) g.FillEllipse(b,x,y,w,h);
        }
        static void Line(Graphics g,int rgb,float width,float x,float y,float x2,float y2)
        {
            using(var p=new Pen(ColorOf(rgb),width) {StartCap=LineCap.Round,EndCap=LineCap.Round}) g.DrawLine(p,x,y,x2,y2);
        }
        public static void Draw(Graphics g,bool blink,bool happy)
        {
            var reset=g.Save();
            using(var shadow=new SolidBrush(Color.FromArgb(48,52,30,31))) g.FillEllipse(shadow,11,92,98,13);
            // Curled tail with a cream tip
            var tail=g.Save();
            if(happy) { g.TranslateTransform(80,90); g.RotateTransform(-8); g.TranslateTransform(-80,-90); }
            Shape(g,0xF37D2F,3, 64,95, 66,65,98,71,100,40, 121,51,121,85,97,95, 89,99,75,100,64,95);
            Shape(g,Cream,0, 101,43, 113,50,116,65,112,74, 109,69,106,66,102,65, 103,68,102,71,102,71, 99,67,96,65,91,65, 96,60,100,53,101,43);
            Shape(g,Rust,0, 72,94, 88,94,105,86,111,77, 105,93,88,99,72,94);
            g.Restore(tail);
            // Belly, boots and neckerchief
            Shape(g,Orange,3, 31,62, 14,85,21,99,37,99, 51,98,69,103,79,94, 85,83,75,71,69,63);
            Oval(g,Cream,37,73,26,24);
            Shape(g,0x683934,2.5f, 32,97, 33,87,47,87,47,97, 47,101,31,101,32,97);
            Shape(g,0x683934,2.5f, 54,97, 54,87,68,87,69,97, 70,101,54,101,54,97);
            Line(g,Ink,2,35,85,36,90); Line(g,Ink,2,65,85,64,90);
            Shape(g,Teal,2.4f, 67,71, 83,64,88,68,91,75, 87,75,84,77,79,77, 84,79,85,82,85,86, 77,86,71,82,67,71);
            Shape(g,Teal,2.7f, 26,64, 26,76,31,78,45,83, 48,84,50,85,54,83, 67,78,76,78,75,65);
            Oval(g,Ink,44,77,12,12); Oval(g,0xFFCB51,46,79,8,8); Oval(g,Cream,47,80,3,3);
            // Ears and face
            if(blink) g.TranslateTransform(0,2);
            if(happy) { g.TranslateTransform(50,54); g.RotateTransform(-5); g.TranslateTransform(-50,-54); }
            Shape(g,Orange,3, 12,42,
                8,31,8,9,12,6, 16,2,32,14,37,21,
                43,19,48,19,51,19, 49,17,46,15,45,14, 53,13,59,17,62,20,
                67,14,83,2,87,6, 91,10,91,31,87,42,
                89,47,93,51,96,53, 95,55,93,57,90,58,
                91,59,93,60,94,61, 87,70,71,75,50,75,
                29,75,13,70,6,61, 7,60,9,59,10,58,
                7,57,5,55,4,53, 7,51,11,47,12,42);
            for(int i=0;i<2;i++)
            {
                var side=g.Save();
                if(i==1) { g.TranslateTransform(100,0); g.ScaleTransform(-1,1); }
                Shape(g,0x693C32,0, 11,21, 11,3,13,2,26,13, 21,13,15,17,11,21);
                Shape(g,0xFFBE90,0, 17,37, 15,28,15,18,18,16, 21,16,27,21,31,26, 26,28,20,33,17,37);
                Shape(g,0xF38464,0, 18,32, 17,26,17,20,19,19, 22,20,24,22,26,25, 22,25,19,29,18,32);
                g.Restore(side);
            }
            Shape(g,Cream,0, 8,61, 14,58,17,50,26,51, 36,51,39,58,50,54,
                61,58,64,51,74,51, 83,50,86,58,92,61, 77,78,23,78,8,61);
            foreach(int x in new[]{30,70})
            {
                Oval(g,0xFF9A76,x<50?16:71,54,13,6);
                Line(g,Cream,3.2f,x-3,38,x+1,37);
                if(blink || happy)
                {
                    using(var pen=new Pen(ColorOf(Ink),3.2f) {StartCap=LineCap.Round,EndCap=LineCap.Round})
                        g.DrawBezier(pen,x-5,50,x-3,45,x+3,45,x+5,50);
                }
                else
                {
                    Oval(g,Ink,x-5,43,10,12);
                    Oval(g,0xFFFFFF,x-3,44,4,4);
                    Oval(g,0xD09368,x+1,51,2,2);
                }
            }
            Shape(g,Ink,0, 45,54, 45,51,55,51,55,54, 54,59,46,59,45,54);
            using(var pen=new Pen(ColorOf(Ink),2.1f) {StartCap=LineCap.Round,EndCap=LineCap.Round})
            {
                g.DrawBezier(pen,43,59,45,62,49,62,50,57);
                g.DrawBezier(pen,50,57,51,62,55,62,57,59);
            }
            g.Restore(reset);
        }
    }
}
