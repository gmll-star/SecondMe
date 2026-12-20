using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SecondMe
{
    // Only visible top-level windows on this interactive desktop. Never read window text.
    sealed class Desktop : IDisposable
    {
        delegate void Callback(IntPtr hook, uint type, IntPtr hwnd, int obj, int child, uint thread, uint tick);
        delegate bool Enumerate(IntPtr h, IntPtr state);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,Callback cb,uint process,uint thread,uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr h);
        [DllImport("user32.dll")] static extern bool EnumWindows(Enumerate cb,IntPtr state);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,uint what);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,uint flag);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int key,out int value,int length);
        const uint Foreground=3, Minimize=16, Restore=17, Destroy=0x8001, Show=0x8002;
        readonly Callback callback;
        readonly List<IntPtr> hooks=new List<IntPtr>();
        readonly Dictionary<IntPtr,Target> windows=new Dictionary<IntPtr,Target>();
        readonly Action<DateTime,string> emit;
        readonly Action<DateTime,Target> switched;
        readonly Action<DateTime> left;
        readonly Target fixture;
        readonly IntPtr timeline;
        static readonly int self=Process.GetCurrentProcess().Id;
        IntPtr active;
        Target focused;
        public sealed class Target
        {
            public int Pid;
            public IntPtr Handle;
            public string Name;
            public string BrowserKey;
            public bool IsForeground() { return GetForegroundWindow()==Handle && Owner(Handle)==Pid; }
        }
        internal static IntPtr RootWindow(IntPtr h) { return GetAncestor(h,2); }
        public static int Owner(IntPtr h) { int pid; GetWindowThreadProcessId(h,out pid); return pid; }
        internal static string DisplayName(string processName,string description,string product)
        {
            if(!String.IsNullOrWhiteSpace(description)) return description.Trim();
            if(!String.IsNullOrWhiteSpace(product)) return product.Trim();
            return processName;
        }
        static string ReadDisplayName(Process process,string processName)
        {
            // FileDescription identifies individual apps within a suite (e.g. Explorer).
            try
            {
                var module=process.MainModule;
                if(module!=null)
                {
                    var info=module.FileVersionInfo;
                    return DisplayName(processName,info.FileDescription,info.ProductName);
                }
            }
            catch(System.ComponentModel.Win32Exception) {}
            catch(InvalidOperationException) {}
            catch(System.IO.IOException) {}
            catch(UnauthorizedAccessException) {}
            catch(NotSupportedException) {}
            return processName;
        }
        internal static Target Inspect(IntPtr h,IntPtr timeline)
        {
            if(h==IntPtr.Zero || !IsWindowVisible(h) || RootWindow(h)!=h || h==GetShellWindow()) return null;
            int pid=Owner(h);
            // Only our timeline is an application window. Ignore the pet, tray and helper windows.
            if(pid<=0 || (pid==self && h!=timeline)) return null;
            if(pid!=self && (GetWindow(h,4)!=IntPtr.Zero || (GetWindowLong(h,-20)&0x80)!=0)) return null;
            int cloaked;
            if(DwmGetWindowAttribute(h,14,out cloaked,4)==0 && cloaked!=0) return null;
            try
            {
                using(var p=Process.GetProcessById(pid))
                {
                    string processName=p.ProcessName;
                    return new Target { Pid=pid, Handle=h, Name=ReadDisplayName(p,processName),
                        BrowserKey=BrowserIdentity.Key(processName) };
                }
            }
            catch(ArgumentException) { return null; }
            catch(InvalidOperationException) { return null; }
            catch(System.ComponentModel.Win32Exception) { return null; }
        }
        public static List<Target> Visible(IntPtr timeline=default(IntPtr))
        {
            var list=new List<Target>();
            EnumWindows((h,state)=> { var t=Inspect(h,timeline); if(t!=null)list.Add(t); return true; },IntPtr.Zero);
            return list;
        }
        public Desktop(Action<DateTime,string> emit,Target fixture=null,Action<DateTime,Target> switched=null,Action<DateTime> left=null,IntPtr timeline=default(IntPtr))
        {
            this.emit=emit;
            this.switched=switched;
            this.left=left;
            this.fixture=fixture;
            this.timeline=timeline;
            callback=OnEvent;
            if(fixture!=null) windows[fixture.Handle]=fixture;
            else
            {
                foreach(var t in Visible(timeline)) windows[t.Handle]=t;
                active=GetForegroundWindow();
            }
            Listen(Foreground,Foreground);
            Listen(Destroy,Show);
            Listen(Minimize,Restore);
        }
        public void Sample(DateTime at)
        {
            active=GetForegroundWindow();
            if(fixture!=null && !fixture.IsForeground()) return;
            focused=Inspect(active,timeline);
            if(focused!=null && switched!=null) switched(at,focused);
            else if(focused==null && left!=null) left(at);
        }
        void Listen(uint first,uint last)
        {
            var h=SetWinEventHook(first,last,IntPtr.Zero,callback,fixture==null?0:(uint)fixture.Pid,0,0);
            if(h==IntPtr.Zero) { Dispose(); throw new InvalidOperationException("无法订阅窗口事件"); }
            hooks.Add(h);
        }
        void OnEvent(IntPtr hook,uint kind,IntPtr hwnd,int obj,int child,uint thread,uint tick)
        {
            if(fixture!=null && fixture.Handle!=hwnd && fixture.Pid!=self) return;
            if(hwnd==IntPtr.Zero || obj!=0 || child!=0 || hooks.Count==0) return;
            DateTime at=DateTime.UtcNow.AddMilliseconds(-unchecked((uint)Environment.TickCount-tick));
            Target t;
            windows.TryGetValue(hwnd,out t);
            if(kind==Destroy)
            {
                if(t!=null) { windows.Remove(hwnd); emit(at,"关闭窗口  ·  "+t.Name); }
                if(active==hwnd) active=IntPtr.Zero;
                if(focused!=null && focused.Handle==hwnd)
                {
                    // Closing one main window can activate a sibling before its foreground event arrives.
                    var next=Inspect(GetForegroundWindow(),timeline);
                    if(next==null || next.Handle==hwnd || next.Name!=focused.Name)
                    {
                        focused=null;
                        if(left!=null) left(at);
                    }
                }
                return;
            }
            if(kind==Foreground && active==hwnd) return;
            if(kind==Foreground) active=hwnd;
            if(t==null || t.Pid!=Owner(hwnd))
            {
                t=Inspect(hwnd,timeline);
                if(t==null)
                {
                    if(kind==Foreground)
                    {
                        // An owned dialog changes the foreground HWND, not the application.
                        int pid=Owner(hwnd);
                        if(focused!=null && (pid==0 || pid==focused.Pid || GetAncestor(hwnd,3)==focused.Handle)) return;
                        focused=null;
                        if(left!=null) left(at);
                    }
                    return;
                }
                windows[hwnd]=t;
                emit(at,"打开窗口  ·  "+t.Name);
            }
            if(kind==Foreground)
            {
                focused=t;
                if(switched!=null) switched(at,t);
                else emit(at,Usage.Prefix+t.Name);
            }
            if(kind==Minimize) emit(at,"最小化  ·  "+t.Name);
            if(kind==Restore) emit(at,"还原窗口  ·  "+t.Name);
        }
        public void Dispose()
        {
            foreach(var h in hooks) UnhookWinEvent(h);
            hooks.Clear();
        }
    }
}
