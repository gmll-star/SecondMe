using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace SecondMe
{
    abstract class ModelForm : Form
    {
        protected readonly Label Status=new Label { AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft };
        protected readonly string Path;
        CancellationTokenSource job;
        bool closeAfterCancel;
        protected ModelForm(string title,string path,int width,int height)
        {
            Path=path;
            Text=title;
            Icon=Ui.AppIcon;
            Font=new Font("Microsoft YaHei UI",10);
            BackColor=Ui.Canvas;
            ForeColor=Ui.Ink;
            ResizeRedraw=DoubleBuffered=true;
            StartPosition=FormStartPosition.CenterParent;
            MinimizeBox=MaximizeBox=ShowInTaskbar=false;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            ClientSize=new Size(width,height);
            FormClosing+=(s,e)=>{
                if(job!=null && e.CloseReason==CloseReason.UserClosing)
                {
                    e.Cancel=true;
                    closeAfterCancel=true;
                    job.Cancel();
                }
            };
        }
        protected void Put(Control control,int x,int y,int w,int h)
        {
            control.SetBounds(x,y,w,h);
            Controls.Add(control);
        }
        protected Button AddButton(string caption,int x,int y,int width,bool primary=false)
        {
            var b=new ActionButton(caption,primary?ButtonStyle.Primary:ButtonStyle.Normal,
                caption=="模型设置" || caption=="发送分析");
            Put(b,x,y,width,38);
            return b;
        }
        protected void Notice(string message,bool error=false)
        {
            Status.Text=message;
            Status.ForeColor=error?Color.Firebrick:Ui.Accent;
        }
        protected void CancelOrClose() { if(job!=null) job.Cancel(); else Close(); }
        protected async void Request(ModelService service,string report,string question,Action<string> success,
            Action<bool> busy)
        {
            if(job!=null) return;
            job=new CancellationTokenSource();
            busy(true);
            Notice(report==null?"正在测试连接…":"正在等待模型回复…");
            try
            {
                string reply=await service.Send(report,question,job.Token);
                job.Token.ThrowIfCancellationRequested();
                if(!IsDisposed) success(reply);
            }
            catch(OperationCanceledException)
            {
                Notice(job.IsCancellationRequested?"已取消。":"请求超时，请重试。",true);
            }
            catch(InvalidOperationException e) { Notice(e.Message,true); }
            catch(System.Net.Http.HttpRequestException e) { Notice(ModelService.ConnectionError(e),true); }
            catch(Exception) { Notice("请求失败，请检查服务地址、网络和模型设置。",true); }
            finally
            {
                job.Dispose();
                job=null;
                if(!IsDisposed)
                {
                    busy(false);
                    if(closeAfterCancel) Close();
                }
            }
        }
    }

    sealed class ModelSettingsDialog : ModelForm
    {
        readonly TextBox url=new TextBox {Name="BaseUrl"};
        readonly TextBox key=new TextBox {Name="ApiKey",UseSystemPasswordChar=true};
        readonly TextBox model=new TextBox {Name="ModelId"};
        public ModelSettingsDialog(string path) : base("模型设置",path,600,394)
        {
            Ui.Heading(this,"模型设置",24,16,225);
            Put(new Label {Text="使用兼容 OpenAI Chat Completions 的服务",ForeColor=Ui.Muted},26,60,550,27);
            Field("Base URL",url,103);
            Put(new Label {Text="例如 https://api.example.com/v1，本机可用 HTTP。",ForeColor=Ui.Muted},137,138,454,24);
            Field("API Key",key,181);
            Field("模型 ID",model,235);
            Put(new Label {Text="Windows 会为当前账户加密保存密钥。测试连接只发送测试消息。",ForeColor=Ui.Muted},26,273,552,23);
            Put(Status,26,297,550,32);
            var test=AddButton("测试连接",26,333,122);
            var cancel=AddButton("取消",339,333,104);
            var save=AddButton("保存设置",455,333,119,true);
            cancel.Click+=delegate { Close(); };
            CancelButton=cancel;
            save.Click+=delegate {
                try
                {
                    Read().Save(Path);
                    DialogResult=DialogResult.OK;
                }
                catch(InvalidOperationException e) { Notice(e.Message,true); }
                catch(Exception) { Notice("保存失败，请检查当前账户和本地目录权限。",true); }
            };
            test.Click+=delegate {
                Request(Read(),null,null,reply=>Notice("连接成功，模型已回复。"),busy=>{
                    url.Enabled=key.Enabled=model.Enabled=test.Enabled=save.Enabled=!busy;
                });
            };
            try
            {
                var current=ModelService.Load(Path);
                if(current!=null) { url.Text=current.BaseUrl; key.Text=current.ApiKey; model.Text=current.ModelId; }
            }
            catch(Exception) { Notice("无法读取本机配置，请重新填写并保存。",true); }
            url.TextChanged+=delegate {
                if(key.Text.Length>0)
                {
                    key.Clear();
                    Notice("服务地址已修改，请重新填写对应的 API Key。");
                }
                else Notice("");
            };
            key.TextChanged+=delegate { Notice(""); };
            model.TextChanged+=delegate { Notice(""); };
        }
        void Field(string label,TextBox input,int y)
        {
            Put(new Label {Text=label},24,y+3,110,27);
            Put(input,147,y,416,30);
            Ui.Frame(input,12,10);
        }
        ModelService Read()
        {
            return new ModelService { BaseUrl=url.Text.Trim(),ApiKey=key.Text.Trim(),ModelId=model.Text.Trim() };
        }
    }

    sealed class AnalysisDialog : ModelForm
    {
        readonly Store store;
        readonly Usage usage;
        DayReport report;
        readonly DateTimePicker startDate=new DateTimePicker {Name="StartDate",Format=DateTimePickerFormat.Custom,CustomFormat="yyyy-MM-dd"};
        readonly DateTimePicker endDate=new DateTimePicker {Name="EndDate",Format=DateTimePickerFormat.Custom,CustomFormat="yyyy-MM-dd"};
        readonly ComboBox filter=new ComboBox {Name="Program",DropDownStyle=ComboBoxStyle.DropDownList,MaxDropDownItems=14};
        readonly TextBox question=new TextBox {Name="Question",Text="按程序概括主要活动，列出前台使用时长和有代表性的操作。",MaxLength=2000};
        readonly TextBox preview=Viewer("Preview"),answer=Viewer("Answer");
        readonly UsageGrid overview=new UsageGrid();
        readonly ActionButton seeUsage=new ActionButton("时长概览",ButtonStyle.Tab);
        readonly ActionButton seeData=new ActionButton("发送预览",ButtonStyle.Tab);
        readonly ActionButton seeResult=new ActionButton("分析结果",ButtonStyle.Tab);
        readonly Label summary=new Label {TextAlign=ContentAlignment.MiddleRight,ForeColor=Ui.Muted,AutoEllipsis=true};
        readonly Label destination=new Label { AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft };
        readonly Button send,settings,cancel;
        ModelService service;
        bool filling;
        static TextBox Viewer(string name)
        {
            return new TextBox {Name=name,ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,
                BackColor=Color.White,BorderStyle=BorderStyle.None,Dock=DockStyle.Fill};
        }
        public AnalysisDialog(Store source,Usage meter,DateTime day,string path)
            : base("分析记录",path,870,640)
        {
            store=source;
            usage=meter;
            MaximizeBox=true;
            FormBorderStyle=FormBorderStyle.Sizable;
            MinimumSize=new Size(800,544);
            var across=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
            Ui.Heading(this,"分析记录",23,16,124);
            Put(destination,156,20,539,32);
            destination.ForeColor=Ui.Muted;
            destination.Anchor=across;
            settings=AddButton("模型设置",720,16,124);
            settings.Anchor=AnchorStyles.Top|AnchorStyles.Right;
            settings.Click+=delegate {
                using(var form=new ModelSettingsDialog(Path))
                    if(form.ShowDialog(this)==DialogResult.OK)
                    {
                        answer.Clear();
                        ShowPage(preview);
                        LoadSettings();
                    }
            };
            Put(new Label {Text="开始日期",ForeColor=Ui.Muted},24,76,150,23);
            Put(new Label {Text="结束日期",ForeColor=Ui.Muted},213,76,150,23);
            Put(new Label {Text="程序筛选",ForeColor=Ui.Muted},402,76,180,23);
            Put(startDate,26,103,166,32);
            Put(endDate,215,103,166,32);
            filter.DrawMode=DrawMode.OwnerDrawFixed;
            filter.ItemHeight=26;
            filter.FlatStyle=FlatStyle.Flat;
            filter.DrawItem+=DrawProgram;
            Put(filter,403,100,441,33);
            filter.Anchor=across;
            Put(seeUsage,26,152,106,35);
            Put(seeData,140,152,106,35);
            Put(seeResult,254,152,106,35);
            Put(summary,380,152,464,35);
            summary.Anchor=across;
            seeUsage.Click+=delegate { ShowPage(overview); };
            seeData.Click+=delegate { ShowPage(preview); };
            seeResult.Click+=delegate { ShowPage(answer); };
            foreach(var box in new[]{preview,answer})
            {
                box.ForeColor=Ui.Ink;
                Put(box,43,215,784,238);
                box.Anchor=across|AnchorStyles.Bottom;
            }
            Put(overview,43,215,784,238);
            overview.Anchor=preview.Anchor;
            Paint+=delegate(object sender,PaintEventArgs e) {
                Ui.Box(e.Graphics,Rectangle.Inflate(preview.Bounds,17,15),9,Color.White,Ui.Line);
            };
            var bottom=AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
            var warning=new Label { Text="点击「发送分析」会发送预览全文和问题，包括所选范围内的域名与文件路径。",ForeColor=Ui.Muted };
            Put(warning,25,480,819,27);
            warning.Anchor=bottom;
            var label=new Label {Text="提问",Anchor=AnchorStyles.Bottom|AnchorStyles.Left};
            Put(label,25,523,54,28);
            Put(question,94,523,738,30);
            question.Anchor=bottom;
            Ui.Frame(question,12,11);
            Put(Status,26,568,536,50);
            Status.Anchor=bottom;
            cancel=AddButton("关闭",585,577,110);
            send=AddButton("发送分析",707,577,137,true);
            cancel.Anchor=send.Anchor=AnchorStyles.Bottom|AnchorStyles.Right;
            cancel.Click+=delegate { CancelOrClose(); };
            send.Click+=delegate {
                if(service==null || report.Empty) return;
                if(String.IsNullOrWhiteSpace(question.Text)) { Notice("请填写问题。",true); return; }
                answer.Clear();
                ShowPage(preview);
                Request(service,preview.Text,question.Text.Trim(),reply=>{
                    answer.Text=reply.Replace("\r\n","\n").Replace("\n","\r\n");
                    ShowPage(answer);
                    Notice("已收到回复。结果只显示在当前窗口。");
                },busy=>{
                    send.Enabled=settings.Enabled=filter.Enabled=startDate.Enabled=endDate.Enabled=question.Enabled=!busy;
                    cancel.Text=busy?"取消请求":"关闭";
                });
            };
            filter.SelectedIndexChanged+=delegate {
                if(filling || report==null) return;
                ShowPreview();
            };
            startDate.MaxDate=endDate.MaxDate=DateTime.Today;
            startDate.Value=endDate.Value=day.Date>DateTime.Today?DateTime.Today:day.Date;
            startDate.ValueChanged+=RangeChanged;
            endDate.ValueChanged+=RangeChanged;
            RefreshReport(null);
            LoadSettings();
            ClientSizeChanged+=delegate {
                if(WindowState==FormWindowState.Minimized) return;
                float size=ClientSize.Width>=1300 && ClientSize.Height>=740 ? 12 : 10;
                if(preview.Font.Size==size) return;
                var old=preview.Font;
                preview.Font=answer.Font=overview.Font=new Font(Font.FontFamily,size);
                overview.ColumnHeadersDefaultCellStyle.Font=overview.DefaultCellStyle.Font=preview.Font;
                if(old!=Font) old.Dispose();
            };
        }
        void ShowPage(Control page)
        {
            seeResult.Enabled=answer.TextLength>0;
            seeUsage.Enabled=!report.Empty;
            seeData.Active=preview.Visible=page==preview;
            seeResult.Active=answer.Visible=page==answer;
            seeUsage.Active=overview.Visible=page==overview;
            page.BringToFront();
        }
        void ShowPreview()
        {
            var selected=filter.SelectedItem as DayReport.Group;
            preview.Text=report.Preview(selected);
            summary.Text=selected==null?report.Summary:selected.Count.ToString("N0")+" 条操作";
            answer.Clear();
            overview.Display(report,selected);
            ShowPage(selected==null && !report.Empty ? (Control)overview : preview);
            Notice("");
        }
        void DrawProgram(object sender,DrawItemEventArgs e)
        {
            if(e.Index<0 || e.Index>=filter.Items.Count) return;
            var group=filter.Items[e.Index] as DayReport.Group;
            var rect=Rectangle.Inflate(e.Bounds,-8,0);
            bool highlight=(e.State&DrawItemState.Selected)!=0 && (e.State&DrawItemState.ComboBoxEdit)==0;
            using(var fill=new SolidBrush(highlight?Ui.Mint:Color.White)) e.Graphics.FillRectangle(fill,e.Bounds);
            if(group!=null && rect.Width>235)
            {
                var right=new Rectangle(rect.Right-170,rect.Top,170,rect.Height);
                TextRenderer.DrawText(e.Graphics,group.Detail,Font,right,Ui.Muted,Ui.TextFlags|TextFormatFlags.Right);
                rect.Width-=174;
            }
            TextRenderer.DrawText(e.Graphics,group==null?"全部记录":group.Title,Font,rect,
                highlight?Ui.Accent:Ui.Ink,Ui.TextFlags);
        }
        void RangeChanged(object sender,EventArgs e)
        {
            if(filling) return;
            if(startDate.Value.Date>endDate.Value.Date)
            {
                filling=true;
                try
                {
                    if(sender==startDate) endDate.Value=startDate.Value.Date;
                    else startDate.Value=endDate.Value.Date;
                }
                finally { filling=false; }
            }
            RefreshReport(filter.SelectedItem as DayReport.Group);
        }
        void RefreshReport(DayReport.Group selected)
        {
            filling=true;
            try
            {
                report=new DayReport(store,usage,startDate.Value.Date,endDate.Value.Date,DateTime.UtcNow);
                var selectedIndex=0;
                filter.BeginUpdate();
                try
                {
                    filter.Items.Clear();
                    filter.Items.Add("全部记录");
                    for(int i=0;i<report.Groups.Count;i++)
                    {
                        var group=report.Groups[i];
                        filter.Items.Add(group);
                        if(selected!=null && group.Name==selected.Name) selectedIndex=i+1;
                    }
                    filter.SelectedIndex=selectedIndex;
                }
                finally { filter.EndUpdate(); }
                ShowPreview();
                if(selected!=null && selectedIndex==0) Notice("所选程序在这段时间没有记录，已显示全部记录。");
            }
            finally { filling=false; }
            send.Enabled=service!=null && !report.Empty;
        }
        void LoadSettings()
        {
            service=null;
            destination.Text="尚未配置服务，可先在本机查看记录。";
            Notice("");
            try
            {
                var saved=ModelService.Load(Path);
                if(saved!=null)
                {
                    destination.Text="发送至  "+saved.Validate().AbsoluteUri+"    ·    "+saved.ModelId;
                    service=saved;
                }
            }
            catch(Exception) { Notice("无法加载配置，请重新设置模型。",true); }
            send.Enabled=service!=null && !report.Empty;
        }
    }
}
