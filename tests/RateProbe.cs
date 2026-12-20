using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SecondMe
{
    // Separate entry point, built only by tests/rates.ps1, always with a scratch store.
    static class RateProbe
    {
        static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
        static readonly DateTime Day=DateTime.Today;
        static Store db;
        static Timeline ui;
        static Stopwatch clock;
        static readonly List<double> written=new List<double>();

        static void Require(bool ok,string reason)
        {
            if(!ok) throw new InvalidOperationException(reason);
        }
        static string[] Rows(long cursor)
        {
            return db.Read(Day,DateTime.Today).Where(e=>e.Id>cursor).OrderBy(e=>e.Id).Select(e=>e.Action).ToArray();
        }
        static double Now { get { return clock.Elapsed.TotalMilliseconds; } }
        static void Pace(int index,int hz)
        {
            if(hz==0) return;
            double target=1000.0*index/hz;
            while(Now<target)
            {
                if(target-Now>18) Thread.Sleep(1);
                else Thread.Yield();
            }
        }
        static async Task Settle(int count)
        {
            for(int i=0;i<200 && written.Count<count;i++) await Task.Delay(25);
            await Task.Delay(200);
        }
        static void Report(string mode,int hz,string[] expected,string[] actual,double[] sent,int warnings)
        {
            int n=sent.Length;
            double elapsed=sent[n-1]-sent[0];
            var pending=expected.GroupBy(x=>x).ToDictionary(g=>g.Key,g=>g.Count());
            int matched=0;
            foreach(string action in actual)
            {
                int left;
                if(pending.TryGetValue(action,out left) && left>0) { pending[action]--; matched++; }
            }
            bool exact=actual.SequenceEqual(expected);
            if(mode=="msedge" || mode=="chrome")
            {
                bool ordered=actual.SequenceEqual(expected.Where(actual.Contains));
                Console.WriteLine("{0} target={1} actualHz={2:F1} sent={3} matched={4} extra={5} orderedSubset={6} focusWarnings={7}",
                    mode,hz,1000*(n-1)/elapsed,n,matched,actual.Length-matched,ordered,warnings);
                return;
            }
            double[] lag=exact && written.Count==n ? written.Select((t,i)=>t-sent[i]).OrderBy(t=>t).ToArray() : null;
            double drain=written.Count>0?Math.Max(0,written.Last()-sent.Last()):0;
            Console.WriteLine("{0} target={1} actualHz={2:F1} sent={3} matched={4} extra={5} ordered={6} p95ms={7} drainMs={8:F1} warnings={9}",
                mode,hz,1000*(n-1)/elapsed,n,matched,actual.Length-matched,exact,
                lag==null?"-":lag[(int)Math.Ceiling(.95*n)-1].ToString("F1"),drain,warnings);
        }
        static async Task Files()
        {
            var record=(Action<DateTime,string>)Delegate.CreateDelegate(typeof(Action<DateTime,string>),ui,"Record");
            var rates=Environment.GetEnvironmentVariable("SECONDME_PROBE_FILE_RATES")??"20,100,150,200,250,300,500,1000,0";
            int seconds=Int32.Parse(Environment.GetEnvironmentVariable("SECONDME_PROBE_FILE_SECONDS")??"0");
            foreach(int hz in rates.Split(',').Select(Int32.Parse))
            {
                Require(hz>=0 && hz<=2000 && seconds>=0 && seconds<=60,"Invalid file probe parameters");
                int n=hz==0?2000:seconds>0?hz*seconds:Math.Min(1000,(hz>=150 && hz<=300?4:2)*hz);
                Require(n>1 && n<=20000,"Use 2 to 20000 operations per run");
                var dir=Directory.CreateDirectory(Path.Combine(Root,"files-"+hz)).FullName;
                string[] paths=Enumerable.Range(0,n+1).Select(i=>Path.Combine(dir,"file-"+i+".md")).ToArray();
                File.WriteAllText(paths[0],"rate test");
                string[] expected=Enumerable.Range(0,n).Select(i=>"重命名文件  ·  "+paths[i]+"  →  "+Path.GetFileName(paths[i+1])).ToArray();
                double[] sent=new double[n];
                long cursor=db.LastId();
                int warnings=0;
                written.Clear();
                using(var watcher=new FileActivity(new[]{dir},(at,msg)=>ui.BeginInvoke(new Action(()=>{
                    record(at,msg);
                    written.Add(Now);
                })),msg=>Interlocked.Increment(ref warnings)))
                {
                    await Task.Run(()=>{
                        clock=Stopwatch.StartNew();
                        for(int i=0;i<n;i++)
                        {
                            Pace(i,hz);
                            sent[i]=Now;
                            File.Move(paths[i],paths[i+1]);
                        }
                    });
                    await Settle(n);
                }
                Report("rename",hz,expected,Rows(cursor),sent,warnings);
            }
        }

        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,IntPtr pid);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint from,uint to,bool attach);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        static async Task Focus(Desktop.Target target)
        {
            await Task.Delay(250);
            if(!target.IsForeground())
            {
                var el=System.Windows.Automation.AutomationElement.FromHandle(target.Handle);
                var control=el.FindFirst(System.Windows.Automation.TreeScope.Descendants,
                    new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty,
                        target.BrowserKey==null?System.Windows.Automation.ControlType.Button:System.Windows.Automation.ControlType.TabItem));
                if(control!=null && control.Current.IsKeyboardFocusable) control.SetFocus();
                await Task.Delay(250);
            }
            for(int i=0;i<4 && !target.IsForeground();i++)
            {
                uint current=GetCurrentThreadId();
                uint front=GetWindowThreadProcessId(Desktop.GetForegroundWindow(),IntPtr.Zero);
                bool attached=AttachThreadInput(current,front,true);
                try { SetForegroundWindow(target.Handle); }
                finally { if(attached) AttachThreadInput(current,front,false); }
                await Task.Delay(150);
            }
            Require(target.IsForeground(),"Target lost foreground. Retry on an idle desktop.");
        }
        static async Task Windows()
        {
            var helpers=new List<Process>();
            var targets=new List<Desktop.Target>();
            try
            {
                foreach(string name in new[]{"RateLeft","RateRight"})
                {
                    string exe=Path.Combine(Root,name+".exe");
                    File.Copy(Application.ExecutablePath,exe);
                    var process=Process.Start(new ProcessStartInfo(exe,"helper"){UseShellExecute=false,CreateNoWindow=true});
                    helpers.Add(process);
                    for(int i=0;i<50 && process.MainWindowHandle==IntPtr.Zero;i++) {await Task.Delay(100);process.Refresh();}
                    targets.Add(Desktop.Inspect(process.MainWindowHandle,IntPtr.Zero));
                }
                Require(targets.All(t=>t!=null) && targets[0].Name!=targets[1].Name,"Two distinct names required");
                clock=Stopwatch.StartNew();
                await Focus(targets[1]);
                using(var events=new Desktop((at,msg)=>{},null,(at,target)=>{
                    if(!targets.Any(t=>t.Handle==target.Handle)) return;
                    ui.TestFocus(target.Name,at);
                    written.Add(Now);
                }))
                {
                    foreach(int hz in new[]{5,20,50,100,200})
                    {
                        int n=Math.Max(12,2*hz);
                        double[] sent=new double[n];
                        var expected=Enumerable.Range(0,n).Select(i=>Usage.Prefix+targets[i%2].Name).ToArray();
                        long cursor=db.LastId();
                        written.Clear();
                        await Task.Run(()=>{
                            uint thread=GetCurrentThreadId();
                            var ids=targets.Select(t=>GetWindowThreadProcessId(t.Handle,IntPtr.Zero)).ToArray();
                            foreach(uint tid in ids) AttachThreadInput(thread,tid,true);
                            try
                            {
                                clock=Stopwatch.StartNew();
                                for(int i=0;i<n;i++)
                                {
                                    Pace(i,hz);
                                    Require(targets[1-i%2].IsForeground(),"External window took focus");
                                    sent[i]=Now;
                                    var next=targets[i%2];
                                    SetForegroundWindow(next.Handle);
                                    Require(next.IsForeground(),"Windows did not complete switch "+i);
                                }
                            }
                            finally { foreach(uint tid in ids) AttachThreadInput(thread,tid,false); }
                        });
                        await Settle(n);
                        Report("foreground",hz,expected,Rows(cursor),sent,0);
                        var stamps=db.Read(Day,DateTime.Today).Where(e=>e.Id>cursor).OrderBy(e=>e.Id).Select(e=>e.Time).ToArray();
                        var gaps=stamps.Skip(1).Select((t,i)=>(t-stamps[i]).Ticks).ToArray();
                        Console.WriteLine("  timeReversals={0} ties={1}",gaps.Count(x=>x<0),gaps.Count(x=>x==0));
                    }
                }
            }
            finally
            {
                foreach(var p in helpers)
                {
                    if(!p.HasExited) { p.CloseMainWindow(); if(!p.WaitForExit(2000)) p.Kill(); }
                    p.Dispose();
                }
            }
        }

        static async Task Tabs(string mode)
        {
            using(var driver=Process.Start(new ProcessStartInfo("node.exe","tests/rates.js "+mode){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true }))
            {
                try
                {
                    int pid=Int32.Parse(await driver.StandardOutput.ReadLineAsync());
                    var target=Desktop.Visible().Single(t=>t.Pid==pid && t.BrowserKey==mode);
                    using(var form=new Timeline(db,LaunchMode.Fixture,target){Opacity=0,ShowInTaskbar=false})
                    {
                        form.Show(ui);
                        try
                        {
                            string prefix=target.Name+Usage.Separator+"切换网页"+Usage.Separator;
                            var expected=Enumerable.Range(1,12).Select(i=>prefix+"p"+i+".test").ToArray();
                            var rates=Environment.GetEnvironmentVariable("SECONDME_PROBE_RATES")??"3,4,5,8,12,20";
                            foreach(int hz in rates.Split(',').Select(Int32.Parse))
                            {
                                driver.StandardInput.WriteLine("reset");
                                Require(await driver.StandardOutput.ReadLineAsync()=="ready","Reset failed");
                                await Focus(target);
                                long cursor=db.LastId();
                                form.TestToggle();
                                for(int j=0;j<40 && !Rows(cursor).Any(a=>a.EndsWith("p0.test"));j++) await Task.Delay(50);
                                Require(Rows(cursor).Any(a=>a.EndsWith("p0.test")),"Initial domain not visible");
                                cursor=db.LastId();
                                driver.StandardInput.WriteLine(hz);
                                var response=driver.StandardOutput.ReadLineAsync();
                                bool interrupted=false;
                                while(!response.IsCompleted)
                                {
                                    if(!target.IsForeground()) interrupted=true;
                                    await Task.Delay(30);
                                }
                                string line=await response;
                                Require(line!=null,"Driver exited");
                                var values=line.Split(' ').Select(Int64.Parse).ToArray();
                                Require(values.Length==13,"Incomplete schedule");
                                await Task.Delay(500);
                                form.TestToggle();
                                var actions=Rows(cursor);
                                int warnings=(int)values[0]+(!interrupted && target.IsForeground()?0:1);
                                Report(mode,hz,expected,actions,values.Skip(1).Select(x=>x/1000.0).ToArray(),warnings);
                                Console.WriteLine("  sequence="+String.Join(",",actions.Select(a=>a.Substring(a.LastIndexOf(Usage.Separator,StringComparison.Ordinal)+Usage.Separator.Length))));
                            }
                        }
                        finally { form.TestTrayClick("退出"); }
                    }
                }
                finally
                {
                    if(!driver.HasExited) driver.StandardInput.WriteLine("exit");
                    if(!driver.WaitForExit(5000)) driver.Kill();
                }
            }
        }

        static int MainProbe(string mode)
        {
            Exception error=null;
            using(db=new Store(Path.Combine(Root,mode+".sqlite")))
            using(ui=new Timeline(db,LaunchMode.Fixture){Opacity=0,ShowInTaskbar=false})
            {
                ui.Shown+=async delegate {
                    try
                    {
                        ui.TestToggle();
                        if(mode=="files") await Files();
                        else if(mode=="windows") await Windows();
                        else if(mode=="msedge" || mode=="chrome") await Tabs(mode);
                        else throw new ArgumentException("bad mode");
                    }
                    catch(Exception ex){error=ex;}
                    finally { ui.TestTrayClick("退出"); }
                };
                Application.Run(ui);
            }
            if(error==null) return 0;
            Console.Error.WriteLine(error);
            return 1;
        }

        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if(args[0]=="helper")
            {
                using(var form=new Form { Text="Second Me rate test",StartPosition=FormStartPosition.Manual,
                    Location=new Point(20,20),Size=new Size(230,70),FormBorderStyle=FormBorderStyle.FixedSingle })
                {
                    form.Controls.Add(new Button {Text="Testing focus",Dock=DockStyle.Fill});
                    Application.Run(form);
                }
                return 0;
            }
            return MainProbe(args[0]);
        }
    }
}
