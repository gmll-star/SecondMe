using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using UIA=System.Windows.Automation;

namespace SecondMe
{
    static class Tests
    {
        static void TestProgramNames()
        {
            Assert(Desktop.DisplayName("abc","ABC 工具","ABC 套件")=="ABC 工具","prefer software name");
            Assert(Desktop.DisplayName("abc","  ","ABC 工具")=="ABC 工具","product name fallback");
            Assert(Desktop.DisplayName("abc",null,null)=="abc","no version info");
            Assert(Desktop.DisplayName("App.v2","","  ")=="App.v2","preserve executable stem");
        }
        static void TestBrowsers()
        {
            Assert(BrowserIdentity.Key("msEDGE")=="msedge" && BrowserIdentity.Key("firefox")=="firefox"
                && BrowserIdentity.Key("Brave")=="brave" && BrowserIdentity.Key("chrome-helper")==null &&
                BrowserIdentity.Key("msedgewebview2")==null,"browser process detection");
            Assert(AddressBar.Host("https://Docs.Example.com:443/a?q=test#x")=="docs.example.com" &&
                AddressBar.Host("sub.example.org/path")=="sub.example.org" &&
                AddressBar.Host("localhost:8080/demo")=="localhost","host only");
            foreach(var input in new[]{"file:///C:/path","chrome://settings","edge://newtab","about:blank","a search",
                "https://user@example.com/path","text","javascript:alert(1)","data:text/plain,hi"})
                Assert(AddressBar.Host(input)==null,"ignore "+input);
            foreach(var label in new[]{"InPrivate 浏览","无痕模式","Guest","隐身窗口","Incognito",""})
                Assert(AddressBar.Private(label),"profile mode");
            var pages=new List<string>();
            var capture=new BrowserCapture((row,host)=>pages.Add("focus "+host),
                (time,switched,site)=>{ if(switched) pages.Add("switch "+site); });
            var target=new Desktop.Target {BrowserKey="msedge"};
            var first=new Entry {Time=DateTime.UtcNow};
            capture.Begin(first,target);
            capture.Sample(first,new BrowserPage {TabId="a",Site="one.test"},DateTime.UtcNow);
            var row2=new Entry {Time=DateTime.UtcNow};
            capture.Begin(row2,target);
            capture.Sample(first,new BrowserPage {Site="stale.test"},DateTime.UtcNow);
            Action<string,string> sample=(id,site)=>capture.Sample(row2,new BrowserPage {TabId=id,Site=site},DateTime.UtcNow);
            sample("a","one.test");
            sample("a",null);
            sample("a","one.test");
            sample("b","one.test");
            sample("b","two.test");
            sample("a","one.test");
            sample("c",null);
            sample("c","");
            sample("c","three.test");
            sample("c","three.test");
            capture.SwitchWindow(target,DateTime.UtcNow);
            sample("c","three.test");
            capture.SwitchWindow(new Desktop.Target {Pid=1,BrowserKey="msedge"},DateTime.UtcNow);
            sample("c","three.test");
            sample("c","four.test");
            capture.EndFocus();
            sample("d","stale.test");
            Assert(pages.SequenceEqual(new[]{"focus one.test","focus one.test","switch one.test","switch two.test","switch one.test","switch three.test","switch three.test","switch four.test"}),
                "same-site tabs, domain changes, no edit events, no stale rows");
        }
        static void CheckBrowserTransitions()
        {
            // All equality classes for the previous and incoming tab IDs and hosts.
            string[] tabs={null,"a","b"}, hosts={null,"","first.test","second.test"};
            var target=new Desktop.Target { BrowserKey="msedge" };
            var now=DateTime.UtcNow;
            var row=new Entry {Time=now};
            var stale=new Entry {Time=now};
            var events=new List<string>();
            var capture=new BrowserCapture((r,site)=>events.Add("attach:"+site),
                (t,switched,site)=>events.Add((switched?"switch:":"site:")+site));
            int pairs=0;
            foreach(var oldTab in tabs)
            foreach(var oldSite in hosts)
            foreach(var tab in tabs)
            foreach(var site in hosts)
            {
                capture.Begin(stale,target);
                capture.Begin(row,target);
                events.Clear();
                capture.Sample(row,new BrowserPage {TabId=oldTab,Site=oldSite},now.AddMilliseconds(750));
                Assert(String.IsNullOrEmpty(oldSite)?events.Count==0:events.Single()=="attach:"+oldSite,"first observation");
                events.Clear();
                capture.Sample(stale,new BrowserPage {TabId=tab,Site=site},now);
                Assert(events.Count==0,"stale observer");
                var page=new BrowserPage {TabId=tab,Site=site};
                capture.Sample(row,page,now.AddSeconds(1));
                bool different=oldTab!=null && tab!=null && oldTab!=tab;
                string resolved=site??(different?"":oldSite);
                bool visit=!String.IsNullOrEmpty(site) && (different || (oldSite!=null && oldSite!=site));
                Assert(page.TabId==(tab??oldTab) && page.Site==resolved,"observed tab state");
                if(different || oldSite!=resolved)
                    Assert(events.Single()==(visit?"switch:":"site:")+resolved,"exactly one domain update");
                else Assert(events.Count==0,"no change");
                capture.EndFocus();
                events.Clear();
                capture.Sample(row,new BrowserPage {TabId=tab,Site=site},now);
                Assert(events.Count==0,"stopped observer");
                pairs++;
            }
            Assert(pairs==144,"tab transition coverage");
        }
        static void TestBoot(string root)
        {
            var file=Path.Combine(root,"boot.sqlite");
            var at=DateTime.Today.AddDays(-1).AddHours(10).AddTicks(12345);
            const string action="系统启动（Windows 日志）";
            using(var db=new Store(file))
            {
                db.Add(at,action);
                db.ImportBoot(at,101);
                Assert(db.Read(at).Count==1,"manual boot already imported");
                db.ImportBoot(at.AddHours(1),102);
            }
            using(var db=new Store(file))
            {
                db.ImportBoot(at.AddHours(1),102);
                var rows=db.Read(at);
                Assert(rows.Count==2 && rows[0].Time==at.AddHours(1) && rows[0].Action==action &&
                    db.Read(DateTime.Today).Count==0,"boot time, day, restart and duplicate launch");
                db.Delete(at);
            }
            using(var db=new Store(file))
            {
                db.ImportBoot(at.AddHours(1),102);
                Assert(db.Read(at).Count==0,"deleted boot remains deleted");
                db.ImportBoot(at.AddDays(1),103);
                Assert(db.Read(DateTime.Today).Count==1,"new boot after deletion");
            }
        }
        static void TestFiles(string root)
        {
            var a=Directory.CreateDirectory(Path.Combine(root,"A")).FullName;
            var b=Directory.CreateDirectory(Path.Combine(root,"B")).FullName;
            var log=new ConcurrentQueue<string>();
            var first=Path.Combine(a,"操作笔记.md");
            var second=Path.Combine(b,"操作笔记.md");
            var third=Path.Combine(b,"新名字.md");
            var folders=new List<string>{root,b};
            var other=Environment.GetEnvironmentVariable("SECONDME_TEST_DRIVE");
            if(other!=null) folders.Add(other);
            var cross=Path.Combine(a,"跨盘文件.md");
            File.WriteAllText(cross,"test-doc");
            File.WriteAllText(first,"test");
            string trash=Directory.CreateDirectory(Path.Combine(a,"node_modules")).FullName;
            Assert(FileActivity.Normalize(new[]{a,b,trash}).Length==2,"nested paths");
            using(var watch=new FileActivity(folders,(at,msg)=>log.Enqueue(msg),log.Enqueue))
            {
                File.WriteAllText(Path.Combine(trash,"ignored.md"),"test");
                File.Move(first,second);
                File.Move(second,third);
                File.WriteAllText(Path.Combine(a,"test.md"),"test");
                if(other!=null) File.Move(cross,Path.Combine(other,"跨盘文件.md"));
                Thread.Sleep(2800);
            }
            File.Move(third,first);
            Thread.Sleep(100);
            var result=String.Join("\n",log.ToArray());
            File.WriteAllText(Path.Combine(root,"files.log"),result);
            Assert((other==null ? log.Count==3 : log.Count==4 && result.Contains("可能跨盘移动文件")) && result.Contains("移动文件  ·  "+first+"  →  "+second)
                && result.Contains("重命名文件  ·  "+second+"  →  新名字.md") && result.Contains("test.md"),result);
        }
        [DllImport("user32.dll")]
        static extern void NotifyWinEvent(uint kind,IntPtr hwnd,int obj,int child);
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
        [DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr hwnd,[Out]int[] rect);
        static void TestPet(Store db,IntPtr timeline)
        {
            var area=new Rectangle(-1080,0,1080,800);
            Assert(Pet.Clamp(new Point(-100,789),area,350,360)==new Point(-350,440),"monitor bounds");
            var before=Desktop.GetForegroundWindow();
            bool hidden=false;
            using(var pet=new Pet(new Usage(db),()=>"未开始",()=>hidden=true,true))
            {
                pet.SetVisible(true);
                Assert(Desktop.Inspect(pet.Handle,timeline)==null,"pet excluded");
                int[] rect=new int[4];
                Func<int> width=()=>GetWindowRect(pet.Handle,rect)?rect[2]-rect[0]:0;
                Assert(pet.Visible && width()==120 && Desktop.GetForegroundWindow()!=pet.Handle,
                    "pet visible="+pet.Visible+" width="+width()+" focused="+(Desktop.GetForegroundWindow()==pet.Handle));
                Assert(SendMessage(pet.Handle,0x21,before,new IntPtr(1)).ToInt32()==3,"no activation");
                Action<int,int> click=(x,y)=>{
                    var point=new IntPtr(x+(y<<16));
                    SendMessage(pet.Handle,0x201,new IntPtr(1),point);
                    SendMessage(pet.Handle,0x202,IntPtr.Zero,point);
                };
                click(50,50);
                Assert(width()==Ranking.Width && Desktop.GetForegroundWindow()!=pet.Handle,"open with one click "+width());
                click(308,38);
                Assert(width()==120,"close card");
                SendMessage(pet.Handle,0x201,new IntPtr(1),new IntPtr(50+(50<<16)));
                SendMessage(pet.Handle,0x200,new IntPtr(1),new IntPtr(30+(30<<16)));
                SendMessage(pet.Handle,0x202,IntPtr.Zero,new IntPtr(50+(50<<16)));
                Assert(width()==120,"drag does not toggle ranking");
                SendMessage(pet.Handle,0x204,new IntPtr(2),new IntPtr(50+(50<<16)));
                SendMessage(pet.Handle,0x205,IntPtr.Zero,new IntPtr(50+(50<<16)));
                Assert(hidden,"hide pet");
                pet.SetVisible(false);
                Assert(!pet.Visible,"pet hidden");
                pet.SetVisible(true);
                Assert(pet.Visible && Desktop.GetForegroundWindow()!=pet.Handle,"show pet without activation");
            }
        }
        static async Task TestSubscriptions(Form form)
        {
            var t=new Desktop.Target { Handle=form.Handle, Pid=Process.GetCurrentProcess().Id, Name="Fixture" };
            string win="";
            using(var desktop=new Desktop((at,msg)=>win=msg,t))
            {
                NotifyWinEvent(16,t.Handle,0,0);
                for(int i=0; i<50 && win==""; i++) await Task.Delay(100);
                Assert(win=="最小化  ·  Fixture","WinEvent "+win);
            }
        }
        static void TestWindowSizing(Timeline form)
        {
            var grid=form.Controls.OfType<DataGridView>().Single();
            Assert(!form.Controls.OfType<RadioButton>().Any() && !form.Controls.OfType<CheckBox>().Any(c=>c.Text.Contains("控件")),"process timeline only");
            var title=form.Controls.OfType<Label>().Single(c=>c.Text=="操作时间线");
            var original=form.ClientSize;
            int count=grid.RowCount;
            var first=grid.Rows[0].Cells[1].Value;
            foreach(var size in new[]{new Size(1280,720),new Size(1600,900),new Size(1500,470),original})
            {
                form.ClientSize=size;
                Assert(grid.RowCount==count && first.Equals(grid.Rows[0].Cells[1].Value),"resize preserves records");
                Assert(grid.Bottom<=form.ClientSize.Height && grid.Height>=200 && grid.Right<=form.ClientSize.Width,"grid fits window");
                Assert(grid.Rows[0].Height==grid.ColumnHeadersHeight,"row scaling");
                Assert(title.PreferredWidth<=title.Width && title.PreferredHeight<=title.Height,"title fits after UI Automation loads");
                Assert(grid.Columns[0].Width>TextRenderer.MeasureText("23:59:59.999",grid.Font).Width,"time fits");
                if(size.Width==1600)
                {
                    Assert(form.Font.Size>=14 && grid.Rows[0].Height>45 && grid.Columns[0].Width>180,"large window text");
                    using(var image=new Bitmap(form.Width,form.Height))
                    {
                        form.DrawToBitmap(image,new Rectangle(Point.Empty,form.Size));
                        image.Save(Path.Combine(Path.GetDirectoryName(reportFile),"large.png"),ImageFormat.Png);
                    }
                }
            }
            Assert(form.Font.Size==10 && grid.Rows[0].Height==36 && grid.Columns[0].Width==150,"restore normal size");
            form.WindowState=FormWindowState.Maximized;
            if(form.ClientSize.Width>=1280 && form.ClientSize.Height>=650)
                Assert(form.Font.Size>=12 && grid.Rows[0].Height>36,"maximize scales text and rows");
            form.WindowState=FormWindowState.Normal;
            Assert(form.Font.Size==10 && grid.Rows[0].Height==36,"restore after maximize");
        }
        static async Task TestDialogReturn(Timeline form,Store db,Desktop.Target self)
        {
            int activations=0,departures=0;
            using(var events=new Desktop((t,s)=>{},self,
                (t,target)=>{ activations++; form.TestFocus(target.Name,t); },
                t=>{ departures++; form.TestFocus(null,t); },form.Handle))
            {
                NotifyWinEvent(3,form.Handle,0,0);
                await WaitForStep(()=>activations>0,"timeline foreground");
                // Exercise the actual modal form without saving any settings.
                using(var timer=new System.Windows.Forms.Timer {Interval=100})
                {
                    bool seen=false;
                    timer.Tick+=delegate {
                        var dialog=Application.OpenForms.Cast<Form>().Single(f=>f.Text=="文件记录范围");
                        if(!seen)
                        {
                            seen=true;
                            NotifyWinEvent(3,dialog.Handle,0,0);
                        }
                        else { timer.Stop(); dialog.Close(); }
                    };
                    timer.Start();
                    Assert(!Settings.Edit(form) && seen,"open and cancel folder dialog");
                }
                NotifyWinEvent(3,form.Handle,0,0);
                await WaitForStep(()=>activations>=2,"foreground after folder dialog");
                Assert(departures==0 && db.Read(DateTime.Today).Count(r=>r.Action==Usage.Prefix+self.Name)==1,
                    "dialog return must preserve one focus interval");
            }
        }
        static void Integration(Store db)
        {
            using(var form=new Timeline(db,LaunchMode.Fixture) { Opacity=0 })
            {
                Assert(form.ShowInTaskbar,"timeline has a taskbar button");
                form.ShowInTaskbar=false;
                Exception failure=null;
                form.Shown+=async delegate {
                    try
                    {
                        await Task.Delay(150);
                        await TestExport(Path.GetDirectoryName(reportFile));
                        await TestModel(Path.GetDirectoryName(reportFile));
                        TestPet(db,form.Handle);
                        await TestSubscriptions(form);
                        Assert(!form.Controls.OfType<LinkLabel>().Any(),"no browser connection UI");
                        Assert(!form.Controls.OfType<Button>().Any(b=>b.Text=="最近开机"),"no manual boot button");
                        var button=form.Controls.OfType<Button>().Single(b=>b.Text=="开始记录");
                        form.TestToggle();
                        const int WM_SYSCOMMAND=0x112, SC_MINIMIZE=0xf020, SC_RESTORE=0xf120, SC_CLOSE=0xf060;
                        SendMessage(form.Handle,WM_SYSCOMMAND,new IntPtr(SC_MINIMIZE),IntPtr.Zero);
                        Assert(form.Visible && form.WindowState==FormWindowState.Minimized,"minimize keeps window visible to shell");
                        SendMessage(form.Handle,WM_SYSCOMMAND,new IntPtr(SC_RESTORE),IntPtr.Zero);
                        Assert(form.Visible && form.WindowState==FormWindowState.Normal,"restore from taskbar");
                        SendMessage(form.Handle,WM_SYSCOMMAND,new IntPtr(SC_CLOSE),IntPtr.Zero);
                        Assert(!form.Visible && !form.IsDisposed,"close hides timeline");
                        Assert(button.Text=="暂停记录","recording continues in tray");
                        form.TestTrayClick("查看时间线");
                        Assert(form.Visible && form.WindowState==FormWindowState.Normal,"restore from tray");
                        var self=Desktop.Inspect(form.Handle,form.Handle);
                        Assert(self!=null && self.Name=="SecondMe" && self.BrowserKey==null,"timeline recognized");
                        form.TestFocus("Codex",DateTime.UtcNow);
                        await Task.Delay(20);
                        await TestDialogReturn(form,db,self);
                        await Task.Delay(25);
                        form.TestFocus("Codex",DateTime.UtcNow);
                        form.TestFocus("Codex",DateTime.UtcNow);
                        var switches=db.Read(DateTime.Today).FindAll(x=>x.Action.StartsWith(Usage.Prefix));
                        Assert(switches.Count==3 && switches[0].Action==Usage.Prefix+"Codex" &&
                            switches[1].Action==Usage.Prefix+self.Name && switches[2].Action==Usage.Prefix+"Codex"
                            && db.Durations(DateTime.Today)[self.Name]>=TimeSpan.FromMilliseconds(150).Ticks,"Codex to SecondMe to Codex and duration");
                        form.TestToggle();
                        form.Close();
                        Assert(!form.Visible && !form.IsDisposed && button.Text=="继续记录","close while paused");
                        form.TestTrayClick("查看时间线");
                        form.TestToggle();
                        Assert(button.Text=="暂停记录","resume after tray restore");
                        await Task.Delay(250);
                        TestWindowSizing(form);
                        using(var snapshot=new Bitmap(form.Width,form.Height))
                        {
                            form.DrawToBitmap(snapshot,form.ClientRectangle);
                            snapshot.Save(Path.Combine(Path.GetDirectoryName(reportFile),"preview.png"));
                        }
                        form.TestToggle();
                        Assert(button.Text=="继续记录","paused");
                    }
                    catch(Exception e) { failure=e; }
                    finally { if(!form.IsDisposed) form.TestTrayClick("退出"); }
                };
                Application.Run(form);
                if(failure!=null) throw failure;
                Assert(form.IsDisposed,"tray exit closes timeline");
            }
        }
        static Task<string> ReceiveModelRequest(TcpListener listener,bool denied=false)
        {
            return Task.Run(()=>{
                using(var client=listener.AcceptTcpClient())
                using(var stream=client.GetStream())
                using(var reader=new StreamReader(stream,Encoding.GetEncoding(28591)))
                {
                    stream.ReadTimeout=5000;
                    string first=reader.ReadLine(),line;
                    int length=0;
                    bool bearer=false;
                    while(!String.IsNullOrEmpty(line=reader.ReadLine()))
                    {
                        if(line.StartsWith("Content-Length:",StringComparison.OrdinalIgnoreCase))
                            length=Int32.Parse(line.Substring(15));
                        if(line=="Authorization: Bearer fake-model-test-key") bearer=true;
                    }
                    Assert(first=="POST /v1/chat/completions HTTP/1.1" && bearer && length>0 && length<65536,"model request headers");
                    var chars=new char[length];
                    Assert(reader.ReadBlock(chars,0,length)==length,"model body length");
                    string body=Encoding.UTF8.GetString(Encoding.GetEncoding(28591).GetBytes(chars));
                    byte[] reply=Encoding.UTF8.GetBytes("{\"choices\":[{\"message\":{\"content\":\"测试回复\"}}]}");
                    string status=denied?"401 Unauthorized":"200 OK";
                    byte[] header=Encoding.ASCII.GetBytes("HTTP/1.1 "+status+"\r\nContent-Type: application/json\r\nConnection: close\r\nContent-Length: "+reply.Length+"\r\n\r\n");
                    stream.Write(header,0,header.Length);
                    stream.Write(reply,0,reply.Length);
                    return body;
                }
            });
        }
        static async Task TestHttpsStartup()
        {
            // Check the actual app runtime starts TLS before testing the plain HTTP stub.
            var listener=new TcpListener(IPAddress.Loopback,0);
            listener.Start();
            try
            {
                var service=new ModelService {BaseUrl="https://127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port,
                    ModelId="test",ApiKey="test-key"};
                using(var timeout=new CancellationTokenSource(5000))
                {
                    var accepted=listener.AcceptTcpClientAsync();
                    var request=service.Send(null,null,timeout.Token);
                    Assert(await Task.WhenAny(accepted,request)==accepted,"HTTPS connection opened");
                    using(var peer=await accepted)
                    {
                        listener.Stop(); // Do not leave an unhandled connection open if HttpClient retries.
                        var buffer=new byte[1];
                        var received=peer.GetStream().ReadAsync(buffer,0,1);
                        Assert(await Task.WhenAny(received,request)==received && await received>0,"TLS handshake started");
                    }
                    try { await request; throw new Exception("invalid HTTPS response accepted"); }
                    catch(System.Net.Http.HttpRequestException) { }
                }
            }
            finally { listener.Stop(); }
        }
        static async Task TestModel(string root)
        {
            await TestHttpsStartup();
            Assert(ModelService.ConnectionError(new WebException("test",WebExceptionStatus.TrustFailure)).Contains("证书"),
                "certificate failure feedback");
            foreach(string invalid in new[]{"http://outside.test/v1","https://unsafe.test/v1?key=secret","https://user:password@outside.test/","file:///example"})
            {
                bool rejected=false;
                try { new ModelService {BaseUrl=invalid}.Endpoint(); }
                catch(InvalidOperationException) { rejected=true; }
                Assert(rejected,"unsafe model address");
            }
            Assert(new ModelService {BaseUrl="https://provider.test/v1/chat/completions"}.Endpoint().AbsolutePath=="/v1/chat/completions",
                "full model endpoint accepted");
            var path=Path.Combine(root,"model-test.dat");
            var listener=new TcpListener(IPAddress.Loopback,0);
            listener.Start();
            try
            {
                var url="http://127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port+"/v1/";
                using(var setup=new ModelSettingsDialog(path) { Opacity=0 })
                {
                    setup.Show();
                    setup.Controls["BaseUrl"].Text=url;
                    setup.Controls["ApiKey"].Text="fake-model-test-key";
                    setup.Controls["ModelId"].Text="local-model";
                    Assert(((TextBox)setup.Controls["ApiKey"]).UseSystemPasswordChar,"masked key");
                    var test=setup.Controls.OfType<Button>().Single(b=>b.Text=="测试连接");
                    var incoming=ReceiveModelRequest(listener);
                    test.PerformClick();
                    await WaitForStep(()=>test.Enabled,"model connection");
                    Assert(incoming.IsCompleted,"test request received");
                    var probe=new JavaScriptSerializer().DeserializeObject(await incoming) as Dictionary<string,object>;
                    var prompts=(object[])probe["messages"];
                    Assert(prompts.Length==1 && (string)((Dictionary<string,object>)prompts[0])["content"]=="Reply only with OK." &&
                        setup.Controls.OfType<Label>().Any(x=>x.Text.Contains("连接成功")) && !File.Exists(path),
                        "test connection without saving or sending activity");
                    using(var bitmap=new Bitmap(setup.Width,setup.Height))
                    {
                        setup.DrawToBitmap(bitmap,setup.ClientRectangle);
                        bitmap.Save(Path.Combine(root,"settings.png"));
                    }
                    setup.Controls.OfType<Button>().Single(b=>b.Text=="保存设置").PerformClick();
                }
                Assert(!Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains("fake-model-test-key") &&
                    ModelService.Load(path).ApiKey=="fake-model-test-key","encrypted configuration");
                ModelService.Load(path).Save(path);
                using(var edit=new ModelSettingsDialog(path))
                {
                    edit.Controls["BaseUrl"].Text="https://other.test/v1";
                    Assert(edit.Controls["ApiKey"].Text=="","key cleared on endpoint change");
                }
                var day=new DateTime(2026,4,15);
                var at=day.ToUniversalTime();
                using(var db=new Store(Path.Combine(root,"model-test.sqlite")))
                {
                    var meter=new Usage(db);
                    for(int i=1;i<=4;i++)
                    {
                        string name="应用"+i;
                        var start=at.AddMinutes(i*10);
                        var id=db.Add(start,Usage.Prefix+name,true);
                        meter.Begin(id,start,name);
                        if(i<4) meter.Stop(start.AddMinutes(i));
                    }
                    Assert(meter.ForRange(day,day,at.AddDays(1).AddMinutes(7))[0].Ticks==TimeSpan.FromMinutes(1400).Ticks,
                        "active duration ends at selected midnight");
                    db.Add(at.AddMinutes(42),"应用4"+Usage.Separator+"切换网页"+Usage.Separator+"sample.test");
                    db.Add(at.AddMinutes(43),"移动文件"+Usage.Separator+@"D:\示例.md");
                    db.Add(at.AddMinutes(43),"excluded",level:RecordLevel.Control);
                    db.Add(at.AddDays(-1),"excluded");
                    meter.Stop(at.AddMinutes(45));
                    var crossing=day.AddDays(-1).AddHours(23).AddMinutes(55).ToUniversalTime();
                    var rangeId=db.Add(crossing,Usage.Prefix+"RangeApp"+Usage.Separator+"alpha.test",true);
                    meter.Begin(rangeId,crossing,"RangeApp");
                    meter.SiteChanged(rangeId,crossing.AddMinutes(5),"beta.test");
                    db.Add(crossing.AddMinutes(5),"RangeApp"+Usage.Separator+"切换网页"+Usage.Separator+"beta.test");
                    meter.Stop(crossing.AddMinutes(10));
                    var later=day.AddDays(1).AddHours(1).ToUniversalTime();
                    var laterId=db.Add(later,Usage.Prefix+"RangeLater",true);
                    meter.Begin(laterId,later,"RangeLater");
                    meter.Stop(later.AddMinutes(30));
                    var report=new DayReport(db,meter,day,DateTime.UtcNow);
                    var all=report.Preview(null);
                    Assert(all.Contains("应用1    00:01:00.000") && all.Contains("应用4    00:05:00.000") &&
                        all.Contains("RangeApp    00:05:00.000") && all.Contains("示例.md") &&
                        !all.Contains("excluded") && report.Groups.Count==6,"full report with live time");
                    using(var form=new AnalysisDialog(db,meter,day,path) { Opacity=0 })
                    {
                        form.Show();
                        var filter=(ComboBox)form.Controls["Program"];
                        var preview=form.Controls.Find("Preview",true).Single();
                        Assert(preview.Text==all && !listener.Pending(),"offline preview");
                        var start=(DateTimePicker)form.Controls["StartDate"];
                        var end=(DateTimePicker)form.Controls["EndDate"];
                        start.Value=day.AddDays(-1);
                        Assert(preview.Text.Contains(day.AddDays(-1).ToString("yyyy-MM-dd")+" 至 "+day.ToString("yyyy-MM-dd")) &&
                            preview.Text.Contains("RangeApp    00:10:00.000") &&
                            preview.Text.Contains("alpha.test") && preview.Text.Contains("beta.test") &&
                            !preview.Text.Contains("RangeLater"),"custom date range sums times and site durations across midnight");
                        end.Value=day.AddDays(1);
                        Assert(preview.Text.Contains("RangeLater    00:30:00.000"),"custom range includes its end day");
                        start.Value=day;
                        Assert(preview.Text.Contains(day.ToString("yyyy-MM-dd")+" 至 "+day.AddDays(1).ToString("yyyy-MM-dd")) &&
                            preview.Text.Contains("RangeApp    00:05:00.000") &&
                            preview.Text.Contains("RangeLater    00:30:00.000"),"changing start refreshes range");
                        end.Value=day;
                        Assert(preview.Text.Contains("应用4    00:05:00.000") && !preview.Text.Contains("RangeLater"),
                            "single date restores original scope");
                        filter.SelectedIndex=1+report.Groups.FindIndex(group=>group.Name=="应用4");
                        Assert(preview.Text.Contains("sample.test") && !preview.Text.Contains("示例.md") &&
                            !preview.Text.Contains("应用1"),"only selected program");
                        using(var bitmap=new Bitmap(form.Width,form.Height))
                        {
                            form.DrawToBitmap(bitmap,form.ClientRectangle);
                            bitmap.Save(Path.Combine(root,"analysis.png"));
                        }
                        var incoming=ReceiveModelRequest(listener);
                        var send=form.Controls.OfType<Button>().Single(b=>b.Text=="发送分析");
                        send.PerformClick();
                        await WaitForStep(()=>send.Enabled,"analysis response");
                        Assert(incoming.IsCompleted && form.Controls.Find("Answer",true).Single().Text=="测试回复","analysis text");
                        string body=await incoming;
                        var request=new JavaScriptSerializer().DeserializeObject(body) as Dictionary<string,object>;
                        var messages=(object[])request["messages"];
                        string expected=form.Controls["Question"].Text+"\n\n【时间线数据】\n"+preview.Text;
                        Assert((string)request["model"]=="local-model" && messages.Length==2 &&
                            (string)((Dictionary<string,object>)messages[1])["content"]==expected &&
                            !body.Contains("fake-model-test-key"),"submitted exactly the selected preview");
                        var denied=ReceiveModelRequest(listener,true);
                        send.PerformClick();
                        await WaitForStep(()=>send.Enabled,"denied request");
                        await denied;
                        Assert(form.Controls.OfType<Label>().Any(c=>c.Text.Contains("401")) &&
                            form.Controls.Find("Answer",true).Single().Text.Length==0,"authentication failure clears stale result");
                        send.PerformClick();
                        await WaitForStep(listener.Pending,"pending request");
                        using(var pending=listener.AcceptTcpClient())
                        {
                            form.Controls.OfType<Button>().Single(b=>b.Text=="取消请求").PerformClick();
                            await WaitForStep(()=>send.Enabled,"cancel pending request");
                            Assert(form.Controls.OfType<Label>().Any(c=>c.Text.Contains("已取消")),"request cancellation");
                        }
                    }
                }
            }
            finally { listener.Stop(); }
        }
        static async Task WaitForStep(Func<bool> ready,string step)
        {
            for(int i=0;i<100;i++)
            {
                if(ready()) return;
                await Task.Delay(50);
            }
            throw new Exception("Timeout: "+step);
        }
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,IntPtr process);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint first,uint second,bool attach);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        static async Task FocusTestWindow(Desktop.Target target)
        {
            await Task.Delay(250);
            if(target.IsForeground()) return;
            if(target.BrowserKey!=null)
            {
                var window=UIA.AutomationElement.FromHandle(target.Handle);
                var tab=window.FindFirst(UIA.TreeScope.Descendants,
                    new UIA.PropertyCondition(UIA.AutomationElement.ControlTypeProperty,UIA.ControlType.TabItem));
                if(tab!=null && tab.Current.IsKeyboardFocusable) tab.SetFocus();
            }
            for(int attempt=0;attempt<3 && !target.IsForeground();attempt++)
            {
                if(Desktop.Owner(target.Handle)!=target.Pid) break;
                uint current=GetCurrentThreadId(), foreground=GetWindowThreadProcessId(Desktop.GetForegroundWindow(),IntPtr.Zero);
                bool attached=AttachThreadInput(current,foreground,true);
                try { SetForegroundWindow(target.Handle); }
                finally { if(attached) AttachThreadInput(current,foreground,false); }
                await Task.Delay(400);
            }
            Assert(target.IsForeground(),target.Name+" failed to activate test window");
        }
        static void TestElectron(string root)
        {
            string title=Environment.GetEnvironmentVariable("SECONDME_TEST_TITLE");
            Assert(!String.IsNullOrWhiteSpace(title),"Specify -ElectronWindow with the development window title");
            Desktop.Target target=null;
            foreach(var process in Process.GetProcessesByName("electron"))
            using(process)
            {
                if(process.MainWindowTitle==title)
                    target=Desktop.Inspect(process.MainWindowHandle,IntPtr.Zero);
            }
            Assert(target!=null,"Open the requested development window before running -ElectronWindow");
            var file=Path.Combine(root,Guid.NewGuid().ToString("N")+".sqlite");
            var day=DateTime.Today;
            string actual=null,expected=Usage.Prefix+"Electron";
            using(var db=new Store(file))
            using(var form=new Timeline(db,LaunchMode.Fixture,target) {Opacity=0,ShowInTaskbar=false})
            {
                Exception failure=null;
                form.Shown+=async delegate {
                    try
                    {
                        var button=form.Controls.OfType<Button>().Single(b=>b.Text=="开始记录");
                        var grid=form.Controls.OfType<DataGridView>().Single();
                        button.PerformClick();
                        await FocusTestWindow(target);
                        await WaitForStep(()=>db.Read(day).Any(r=>r.Action.StartsWith(Usage.Prefix)),"Electron activation");
                        await Task.Delay(550);
                        actual=Convert.ToString(grid.Rows[0].Cells[1].Value);
                        button.PerformClick();
                    }
                    catch(Exception ex) { failure=ex; }
                    finally { form.TestTrayClick("退出"); }
                };
                Application.Run(form);
                if(failure!=null) throw failure;
            }
            using(var db=new Store(file))
            {
                var meter=new Usage(db);
                var top=meter.Top(DateTime.UtcNow).Single();
                var report=new DayReport(db,meter,day,DateTime.UtcNow).Preview(null);
                var range=new RecordRange(day,day.AddDays(1).AddSeconds(-1));
                foreach(var ext in new[]{".csv",".txt"})
                {
                    string path=Path.Combine(root,"electron"+ext);
                    Task.Run(()=>RecordExport.Write(db,range,path,false,CancellationToken.None)).GetAwaiter().GetResult();
                    Assert(File.ReadAllText(path).Contains(actual),"grid/export disagree");
                }
                Assert(actual==expected && db.Read(day).Count(r=>r.Action==expected)==1 &&
                    top.Program=="Electron" && top.Ticks>0 && report.Contains(expected),
                    "Electron identity mismatch. Grid="+actual+", ranking="+top.Program);
            }
        }
        static void TestBrowserTabs(string channel,string root)
        {
            var token=Guid.NewGuid().ToString("N");
            var file=Path.Combine(root,channel+"-"+token+".sqlite");
            var day=DateTime.Today;
            var start=new ProcessStartInfo("node.exe","tests/tabs.e2e.js "+channel) {
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,
                RedirectStandardError=true,RedirectStandardInput=true };
            using(var p=Process.Start(start))
            {
                var errors=p.StandardError.ReadToEndAsync();
                try
                {
                    int pid=0;
                    var ready=p.StandardOutput.ReadLineAsync();
                    Assert(ready.Wait(18000) && Int32.TryParse(ready.Result,out pid),channel+" launch failed");
                    var target=Desktop.Visible().Single(t=>t.Pid==pid && t.BrowserKey==channel);
                    string expectedName=channel=="msedge"?"Microsoft Edge":"Google Chrome";
                    Assert(target.Name==expectedName,channel+" display name: "+target.Name);
                    string prefix=expectedName+Usage.Separator;
                    string[] expected={Usage.Prefix+prefix+"one.test",prefix+"切换网页  ·  one.test",
                        prefix+"切换网页  ·  two.test",prefix+"切换网页  ·  three.test",Usage.Prefix+prefix+"one.test"};
                    using(var db=new Store(file))
                    using(var form=new Timeline(db,LaunchMode.Fixture,target) { Opacity=0,ShowInTaskbar=false })
                    {
                        Exception failure=null;
                        form.Shown+=async delegate {
                            try
                            {
                                var grid=form.Controls.OfType<DataGridView>().Single();
                                var button=form.Controls.OfType<Button>().Single(b=>b.Text=="开始记录");
                                Func<string,Task> step=async command=>{
                                    if(!target.IsForeground()) await FocusTestWindow(target);
                                    p.StandardInput.WriteLine(command);
                                    Assert(await p.StandardOutput.ReadLineAsync()==command,channel+" "+command);
                                };
                                Func<int,Task> check=index=>WaitForStep(()=>grid.RowCount==index+1 &&
                                    expected[index].Equals(grid.Rows[0].Cells[1].Value),channel+" "+expected[index]);
                                await FocusTestWindow(target);
                                button.PerformClick();
                                await check(0);
                                await step("details");
                                await Task.Delay(850);
                                Assert(grid.RowCount==1 && db.Read(day).Count==1,"no reload, query or same-site history events");
                                await step("same"); await check(1);
                                await step("other"); await check(2);
                                await step("navigate"); await check(3);
                                button.PerformClick();
                                await step("paused");
                                await Task.Delay(900);
                                Assert(grid.RowCount==4 && db.Read(day).Count==4,"pause blocks browser changes");
                                await step("first");
                                Assert(target.IsForeground(),channel+" lost foreground before resume");
                                button.PerformClick();
                                await check(4);
                                button.PerformClick();
                                for(int i=0;i<expected.Length;i++)
                                    Assert(expected[i].Equals(grid.Rows[expected.Length-1-i].Cells[1].Value),"grid order");
                            }
                            catch(Exception ex)
                            {
                                bool foreground=target.IsForeground();
                                var page=foreground?new AddressBar.Reader(target).Read():null;
                                failure=new Exception(channel+" foreground="+foreground+", tab visible="+
                                    (page!=null && page.TabId!=null)+", rows="+db.Read(day).Count,ex);
                            }
                            finally { form.TestTrayClick("退出"); }
                        };
                        Application.Run(form);
                        if(failure!=null) throw failure;
                    }
                    // Reopen the store to verify persistence independently of the live UI.
                    using(var db=new Store(file))
                    {
                        Assert(db.Read(day).Select(x=>x.Action).Reverse().SequenceEqual(expected),"stored tab events");
                        var top=new Usage(db).Top(DateTime.UtcNow).Single();
                        Assert(top.Program==target.Name && top.Domain=="one.test" && top.DomainTicks>0 &&
                            top.DomainTicks<top.Ticks,"program and site durations");
                        foreach(var ext in new[]{".csv",".txt"})
                        {
                            var path=Path.Combine(root,channel+ext);
                            var range=new RecordRange(day,day.AddDays(1).AddSeconds(-1));
                            long n=Task.Run(()=>RecordExport.Write(db,range,path,false,CancellationToken.None)).GetAwaiter().GetResult();
                            var rows=File.ReadAllLines(path);
                            Assert(n==expected.Length && rows.Length==n+1 && expected.Select((value,i)=>
                                rows[i+1].EndsWith(ext==".csv"?",\""+value+"\"":"\t"+value)).All(ok=>ok),"export "+ext);
                        }
                    }
                }
                finally
                {
                    p.StandardInput.Close();
                    if(!p.WaitForExit(6000)) { p.Kill(); p.WaitForExit(); }
                    File.WriteAllText(Path.Combine(root,channel+".log"),errors.Result);
                }
                Assert(p.ExitCode==0,channel+" test driver failed");
            }
        }
        static void Assert(bool ok,string name)
        {
            if(!ok) throw new Exception(name);
        }
        static string reportFile;
        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr obj);
        static void TestAlpha(Bitmap art)
        {
            IntPtr bits;
            var surface=Pet.Surface(art,out bits);
            try
            {
                int clear=0,solid=0,partial=0;
                for(int i=0;i<art.Width*art.Height;i++)
                {
                    int argb=Marshal.ReadInt32(bits,4*i);
                    int a=(argb>>24)&255;
                    if(a==0) { Assert(argb==0,"no white under transparent pixels"); clear++; }
                    else if(a==255) solid++;
                    else partial++;
                }
                Assert(clear>art.Width*art.Height/5 && solid>1000 && partial>100,"transparent Windows surface");
            }
            finally { DeleteObject(surface); }
        }
        static void TestUsage(string root)
        {
            var midnight=new DateTime(2026,11,12,0,0,0,DateTimeKind.Local).ToUniversalTime();
            var start=midnight.AddHours(9);
            var path=Path.Combine(root,"usage.sqlite");
            using(var db=new Store(path))
            {
                var meter=new Usage(db);
                Action<DateTime,string> change=(t,name)=>{
                    meter.Stop(t);
                    long id=db.Add(t,Usage.Prefix+name,true);
                    meter.Begin(id,t,name);
                    if(name=="Google Chrome")
                    {
                        var site=t==start.AddMinutes(45) ? "first.test" : "docs.example.org";
                        var winner=t==start.AddMinutes(45) ? null : "first.test";
                        Assert(Array.Find(meter.Top(t.AddSeconds(1)),x=>x.Program==name).Domain==winner,"unknown site adds no time");
                        Assert(db.AppendDomain(id,t,Usage.Prefix+name,site),"save site");
                        meter.DomainSaved(id,site);
                        Assert(Array.Find(meter.Top(t.AddSeconds(2)),x=>x.Program==name).Domain=="first.test","longest over latest");
                    }
                };
                change(midnight.AddMinutes(-10),"Other");
                Assert(meter.Top(midnight.AddMinutes(2))[0].Ticks==TimeSpan.FromMinutes(2).Ticks,"live midnight");
                meter.Stop(midnight.AddMinutes(3));
                change(start,"ChatGPT");
                db.Add(start.AddMinutes(4),"打开窗口  ·  Test");
                change(start.AddMinutes(45),"Google Chrome");
                change(start.AddMinutes(86),"ChatGPT");
                meter.Stop(start.AddMinutes(185));
                change(start.AddMinutes(205),"Google Chrome");
                change(start.AddMinutes(240),"Visual Studio Code");
                var top=meter.Top(start.AddMinutes(276).AddSeconds(9));
                Assert(top.Length==3 && top[0].Program=="ChatGPT" && top[0].Ticks==TimeSpan.FromMinutes(144).Ticks &&
                    top[1].Program=="Google Chrome" && top[1].Ticks==TimeSpan.FromMinutes(76).Ticks &&
                    top[1].Domain=="first.test" && top[1].DomainTicks==TimeSpan.FromMinutes(41).Ticks && top[0].Domain==null &&
                    top[2].Program=="Visual Studio Code" && Ranking.Duration(top[2].Ticks)=="36分 09秒","top three");
                using(var art=Ranking.Render(2,top,"记录中",new Point(215,Ranking.Height(top)),Point.Empty,false,true))
                {
                    TestAlpha(art);
                    art.Save(Path.Combine(root,"pet.png"),ImageFormat.Png);
                }
                using(var art=Ranking.Render(2,null,"",Point.Empty,Point.Empty,false,false))
                {
                    TestAlpha(art);
                    art.Save(Path.Combine(root,"idle.png"),ImageFormat.Png);
                }
                meter.Stop(start.AddMinutes(277));
                Assert(meter.Top(start.AddMinutes(320))[2].Ticks==TimeSpan.FromMinutes(37).Ticks,"paused");
                Assert(db.Durations(midnight.ToLocalTime())["Other"]==TimeSpan.FromMinutes(3).Ticks,"closed midnight");
            }
            using(var db=new Store(path))
            {
                var day=midnight.ToLocalTime();
                var meter=new Usage(db);
                Assert(meter.Top(start.AddHours(9))[0].Ticks==TimeSpan.FromMinutes(144).Ticks &&
                    meter.Top(start.AddHours(9))[1].Domain=="first.test","restart retains longest site");
                db.Delete(day); meter.Deleted(day);
                Assert(meter.Top(start.AddHours(9)).Length==0,"clear ranking and overnight");
                db.Add(start,Usage.Prefix+"Old");
                db.Add(start.AddMinutes(8),Usage.Prefix+"Older");
                db.Add(start.AddMinutes(13),"锁定电脑");
                db.Add(start.AddMinutes(42),"解锁电脑");
                db.Add(start.AddMinutes(80),Usage.Prefix+"Unfinished");
                var rows=db.Durations(day);
                Assert(rows.Count==2 && rows["Old"]==TimeSpan.FromMinutes(8).Ticks && rows["Older"]==TimeSpan.FromMinutes(5).Ticks,"legacy focus");
            }
        }
        static void TestSites(string root)
        {
            var day=new DateTime(2026,11,12,0,0,0,DateTimeKind.Local);
            var zero=day.ToUniversalTime();
            string path=Path.Combine(root,"sites.sqlite");
            using(var db=new Store(path))
            {
                var meter=new Usage(db);
                Func<string,int,string,long> begin=(app,minute,host)=>{
                    var at=zero.AddMinutes(minute);
                    meter.Stop(at);
                    long id=db.Add(at,Usage.Prefix+app,true);
                    meter.Begin(id,at,app);
                    if(host!=null)
                    {
                        Assert(db.AppendDomain(id,at,Usage.Prefix+app,host),"site attach");
                        meter.DomainSaved(id,host);
                    }
                    return id;
                };
                var row=begin("Edge",-30,"yesterday.test");
                meter.SiteChanged(row,zero.AddMinutes(-2),"mail.test");
                meter.SiteChanged(row,zero.AddMinutes(4),"docs.test");
                meter.SiteChanged(row,zero.AddMinutes(10),"");
                var site=meter.Top(zero.AddMinutes(18))[0];
                Assert(site.Ticks==TimeSpan.FromMinutes(18).Ticks && site.Domain=="docs.test" &&
                    site.DomainTicks==TimeSpan.FromMinutes(6).Ticks,"split midnight and unknown time");
                begin("Chrome",20,"mail.test");
                var edge=begin("Edge",40,"MAIL.test");
                meter.SiteChanged(row,zero.AddMinutes(41),"stale.test");
                site=Array.Find(meter.Top(zero.AddMinutes(45)),x=>x.Program=="Edge");
                Assert(site.Domain=="mail.test" && site.DomainTicks==TimeSpan.FromMinutes(9).Ticks,"live revisit overtakes");
                var live=zero.AddMinutes(45);
                var report=meter.ForRange(day,day,live);
                var again=meter.Top(live);
                Assert(report.Length==again.Length && report.Zip(again,(a,b)=>a.Program==b.Program &&
                    a.Ticks==b.Ticks && a.Domain==b.Domain && a.DomainTicks==b.DomainTicks).All(equal=>equal) &&
                    again[0].DomainTicks==site.DomainTicks,"live ranking agrees with report without updating cache");
                meter.SiteChanged(edge,zero.AddMinutes(46),"docs.test");
                meter.SiteChanged(edge,zero.AddMinutes(44),"stale.test");
                meter.Stop(zero.AddMinutes(47));
            }
            using(var db=new Store(path))
            {
                var meter=new Usage(db);
                var top=meter.Top(zero.AddHours(3));
                Assert(top[0].Program=="Edge" && top[0].DomainTicks==TimeSpan.FromMinutes(10).Ticks &&
                    top[1].Program=="Chrome" && top[1].DomainTicks==TimeSpan.FromMinutes(20).Ticks,"browser isolation and persistence");
                db.Delete(day);
                meter.Deleted(day);
                Assert(meter.Top(zero.AddHours(3)).Length==0,"deleted day has no domain times");
            }
        }
        static void TestRange()
        {
            var start=new DateTime(2026,10,3,23,59,58,DateTimeKind.Local);
            var last=start.AddSeconds(2);
            var range=new RecordRange(start.AddMilliseconds(432),last.AddMilliseconds(876));
            Assert(range.StartUtc==start.ToUniversalTime() && range.EndUtc==last.AddSeconds(1).ToUniversalTime(),
                "local range includes full first and last seconds");
            var second=new RecordRange(last,last);
            Assert(second.EndUtc-second.StartUtc==TimeSpan.FromSeconds(1),"one second range");
            bool rejected=false;
            try { new RecordRange(last,start); } catch(ArgumentException) { rejected=true; }
            Assert(rejected,"reject reverse range");
        }
        static async Task TestExport(string root)
        {
            var midnight=new DateTime(2026,10,4,0,0,0,DateTimeKind.Local);
            var range=new RecordRange(midnight.AddSeconds(-1),midnight);
            var csv=Path.Combine(root,"export.csv");
            var txt=Path.Combine(root,"export.txt");
            var none=CancellationToken.None;
            using(var db=new Store(Path.Combine(root,"export.sqlite")))
            {
                db.Add(midnight.AddSeconds(-1).AddTicks(-1),"before");
                db.Add(midnight.AddSeconds(-1),"中文,引号\"示例\"");
                db.Add(midnight.AddMilliseconds(999).AddTicks(9999),"=1+2");
                db.Add(midnight.AddSeconds(1),"after");
                db.Add(midnight,"切到  ·  Codex");
                db.Add(midnight,"带有\r\n换行");
                const RecordLevel level=RecordLevel.Control;
                db.Add(midnight,"One  ·  点击「保存」",level:level);
                Assert(db.Count(range)==4 && db.OldestDay()==midnight.AddDays(-1),"export bounds");
                Assert(await RecordExport.Write(db,range,csv,false,none)==4,"CSV row count");
                db.Delete(midnight,level);
                Assert(db.Count(range,level)==0 && db.Count(range)==4,"delete controls only");
                var bytes=File.ReadAllBytes(csv);
                Assert(bytes[0]==239 && bytes[1]==187 && bytes[2]==191,"UTF-8 BOM");
                var data=File.ReadAllText(csv);
                Assert(data.StartsWith("时间,操作\r\n2026-10-03 23:59:59.000,\"中文,引号\"\"示例\"\"\"") &&
                    data.Contains("\"带有\r\n换行\"") && data.EndsWith("2026-10-04 00:00:00.999,\"'=1+2\"\r\n")
                    && !data.Contains("before") && !data.Contains("after"),"CSV time, escaping and formula handling");
                using(var dialog=new ExportDialog(db,midnight) { Opacity=0 })
                using(var art=new Bitmap(dialog.Width,dialog.Height))
                {
                    dialog.Show();
                    dialog.Update();
                    var panel=(Panel)dialog.Controls[0];
                    var times=panel.Controls.OfType<DateTimePicker>().ToArray();
                    var all=panel.Controls.OfType<Button>().Single(b=>b.Text=="全部");
                    Assert(times.Length==2 && times[0].Value==midnight && times[1].Value==midnight.AddDays(1).AddSeconds(-1),
                        "selected full day");
                    all.PerformClick();
                    Assert(times[0].Value==midnight.AddDays(-1),"all preset");
                    times[1].Value=midnight.AddDays(-2);
                    Assert(!((Button)dialog.AcceptButton).Enabled,"invalid range disabled");
                    times[0].Value=midnight.AddSeconds(-1);
                    times[1].Value=midnight;
                    Assert(((Button)dialog.AcceptButton).Enabled,"custom range enabled");
                    dialog.DrawToBitmap(art,new Rectangle(0,0,art.Width,art.Height));
                    art.Save(Path.Combine(root,"export-preview.png"),ImageFormat.Png);
                    dialog.Close();
                }
                for(int i=0;i<1025;i++) db.Add(midnight,"event "+i);
                var source=new CancellationTokenSource();
                bool canceled=false;
                try { await RecordExport.Write(db,range,csv,true,source.Token,n=>source.Cancel()); }
                catch(OperationCanceledException) { canceled=true; }
                source.Dispose();
                Assert(canceled && File.ReadAllText(csv)==data && Directory.GetFiles(root,".SecondMe-*.tmp").Length==0,
                    "cancel preserves existing file");
                long size=await RecordExport.Write(db,range,txt,false,none,n=>{if(n==1024)db.Add(midnight,"late");});
                var lines=File.ReadAllLines(txt);
                Assert(size==1029 && lines.Length==1030 && lines[3].EndsWith("带有  换行") &&
                    lines[4].EndsWith("event 0") && lines[1028].EndsWith("event 1024") &&
                    lines[1029].EndsWith("=1+2"),"same-time pagination and live insert");
                Assert(await RecordExport.Write(db,new RecordRange(midnight.AddDays(1),midnight.AddDays(2)),csv,true,none)==0 &&
                    File.ReadAllText(csv)==data,"no rows preserves file");
            }
        }
        public static int Run(string report)
        {
            reportFile=report;
            try
            {
                var channel=Environment.GetEnvironmentVariable("SECONDME_TAB_TEST");
                if(channel=="electron")
                {
                    TestElectron(Path.GetDirectoryName(report));
                    File.WriteAllText(report,"PASS Electron development window as Electron, foreground, grid, SQLite reopen, duration, report, CSV/TXT");
                    return 0;
                }
                if(channel=="msedge" || channel=="chrome")
                {
                    TestBrowserTabs(channel,Path.GetDirectoryName(report));
                    File.WriteAllText(report,"PASS "+channel+" no extension: foreground, same-domain and cross-domain tabs, navigation, pause/resume, grid, SQLite reopen, site ranking, CSV/TXT");
                    return 0;
                }
                TestUsage(Path.GetDirectoryName(report));
                TestRange();
                TestSites(Path.GetDirectoryName(report));
                TestBoot(Path.GetDirectoryName(report));
                TestFiles(Path.GetDirectoryName(report));
                TestProgramNames();
                TestBrowsers();
                CheckBrowserTransitions();
                string file=Path.Combine(Path.GetDirectoryName(report),Guid.NewGuid().ToString("N")+".sqlite");
                var day=new DateTime(2026,10,2);
                using(var db=new Store(file))
                {
                    db.Add(day,"第一次");
                    db.Add(day,"再一次");
                    db.Add(day.AddMilliseconds(-1),"前一天");
                    db.Add(day.AddDays(1),"下一天");
                    db.Add(day.AddMinutes(3),"Google · 开发者的 'UI' 测试");
                    db.Add(day,"App  ·  点击「按钮」",level:RecordLevel.Control);
                }
                using(var db=new Store(file))
                {
                    var rows=db.Read(day);
                    Assert(rows.Count==3 && rows[0].Action.Contains("'UI'") && rows[1].Action=="再一次","order");
                    db.Delete(day);
                    Assert(db.Read(day,RecordLevel.Control).Count==1,"process delete preserves controls");
                    db.Delete(day,RecordLevel.Control);
                    Assert(db.Read(day).Count==0 && db.Read(day.AddDays(-1)).Count==1 && db.Read(day.AddDays(1)).Count==1,"delete");
                    Integration(db);
                }
                File.WriteAllText(report,"PASS encrypted model settings, local HTTP connection test, program durations, selected preview, custom multi-day ranges, cross-midnight usage and website aggregation, model response, authentication failure and cancellation, automatic boot import, deduplication and deletion, export dialog, custom range, CSV/TXT, cancel, live paging, Codex / SecondMe / Codex, folder dialog and repeated activation deduplication, continuous duration, unselectable pet, daily top three, pause/restart, midnight, NTFS, SQLite, deletion, WinEvent delivery, process timeline, archived controls excluded, software name and executable fallback, 144 browser state pairs, browser page switching, pause/resume");
                return 0;
            }
            catch(Exception e) { File.WriteAllText(report,e.ToString()); return 1; }
        }
    }
}
