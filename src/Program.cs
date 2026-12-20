using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

// csc.exe alone otherwise selects legacy .NET 4 networking compatibility switches.
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace SecondMe
{
    enum LaunchMode { Manual, Startup, Resume, Tray, Fixture }

    static class Program
    {
        [System.Runtime.InteropServices.DllImport("shcore.dll")]
        static extern int SetProcessDpiAwareness(int awareness);
        [STAThread] static int Main(string[] args)
        {
            // Keep Windows scaling the 96-DPI layout even after UI Automation loads WPF.
            SetProcessDpiAwareness(0);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
#if TESTS
            if(args.Length==2 && args[0]=="--test") return Tests.Run(args[1]);
#endif
            var mode=LaunchMode.Manual;
            switch(args.Length==1 ? args[0] : null)
            {
                case "--startup": mode=LaunchMode.Startup; break;
                case "--resume": mode=LaunchMode.Resume; break;
                case "--tray": mode=LaunchMode.Tray; break;
            }
            bool first;
            using(var mutex=new Mutex(true,@"Local\SecondMe.Timeline."+WindowsIdentity.GetCurrent().User.Value,out first))
            {
                if(!first) { if(mode!=LaunchMode.Startup) MessageBox.Show("记录器已打开，请从任务栏或托盘恢复。"); return 0; }
                try
                {
                    var file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SecondMe","timeline.sqlite");
                    using(var store=new Store(file))
                    using(var ui=new Timeline(store,mode)) Application.Run(ui);
                }
                catch(Exception e) { MessageBox.Show(e.Message,"Second Me"); return 1; }
            }
            return 0;
        }
    }
    sealed class Timeline : Form
    {
        const int DesignWidth=870;
        readonly Store store;
        readonly Usage usage;
        Pet pet;
        bool locked,suspended;
        readonly DataGridView grid=new TimelineGrid();
        readonly Button start=new ActionButton("开始记录",ButtonStyle.Primary,true);
        readonly Label count=new Label {ForeColor=Ui.Muted,TextAlign=ContentAlignment.MiddleLeft};
        readonly Label state=new StatusLabel { Text="未开始", ForeColor=Ui.Muted };
        readonly Label info=new Label { AutoEllipsis=true, TextAlign=ContentAlignment.MiddleLeft };
        readonly DateTimePicker date=new DateTimePicker { Format=DateTimePickerFormat.Custom,CustomFormat="yyyy-MM-dd" };
        readonly BrowserCapture capture;
        readonly NotifyIcon tray=new NotifyIcon { Icon=Ui.AppIcon,Text="Second Me · 未开始" };
        readonly ToolStripMenuItem toggle=new ToolStripMenuItem("开始记录");
        Desktop desktop;
        FileActivity files;
        int generation;
        readonly Label fileState=new Label { ForeColor=Color.SlateGray };
        DateTime since;
        volatile bool closing;
        bool exitRequested;
        readonly bool fixture;
        readonly Desktop.Target fixtureWindow;
        bool live;
        List<Entry> rows=new List<Entry>();
        DateTime listDay, lastToday=DateTime.Today;
        readonly System.Windows.Forms.Timer refresh=new System.Windows.Forms.Timer { Interval=160 };
        public Timeline(Store events,LaunchMode mode,Desktop.Target testWindow=null)
        {
            store=events;
            usage=new Usage(store);
            fixture=mode==LaunchMode.Fixture;
            fixtureWindow=fixture?testWindow:null;
            capture=new BrowserCapture(AppendDomain,BrowserPageChanged);
            Text="Second Me  /  操作时间线";
            Icon=Ui.AppIcon;
            AutoScaleMode=AutoScaleMode.None;
            Font=new Font("Microsoft YaHei UI",10);
            BackColor=Color.White; ForeColor=Ui.Ink;
            DoubleBuffered=ResizeRedraw=true;
            ClientSize=new Size(DesignWidth,666); MinimumSize=new Size(890,470);
            StartPosition=FormStartPosition.CenterScreen;
            var title=Ui.Heading(this,"操作时间线",69,17,133);
            Place(state,210,22,100,29);
            Place(count,265,81,155,34);
            var export=AddButton("导出记录",480,17,108,38,delegate {
                using(var dialog=new ExportDialog(store,date.Value.Date))
                    if(dialog.ShowDialog(this)==DialogResult.OK)
                        info.Text="已导出 "+dialog.Written+" 条记录 · "+Path.GetFileName(dialog.OutputPath);
            });
            Place(date,24,86,157,32);
            AddButton("今天",194,81,60,34,delegate {date.Value=DateTime.Today;},ButtonStyle.Normal,false);
            var delete=AddButton("删除当天",737,80,109,36,DeleteDay,ButtonStyle.Danger);
            Place(start,716,17,130,38);
            var folders=AddButton("文件范围",19,621,106,34,delegate { if(!fixture && Settings.Edit(this)) UpdateFiles(); },ButtonStyle.Quiet);
            Place(fileState,133,622,346,32);
            fileState.AutoEllipsis=true;
            fileState.TextAlign=ContentAlignment.MiddleLeft;
            var auto=new ToggleSwitch { Text="登录自启并记录",Checked=!fixture && Settings.Startup };
            Place(auto,444,81,172,34);
            auto.Click+=delegate {
                if(fixture) return;
                try { Settings.Startup=auto.Checked; }
                catch(Exception ex) { auto.Checked=Settings.Startup; MessageBox.Show(ex.Message,"自启设置"); }
            };
            Place(info,484,621,362,34); info.ForeColor=Ui.Muted;
            info.TextAlign=ContentAlignment.MiddleRight;
            info.Text="浏览器只记录网页切换和域名。";
            var model=AddButton("模型设置",358,17,112,38,delegate {
                using(var dialog=new ModelSettingsDialog(ModelService.SettingsPath))
                    if(dialog.ShowDialog(this)==DialogResult.OK) info.Text="已保存模型设置。";
            },ButtonStyle.Quiet);
            var analysis=AddButton("分析记录",598,17,108,38,delegate {
                try
                {
                    var day=date.Value.Date;
                    using(var dialog=new AnalysisDialog(store,usage,day,ModelService.SettingsPath))
                        dialog.ShowDialog(this);
                }
                catch(IOException ex) { info.Text="未能读取记录。"+ex.Message; }
            },ButtonStyle.Soft);
            var showPet=new ToggleSwitch { Text="桌宠",Checked=!fixture && Settings.ShowPet };
            Place(showPet,628,81,92,34);
            ConfigureGrid();
            ConfigureSizing(title,folders,export,delete,start,auto,showPet,model,analysis,info);
            start.Click+=delegate { Toggle(); }; toggle.Click+=delegate { Toggle(); };
            date.ValueChanged+=delegate { Reload(); };
            refresh.Tick+=delegate { refresh.Stop(); PaintList(); };
            date.Value=DateTime.Today;
            ConfigureTray(showPet);
            Shown+=delegate {
                tray.Visible=!fixture;
                if(!fixture)
                {
                    try { ImportLatestBoot(store); }
                    catch(Exception e) { info.Text="未能补录开机时间。"+e.Message; }
                }
                Reload();
                if(!fixture) StartDesktop(showPet,mode);
            };
        }
        void ConfigureSizing(Label title,Button folders,params Control[] right)
        {
            // Always scale the original rectangles so repeated resizes don't accumulate rounding errors.
            var original=Controls.Cast<Control>().Where(c=>c!=grid).ToDictionary(c=>c,c=>c.Bounds);
            ClientSizeChanged+=delegate {
                if(WindowState==FormWindowState.Minimized || ClientSize.Width==0) return;
                int width=ClientSize.Width, height=ClientSize.Height;
                int points=Math.Max(10,Math.Min(16,Math.Min(10+(width-DesignWidth+70)/175,height/45)));
                Func<int,int> scale=n=>(n*points+5)/10;
                int extra=width-scale(DesignWidth);
                SuspendLayout();
                try
                {
                    if(Font.SizeInPoints!=points)
                    {
                        SetTimelineFonts(title,points);
                        int first=grid.FirstDisplayedScrollingRowIndex;
                        grid.RowCount=0;
                        grid.RowTemplate.Height=grid.ColumnHeadersHeight=scale(36);
                        grid.Columns[0].Width=scale(150);
                        PaintList();
                        if(first>0 && first<grid.RowCount) grid.FirstDisplayedScrollingRowIndex=first;
                    }
                    foreach(var pair in original)
                    {
                        var b=pair.Value;
                        int offset=right.Contains(pair.Key)?extra:0;
                        bool stretch=pair.Key==fileState || pair.Key==count;
                        int top=pair.Key==date ? scale(98)-date.Height/2 : scale(b.Top);
                        if(pair.Key==fileState || pair.Key==info || pair.Key==folders) top=height-scale(666-b.Top);
                        pair.Key.SetBounds(scale(b.Left)+offset,top,scale(b.Width)+(stretch?extra:0),scale(b.Height));
                    }
                    grid.SetBounds(scale(24),scale(130),width-2*scale(24),height-scale(130)-scale(55));
                }
                finally { ResumeLayout(true); }
            };
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            float k=Font.Size/10f;
            var g=e.Graphics;
            int n=(int)(36*k);
            Ui.Box(g,new Rectangle((int)(24*k),(int)(18*k),n,n),(int)(10*k),Ui.Accent,Color.Empty);
            Ui.Icon(g,"clock",30*k,24*k,24*k,Color.White);
            using(var pen=new Pen(Ui.Line))
            {
                g.DrawLine(pen,0,69*k,ClientSize.Width,69*k);
                g.DrawLine(pen,grid.Left,grid.Bottom,grid.Right,grid.Bottom);
            }
        }
        void SetTimelineFonts(Label title,int points)
        {
            var previous=new[]{Font,title.Font};
            Font=new Font(Font.FontFamily,points);
            title.Font=new Font(Font.FontFamily,points*1.6f,FontStyle.Bold);
            grid.DefaultCellStyle.Font=grid.ColumnHeadersDefaultCellStyle.Font=Font;
            foreach(var font in previous) font.Dispose();
        }
        void ConfigureGrid()
        {
            grid.CellValueNeeded+=(sender,e)=>{
                if(e.RowIndex>=rows.Count) e.Value=e.ColumnIndex==0?"—":"当天还没有记录";
                else e.Value=e.ColumnIndex==0?rows[e.RowIndex].Time.ToString("HH:mm:ss.fff"):rows[e.RowIndex].Action;
            };
            Place(grid,24,130,822,481);
            grid.CellDoubleClick+=(sender,e)=>{
                if(e.RowIndex>=0 && e.RowIndex<rows.Count) MessageBox.Show(this,rows[e.RowIndex].Action,"操作详情");
            };
        }
        void ConfigureTray(CheckBox showPet)
        {
            tray.ContextMenuStrip=new ContextMenuStrip();
            tray.ContextMenuStrip.Items.Add("查看时间线",null,delegate{ Restore(); });
            tray.ContextMenuStrip.Items.Add(toggle);
            var petItem=new ToolStripMenuItem("显示桌宠") { Checked=showPet.Checked };
            tray.ContextMenuStrip.Items.Add(petItem);
            petItem.Click+=delegate { showPet.Checked=!showPet.Checked; };
            showPet.CheckedChanged+=delegate {
                petItem.Checked=showPet.Checked;
                if(fixture) return;
                Settings.ShowPet=showPet.Checked;
                if(pet!=null) pet.SetVisible(showPet.Checked);
            };
            tray.ContextMenuStrip.Items.Add("退出",null,delegate{ exitRequested=true; Close(); });
            tray.DoubleClick+=delegate { Restore(); };
        }
        void StartDesktop(CheckBox showPet,LaunchMode mode)
        {
            pet=new Pet(usage,()=>live ? (locked || suspended ? "已暂停" : "记录中") :
                (since==default(DateTime) ? "未开始" : "已暂停"),()=>showPet.Checked=false);
            pet.SetVisible(showPet.Checked);
            SystemEvents.SessionSwitch+=Session;
            SystemEvents.PowerModeChanged+=Power;
            if(mode==LaunchMode.Manual || mode==LaunchMode.Tray)
            {
                UpdateFiles();
                if(mode==LaunchMode.Tray) Hide();
                return;
            }
            Toggle();
            if(live && mode==LaunchMode.Startup)
            {
                Hide();
                tray.ShowBalloonTip(3000,"Second Me","正在记录操作。右键托盘图标可暂停。",ToolTipIcon.Info);
            }
        }
        void Place(Control control,int x,int y,int w,int h)
        {
            control.SetBounds(x,y,w,h); Controls.Add(control);
        }
        Button AddButton(string text,int x,int y,int w,int h,Action onClick,ButtonStyle style=ButtonStyle.Normal,bool icon=true)
        {
            var button=new ActionButton(text,style,icon);
            button.Click+=delegate { onClick(); };
            Place(button,x,y,w,h);
            return button;
        }
        void Restore()
        {
            if(WindowState==FormWindowState.Minimized) WindowState=FormWindowState.Normal;
            Show();
            Activate();
        }
        void UpdateFiles()
        {
            int current=++generation;
            if(files!=null) { files.Dispose(); files=null; }
            if(fixture) return;
            fileState.ForeColor=Color.SlateGray;
            try
            {
                var dirs=Settings.Folders();
                fileState.Text=dirs.Length==0?"文件记录已关闭":String.Format("{0} 个目录及子目录  ·  {1}",dirs.Length,live?"记录文件移动和改名":"等待开始");
                if(!live || dirs.Length==0) return;
                files=new FileActivity(dirs,(time,msg)=>Post(()=>{ if(current==generation) Record(time,msg); }),
                    msg=>Post(()=>{ if(current==generation) { fileState.ForeColor=Color.Firebrick; fileState.Text="文件记录异常 · "+msg; } }));
            }
            catch(Exception ex) { fileState.Text=ex.Message; fileState.ForeColor=Color.Firebrick; }
        }
        void Toggle()
        {
            if(!live)
            {
                since=DateTime.UtcNow;
                try
                {
                    if(!fixture || fixtureWindow!=null)
                        desktop=new Desktop(Record,fixtureWindow,SwitchWindow,EndFocus,Handle);
                }
                catch(Exception e) { MessageBox.Show(e.Message); return; }
                live=true;
                if(desktop!=null) desktop.Sample(since);
            }
            else
            {
                live=false;
                EndFocus(DateTime.UtcNow);
                if(desktop!=null) desktop.Dispose();
                desktop=null;
            }
            UpdateFiles();
            state.Text=live?"●  正在记录":"已暂停";
            state.ForeColor=live?Ui.Accent:Ui.Muted;
            tray.Text="Second Me · "+state.Text;
            toggle.Text=start.Text=live?"暂停记录":"继续记录";
        }
        void Post(Action work)
        {
            try { if(!closing) BeginInvoke(work); } catch(InvalidOperationException) {}
        }
        void SystemAction(string action)
        {
            DateTime at=DateTime.UtcNow;
            Post(()=>{
                bool blocked=locked || suspended;
                if(action=="锁定电脑") locked=true;
                if(action=="解锁电脑") locked=false;
                if(action=="系统挂起") suspended=true;
                if(action=="系统恢复") suspended=false;
                if(!live || at<since) return;
                if(locked || suspended) EndFocus(at);
                Record(at,action);
                if(blocked && !locked && !suspended && desktop!=null) desktop.Sample(at);
            });
        }
        void Session(object sender,SessionSwitchEventArgs e)
        {
            if(e.Reason==SessionSwitchReason.SessionLock) SystemAction("锁定电脑");
            if(e.Reason==SessionSwitchReason.SessionUnlock) SystemAction("解锁电脑");
        }
        void Power(object sender,PowerModeChangedEventArgs e)
        {
            if(e.Mode==PowerModes.Suspend) SystemAction("系统挂起");
            if(e.Mode==PowerModes.Resume) SystemAction("系统恢复");
        }
        internal static void ImportLatestBoot(Store store)
        {
            var query=new EventLogQuery("System",PathType.LogName,
                "*[System[Provider[@Name='Microsoft-Windows-Kernel-General'] and EventID=12]]") { ReverseDirection=true };
            using(var reader=new EventLogReader(query) { BatchSize=1 })
            using(var ev=reader.ReadEvent(TimeSpan.FromSeconds(2)))
            {
                if(ev!=null && ev.TimeCreated.HasValue && ev.RecordId.HasValue)
                    store.ImportBoot(ev.TimeCreated.Value,ev.RecordId.Value);
            }
        }
        void EndFocus(DateTime at)
        {
            capture.EndFocus();
            try { usage.Stop(at); }
            catch(IOException ex) { info.Text="未能保存前台时长。"+ex.Message; }
        }
        void SwitchWindow(DateTime at,Desktop.Target target)
        {
            if(!live || at<since || locked || suspended) return;
            if(usage.IsCurrent(target.Name))
            {
                capture.SwitchWindow(target,at);
                return;
            }
            EndFocus(at);
            var row=Save(at,Usage.Prefix+target.Name,true);
            if(row!=null) usage.Begin(row.Id,at,target.Name);
            capture.Begin(row,target);
        }
        void BrowserPageChanged(DateTime at,bool switched,string site)
        {
            if(closing || !live) return;
            try { usage.SiteChanged(capture.RowId,at,site); }
            catch(IOException ex) { info.Text="未能保存网站时长。"+ex.Message; }
            if(switched)
                Record(at,capture.Program+Usage.Separator+"切换网页"+Usage.Separator+site);
        }
        void AppendDomain(Entry row,string site)
        {
            try
            {
                if(!store.AppendDomain(row.Id,row.Time.ToUniversalTime(),row.Action,site)) return;
                usage.DomainSaved(row.Id,site);
                var displayed=rows.Find(x=>x.Id==row.Id);
                if(displayed!=null) { displayed.Action+=Usage.Separator+site; grid.Invalidate(); }
            }
            catch(IOException e) { info.Text="未能追加域名。"+e.Message; }
        }
        void Record(DateTime at,string action) { Save(at,action); }
        Entry Save(DateTime at,string action,bool foreground=false)
        {
            if(closing || !live || at<since) return null;
            try
            {
                long id=store.Add(at,action,foreground);
                var local=at.ToLocalTime();
                var entry=new Entry { Id=id,Time=local,Action=action };
                bool follow=listDay==lastToday;
                lastToday=DateTime.Today;
                if(follow && listDay!=lastToday)
                    date.Value=DateTime.Today;
                else if(local.Date==listDay)
                {
                    int idx=rows.FindIndex(r=>r.Time<=local);
                    rows.Insert(idx<0 ? rows.Count : idx,entry);
                    refresh.Start();
                }
                return entry;
            }
            catch(IOException e) { Toggle(); info.Text="写入失败，已暂停。"+e.Message; return null; }
        }
        void Reload()
        {
            listDay=date.Value.Date;
            rows=store.Read(listDay);
            PaintList();
            grid.FirstDisplayedScrollingRowIndex=0;
        }
        void PaintList()
        {
            count.Text=rows.Count.ToString("N0")+" 条记录";
            grid.RowCount=Math.Max(1,rows.Count);
            grid.Invalidate();
            grid.ClearSelection();
        }
        void DeleteDay()
        {
            if(MessageBox.Show(this,"删除 "+date.Value.ToString("yyyy-MM-dd")+" 的全部进程记录？此操作无法撤销。","删除记录",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            store.Delete(date.Value);
            usage.Deleted(date.Value);
            Reload();
        }
#if TESTS
        internal void TestFocus(string program,DateTime at)
        {
            if(!fixture) throw new InvalidOperationException();
            if(program==null) { EndFocus(at); return; }
            var target=new Desktop.Target { Name=program };
            SwitchWindow(at,target);
        }
        internal void TestToggle()
        {
            if(!fixture) throw new InvalidOperationException();
            Toggle();
        }
        internal void TestTrayClick(string text)
        {
            if(!fixture) throw new InvalidOperationException();
            tray.ContextMenuStrip.Items.Cast<ToolStripItem>().Single(item=>item.Text==text).PerformClick();
        }
#endif
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if(!exitRequested && e.CloseReason==CloseReason.UserClosing)
            {
                e.Cancel=true;
                Hide();
            }
            base.OnFormClosing(e);
        }
        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            closing=true;
            EndFocus(DateTime.UtcNow);
            if(pet!=null) pet.Dispose();
            SystemEvents.SessionSwitch-=Session;
            SystemEvents.PowerModeChanged-=Power;
            if(files!=null) files.Dispose();
            if(desktop!=null) desktop.Dispose();
            tray.Dispose(); refresh.Dispose();
            base.OnFormClosed(e);
        }
    }
}
