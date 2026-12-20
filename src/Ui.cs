using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SecondMe
{
    static class Ui
    {
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);
        static readonly Lazy<Icon> appIcon=new Lazy<Icon>(CreateAppIcon);
        public static Icon AppIcon { get { return appIcon.Value; } }
        static Icon CreateAppIcon()
        {
            using(var bitmap=new Bitmap(32,32))
            {
                using(var g=Graphics.FromImage(bitmap))
                {
                    Box(g,new Rectangle(0,0,32,32),9,Accent,Color.Empty);
                    Icon(g,"clock",3,3,26,Color.White);
                }
                IntPtr handle=bitmap.GetHicon();
                try { return (Icon)System.Drawing.Icon.FromHandle(handle).Clone(); }
                finally { DestroyIcon(handle); }
            }
        }
        public static readonly Color Ink=Color.FromArgb(28,43,61), Muted=Color.FromArgb(86,105,127),
            Accent=Color.FromArgb(0,112,103), Mint=Color.FromArgb(224,245,239),
            Canvas=Color.FromArgb(244,247,250), Line=Color.FromArgb(219,227,235),
            Red=Color.FromArgb(172,54,62), Blue=Color.FromArgb(43,92,176);
        public const TextFormatFlags TextFlags=TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|
            TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis;
        public static int TextWidth(Graphics g,string text,Font font)
        {
            return TextRenderer.MeasureText(g,text,font,new Size(Int32.MaxValue,Int32.MaxValue),
                TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix).Width;
        }

        // ButtonBase skips its normal background pass when owner-drawn. Cover the
        // entire buffer, including the corners and the space around switch labels.
        public static void ClearSurface(Control control,Graphics g)
        {
            Color background=control.Parent==null?Color.White:control.Parent.BackColor;
            using(var brush=new SolidBrush(background)) g.FillRectangle(brush,control.ClientRectangle);
        }

        public static void Box(Graphics g,Rectangle bounds,int radius,Color fill,Color border)
        {
            if(bounds.Width<2 || bounds.Height<2) return;
            var old=g.SmoothingMode;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            int d=Math.Min(radius*2,Math.Min(bounds.Width-1,bounds.Height-1));
            int x=bounds.X,y=bounds.Y,r=bounds.Right-1,b=bounds.Bottom-1;
            using(var path=new GraphicsPath())
            {
                path.AddArc(x,y,d,d,180,90);
                path.AddArc(r-d,y,d,d,270,90);
                path.AddArc(r-d,b-d,d,d,0,90);
                path.AddArc(x,b-d,d,d,90,90);
                path.CloseFigure();
                using(var brush=new SolidBrush(fill)) g.FillPath(brush,path);
                if(!border.IsEmpty) using(var pen=new Pen(border)) g.DrawPath(pen,path);
            }
            g.SmoothingMode=old;
        }

        // Keep native editing, selection and keyboard navigation in the input itself.
        public static void Frame(Control input,int horizontal=10,int vertical=8)
        {
            var owner=input.Parent;
            var text=input as TextBox;
            if(text!=null) text.BorderStyle=BorderStyle.None;
            input.BackColor=Color.White;
            input.ForeColor=Ink;
            owner.Paint+=(s,e)=>{
                if(!input.Visible) return;
                var rect=Rectangle.Inflate(input.Bounds,horizontal,vertical);
                Box(e.Graphics,rect,7,Color.White,input.Focused?Accent:Line);
            };
            EventHandler repaint=delegate { owner.Invalidate(Rectangle.Inflate(input.Bounds,horizontal+1,vertical+1)); };
            input.GotFocus+=repaint;
            input.LostFocus+=repaint;
            input.VisibleChanged+=repaint;
        }

        public static void Icon(Graphics g,string name,float x,float y,float size,Color color)
        {
            var state=g.Save();
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TranslateTransform(x,y);
            g.ScaleTransform(size/20f,size/20f);
            using(var p=new Pen(color,1.65f) { StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round })
            {
                switch(name)
                {
                    case "clock":
                        g.DrawEllipse(p,2,2,16,16); g.DrawLines(p,new[]{new Point(10,5),new Point(10,10),new Point(14,12)}); break;
                    case "导出记录":
                        g.DrawLine(p,10,2,10,12);g.DrawLine(p,6,8,10,12);g.DrawLine(p,14,8,10,12);
                        g.DrawLines(p,new[]{new Point(3,13),new Point(3,17),new Point(17,17),new Point(17,13)});break;
                    case "分析记录":
                        g.DrawLine(p,2,17,18,17);p.Width=2.5f;
                        g.DrawLine(p,5,13,5,9);g.DrawLine(p,10,13,10,3);g.DrawLine(p,15,13,15,6);break;
                    case "模型设置":
                        for(int i=0;i<3;i++)
                        {
                            int cy=4+6*i,cx=i==1?13:7;
                            g.DrawLine(p,2,cy,cx-2,cy); g.DrawLine(p,cx+2,cy,18,cy); g.DrawEllipse(p,cx-2,cy-2,4,4);
                        }
                        break;
                    case "删除当天":
                        g.DrawLine(p,3,5,17,5);g.DrawLine(p,8,2,12,2);
                        g.DrawLines(p,new[]{new Point(5,5),new Point(6,18),new Point(14,18),new Point(15,5)});
                        g.DrawLine(p,9,9,9,14);g.DrawLine(p,11,9,11,14);break;
                    case "文件范围":
                        g.DrawPolygon(p,new[]{new Point(2,4),new Point(8,4),new Point(10,6),new Point(18,6),new Point(18,16),new Point(2,16)});
                        g.DrawLine(p,2,9,18,9);break;
                    case "暂停记录":
                        p.Width=3;g.DrawLine(p,7,4,7,16);g.DrawLine(p,13,4,13,16);break;
                    case "开始记录": case "继续记录":
                        using(var brush=new SolidBrush(color)) g.FillPolygon(brush,new[]{new Point(5,3),new Point(17,10),new Point(5,17)});break;
                    case "发送分析":
                        g.DrawPolygon(p,new[]{new Point(2,9),new Point(18,2),new Point(12,18),new Point(9,11)});
                        g.DrawLine(p,9,11,18,2);break;
                }
            }
            g.Restore(state);
        }

        public static Label Heading(Control parent,string title,int x,int y,int width)
        {
            var heading=new Label {Text=title,ForeColor=Ink,Font=new Font(parent.Font.FontFamily,16,FontStyle.Bold),
                TextAlign=ContentAlignment.MiddleLeft,BackColor=Color.Transparent};
            heading.SetBounds(x,y,width,38);
            parent.Controls.Add(heading);
            return heading;
        }
    }

    abstract class RecordGrid : DataGridView
    {
        protected RecordGrid()
        {
            DoubleBuffered=true;
            ReadOnly=true;
            RowHeadersVisible=AllowUserToAddRows=AllowUserToDeleteRows=AllowUserToResizeRows=false;
            EnableHeadersVisualStyles=MultiSelect=false;
            BorderStyle=BorderStyle.None;
            CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
            ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None;
            ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            BackgroundColor=Color.White;
            ColumnHeadersDefaultCellStyle.ForeColor=Ui.Muted;
            DefaultCellStyle.ForeColor=DefaultCellStyle.SelectionForeColor=Ui.Ink;
            SelectionMode=DataGridViewSelectionMode.FullRowSelect;
        }
        protected void AddColumn(string name,string title)
        {
            Columns.Add(new DataGridViewTextBoxColumn {Name=name,HeaderText=title,SortMode=DataGridViewColumnSortMode.NotSortable});
        }
    }

    enum ButtonStyle { Normal,Primary,Soft,Quiet,Danger,Tab }
    sealed class ActionButton : Button
    {
        readonly ButtonStyle style;
        readonly bool icon;
        bool hover,down,active;
        public bool Active { set {active=value; Invalidate();} }
        public ActionButton(string text,ButtonStyle style=ButtonStyle.Normal,bool icon=false)
        {
            this.style=style;
            this.icon=icon;
            FlatStyle=FlatStyle.Flat;
            FlatAppearance.BorderSize=0;
            Text=text;
            Cursor=Cursors.Hand;
            SetStyle(ControlStyles.Opaque|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover=true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover=down=false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); down=true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); down=false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            Ui.ClearSurface(this,g);
            Color fill=Color.White,fg=Ui.Ink,edge=Ui.Line;
            if(style==ButtonStyle.Primary) { fill=Ui.Accent; fg=Color.White; edge=Color.Empty; }
            if(style==ButtonStyle.Soft || active) { fill=Ui.Mint;fg=Ui.Accent;edge=Color.Empty; }
            if(style==ButtonStyle.Quiet || style==ButtonStyle.Danger || (style==ButtonStyle.Tab && !active))
            {
                fill=Color.Empty; edge=Color.Empty;fg=style==ButtonStyle.Danger?Ui.Red:Ui.Muted;
            }
            if(!Enabled) { fill=Color.FromArgb(231,236,241); fg=Color.FromArgb(112,128,145);edge=Color.Empty; }
            else if(hover || down)
            {
                fill=style==ButtonStyle.Primary?Color.FromArgb(0,89,83):
                    style==ButtonStyle.Danger?Color.FromArgb(255,232,232):Color.FromArgb(213,238,235);
                if(style==ButtonStyle.Normal) edge=Ui.Accent;
                if(down) fill=ControlPaint.Dark(fill,.05f);
            }
            int size=(int)Math.Round(Font.Size*1.7),gap=size*2/5;
            if(!fill.IsEmpty) Ui.Box(g,ClientRectangle,Math.Max(6,size/2),fill,edge);
            int w=Ui.TextWidth(g,Text,Font);
            int x=Math.Max(2,(Width-w-(icon?size+gap:0))/2);
            if(icon)
            {
                Ui.Icon(g,Text,x,(Height-size)/2f,size,fg);
                x+=size+gap;
            }
            TextRenderer.DrawText(g,Text,Font,new Rectangle(x,0,Width-x-1,Height),fg,Ui.TextFlags);
            if(Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-4,-4),fg,fill);
        }
    }

    sealed class StatusLabel : Label
    {
        public StatusLabel() { DoubleBuffered=true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            Ui.ClearSurface(this,e.Graphics);
            Ui.Box(e.Graphics,ClientRectangle,Height/2,ForeColor==Ui.Accent?Ui.Mint:Ui.Canvas,Color.Empty);
            TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,ForeColor,Ui.TextFlags|TextFormatFlags.HorizontalCenter);
        }
    }

    sealed class ToggleSwitch : CheckBox
    {
        public ToggleSwitch() { Cursor=Cursors.Hand; DoubleBuffered=true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            int h=(int)(Font.Size*1.9),w=h*7/4,y=(Height-h)/2;
            var g=e.Graphics;
            Ui.ClearSurface(this,g);
            Ui.Box(g,new Rectangle(1,y,w,h),h/2,Checked?Ui.Accent:Color.FromArgb(155,170,185),Color.Empty);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.FillEllipse(Brushes.White,Checked?w-h+3:3,y+2,h-5,h-5);
            TextRenderer.DrawText(g,Text,Font,new Rectangle(w+9,0,Width-w-9,Height),Ui.Ink,Ui.TextFlags);
            if(Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,ClientRectangle);
        }
    }
}
