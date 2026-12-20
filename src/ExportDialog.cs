using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace SecondMe
{
    sealed class ExportDialog : Form
    {
        readonly Store store;
        readonly DateTimePicker from,to;
        readonly Label count=new Label { AutoEllipsis=true };
        readonly Button save=new ActionButton("选择保存位置…",ButtonStyle.Primary);
        readonly Button cancel=new ActionButton("取消");
        readonly ComboBox format=new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList };
        readonly Panel options=new Panel();
        CancellationTokenSource job;
        public long Written { get; private set; }
        public string OutputPath { get; private set; }

        public ExportDialog(Store source,DateTime day)
        {
            store=source;
            Text="导出记录";
            Icon=Ui.AppIcon;
            StartPosition=FormStartPosition.CenterParent;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MinimizeBox=MaximizeBox=false;
            ShowInTaskbar=false;
            Font=new Font("Microsoft YaHei UI",10);
            BackColor=Ui.Canvas;
            ForeColor=Ui.Ink;
            DoubleBuffered=true;
            ClientSize=new Size(584,340);
            options.SetBounds(0,0,584,244);
            Controls.Add(options);
            Place(new Label {Text="时间范围",Font=new Font(Font,FontStyle.Bold)},24,20,170,26);
            Place(new Label {Text="本地时间，包含开始和结束时刻",ForeColor=Ui.Muted,
                TextAlign=ContentAlignment.MiddleRight},290,14,268,29);
            Preset("所选日期",24,()=>Days(day,day));
            Preset("今天",133,()=>Days(DateTime.Today,DateTime.Today));
            Preset("近 7 天",242,()=>Days(DateTime.Today.AddDays(-6),DateTime.Today));
            Preset("近 30 天",351,()=>Days(DateTime.Today.AddDays(-29),DateTime.Today));
            Preset("全部",460,()=>Days(store.OldestDay()??DateTime.Today,DateTime.Today));
            Place(new Label {Text="开始时间"},24,99,240,25);
            Place(new Label {Text="结束时间"},300,99,240,25);
            from=Picker(day.Date);
            to=Picker(day.Date.AddDays(1).AddSeconds(-1));
            Place(from,24,124,258,32);
            Place(to,300,124,258,32);
            Place(new Label {Text="文件格式"},24,174,96,26);
            format.Items.AddRange(new object[]{"CSV","TXT"});
            format.SelectedIndex=0;
            Place(format,119,169,210,34);
            Place(new Label {Text="按时间顺序导出。记录中可能包含域名和文件路径。",ForeColor=Ui.Muted},24,211,540,30);
            count.TextAlign=ContentAlignment.MiddleLeft;
            count.SetBounds(24,262,258,40);
            cancel.SetBounds(295,262,96,40);
            save.SetBounds(403,262,155,40);
            Controls.AddRange(new Control[]{count,cancel,save});
            AcceptButton=save;
            CancelButton=cancel;
            from.ValueChanged+=delegate { Preview(); };
            to.ValueChanged+=delegate { Preview(); };
            save.Click+=delegate { Export(); };
            cancel.Click+=delegate { if(job!=null) job.Cancel(); else Close(); };
            FormClosing+=(s,e)=>{ if(job!=null) { e.Cancel=true;job.Cancel(); } };
            Preview();
        }
        static DateTimePicker Picker(DateTime initial)
        {
            return new DateTimePicker { Format=DateTimePickerFormat.Custom, CustomFormat="yyyy-MM-dd HH:mm:ss", Value=initial };
        }
        void Place(Control c,int x,int y,int w,int h)
        {
            c.SetBounds(x,y,w,h);
            options.Controls.Add(c);
        }
        void Preset(string name,int x,Action apply)
        {
            var button=new ActionButton(name);
            button.Click+=delegate { apply(); Preview(); };
            Place(button,x,50,98,33);
        }
        void Days(DateTime start,DateTime end)
        {
            from.Value=start.Date;
            to.Value=end.Date.AddDays(1).AddSeconds(-1);
        }
        void Preview()
        {
            try
            {
                long total=store.Count(new RecordRange(from.Value,to.Value));
                save.Enabled=total>0;
                count.ForeColor=total>0?Ui.Accent:Ui.Muted;
                count.Text=total>0?"范围内共 "+total.ToString("N0")+" 条记录":"这个时间范围内没有记录";
            }
            catch(Exception ex) { count.Text=ex.Message; count.ForeColor=Color.Firebrick; save.Enabled=false; }
        }
        async void Export()
        {
            if(job!=null || !save.Enabled) return;
            var range=new RecordRange(from.Value,to.Value);
            bool csv=format.SelectedIndex==0;
            string ext=csv?"csv":"txt";
            using(var picker=new SaveFileDialog {
                Title="保存导出记录",OverwritePrompt=true,AddExtension=true,DefaultExt=ext,
                Filter=csv?"CSV (*.csv)|*.csv":"TXT (*.txt)|*.txt",
                FileName=String.Format("SecondMe_{0:yyyyMMdd_HHmmss}-{1:yyyyMMdd_HHmmss}.{2}",from.Value,to.Value,ext)
            })
            {
                if(picker.ShowDialog(this)!=DialogResult.OK) return;
                OutputPath=picker.FileName;
            }
            if(!String.Equals(Path.GetExtension(OutputPath),"."+ext,StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(this,"请使用 ."+ext+" 文件扩展名。","导出记录");
                return;
            }
            job=new CancellationTokenSource();
            save.Enabled=options.Enabled=false;
            try
            {
                Written=await RecordExport.Write(store,range,OutputPath,File.Exists(OutputPath),job.Token,
                    n=>count.Text="已写入 "+n.ToString("N0")+" 条记录");
            }
            catch(OperationCanceledException) { count.Text="已取消导出"; }
            catch(Exception ex) { MessageBox.Show(this,ex.Message,"导出失败",MessageBoxButtons.OK,MessageBoxIcon.Error); }
            finally
            {
                job.Dispose(); job=null;
                options.Enabled=true;
            }
            if(Written>0) DialogResult=DialogResult.OK;
            else Preview();
        }
    }
}
