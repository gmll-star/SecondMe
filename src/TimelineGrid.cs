using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SecondMe
{
    sealed class TimelineGrid : RecordGrid
    {
        static readonly Color blueBg=Color.FromArgb(231,240,255), violet=Color.FromArgb(105,74,169),
            violetBg=Color.FromArgb(242,236,255), ochre=Color.FromArgb(142,86,15), sand=Color.FromArgb(255,241,217);
        static readonly string[] separator={Usage.Separator};
        public TimelineGrid()
        {
            ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(236,241,246);
            GridColor=Color.FromArgb(236,241,245);
            DefaultCellStyle.SelectionBackColor=Color.FromArgb(218,241,237);
            RowTemplate.Height=ColumnHeadersHeight=36;
            AddColumn("time","时间");
            AddColumn("action","操作");
            Columns[0].Width=150;
            Columns[1].AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill;
            VirtualMode=true;
        }
        protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e)
        {
            if(e.ColumnIndex<0) {base.OnCellPainting(e);return;}
            var g=e.Graphics;
            var b=e.CellBounds;
            var state=g.Save();
            g.SetClip(b,CombineMode.Intersect);
            try
            {
                bool time=e.ColumnIndex==0;
                int u=Math.Max(1,b.Height/18),x=b.Left+u*7;
                int center=b.Top+b.Height/2;
                if(e.RowIndex<0)
                {
                    using(var fill=new SolidBrush(ColumnHeadersDefaultCellStyle.BackColor)) g.FillRectangle(fill,b);
                    int pad=time?b.Height:7*u;
                    TextRenderer.DrawText(g,Convert.ToString(e.FormattedValue),Font,new Rectangle(b.Left+pad,b.Top,b.Width-pad,b.Height),Ui.Muted,Ui.TextFlags);
                    return;
                }
                e.PaintBackground(b,true);
                string text=Convert.ToString(e.FormattedValue);
                if(time)
                {
                    int dot=b.Left+b.Height/2;
                    using(var pen=new Pen(Ui.Line,1))
                    {
                        if(e.RowIndex>0) g.DrawLine(pen,dot,b.Top,dot,center-5);
                        if(e.RowIndex<RowCount-1) g.DrawLine(pen,dot,center+5,dot,b.Bottom);
                    }
                    int radius=Math.Max(3,b.Height/11);
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    if(text!="—") using(var brush=new SolidBrush(e.RowIndex==0?Ui.Accent:Color.FromArgb(165,182,201)))
                        g.FillEllipse(brush,dot-radius,center-radius,2*radius,2*radius);
                    TextRenderer.DrawText(g,text,Font,new Rectangle(b.Left+b.Height,b.Top,b.Width-b.Height,b.Height),Ui.Muted,Ui.TextFlags);
                    return;
                }
                var parts=text.Split(separator,3,StringSplitOptions.None);
                if(parts.Length>1)
                {
                    bool web=parts[1]=="切换网页";
                    string tag=web?parts[1]:parts[0];
                    string detail=web?parts[0]:parts[1];
                    Color bg=Ui.Canvas,fg=Ui.Muted;
                    if(tag=="切到") {bg=blueBg;fg=Ui.Blue;}
                    else if(web) {bg=violetBg;fg=violet;}
                    else if(tag.Contains("文件")) {bg=sand;fg=ochre;}
                    else if(tag=="打开窗口" || tag=="还原窗口") {bg=Ui.Mint;fg=Ui.Accent;}
                    int w=Math.Max(2*b.Height,Ui.TextWidth(g,tag,Font)+8*u);
                    int h=b.Height*2/3;
                    var badge=new Rectangle(x,center-h/2,w,h);
                    Ui.Box(g,badge,u*3,bg,Color.Empty);
                    TextRenderer.DrawText(g,tag,Font,badge,fg,Ui.TextFlags|TextFormatFlags.HorizontalCenter);
                    x+=w+b.Height/3;
                    text=detail;
                    if(parts.Length==3)
                    {
                        int nameWidth=Ui.TextWidth(g,detail,Font);
                        if(x+nameWidth+b.Height<b.Right)
                        {
                            TextRenderer.DrawText(g,detail,Font,new Rectangle(x,b.Top,nameWidth+2,b.Height),Ui.Ink,Ui.TextFlags);
                            x+=nameWidth+b.Height/3;
                            text=parts[2];
                            using(var pen=new Pen(Ui.Line)) g.DrawLine(pen,x,center-b.Height/5,x,center+b.Height/5);
                            x+=b.Height/3;
                        }
                        else text+=Usage.Separator+parts[2];
                    }
                }
                if(x<b.Right-8) TextRenderer.DrawText(g,text,Font,new Rectangle(x,b.Top,b.Right-x-8,b.Height),
                    parts.Length==3?Ui.Accent:Ui.Ink,Ui.TextFlags);
            }
            finally { g.Restore(state);e.Handled=true; }
        }
    }
}
