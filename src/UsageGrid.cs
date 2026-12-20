using System;
using System.Drawing;
using System.Windows.Forms;

namespace SecondMe
{
    // Bars use the longest foreground time in the current selection as their scale.
    sealed class UsageGrid : RecordGrid
    {
        long maximum;
        public UsageGrid()
        {
            GridColor=ColumnHeadersDefaultCellStyle.BackColor=Ui.Canvas;
            DefaultCellStyle.SelectionBackColor=Ui.Mint;
            DefaultCellStyle.Padding=ColumnHeadersDefaultCellStyle.Padding=new Padding(9,0,6,0);
            AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
            ColumnHeadersHeight=35;
            RowTemplate.Height=40;
            AddColumn("program","程序");
            AddColumn("duration","前台时长");
            AddColumn("count","操作数");
            AddColumn("site","停留最久的网站");
            Columns[0].FillWeight=29;
            Columns[1].FillWeight=33;
            Columns[2].FillWeight=12;
            Columns[3].FillWeight=26;
        }

        public void Display(DayReport report,DayReport.Group selected)
        {
            Rows.Clear();
            maximum=0;
            foreach(var group in report.Groups)
            {
                if(selected!=null && selected!=group) continue;
                var data=group.Usage;
                string site=data==null || String.IsNullOrEmpty(data.Domain)?"—":data.Domain;
                int index=Rows.Add(group.Title,data==null?"未计时":DayReport.Duration(data.Ticks),group.Count,site);
                if(data==null) continue;
                maximum=Math.Max(maximum,data.Ticks);
                Rows[index].Tag=data;
                if(site!="—") Rows[index].Cells[3].ToolTipText=site+"    "+DayReport.Duration(data.DomainTicks);
            }
            ClearSelection();
        }
        protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e)
        {
            if(e.RowIndex<0 || e.ColumnIndex!=1 || Rows[e.RowIndex].Tag==null || maximum<=0)
            {
                base.OnCellPainting(e);
                return;
            }
            var item=(UsageItem)Rows[e.RowIndex].Tag;
            var b=e.CellBounds;
            e.PaintBackground(b,true);
            int x=b.Left+10;
            int w=b.Width-Ui.TextWidth(e.Graphics,"00:00:00.000",Font)-34;
            if(w>=25)
            {
                var track=new Rectangle(x,b.Top+b.Height/2-4,w,8);
                Ui.Box(e.Graphics,track,4,Ui.Canvas,Color.Empty);
                track.Width=Math.Max(4,(int)Math.Round(w*(double)item.Ticks/maximum));
                Ui.Box(e.Graphics,track,4,Ui.Accent,Color.Empty);
                x+=w+13;
            }
            TextRenderer.DrawText(e.Graphics,Convert.ToString(e.FormattedValue),Font,
                new Rectangle(x,b.Top,Math.Max(0,b.Right-x-4),b.Height),Ui.Ink,Ui.TextFlags);
            e.Handled=true;
        }
    }
}
