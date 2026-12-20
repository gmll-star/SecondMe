using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace SecondMe
{
    // The native tab ID is transient and never written to the timeline.
    sealed class BrowserPage
    {
        public string TabId,Site;
    }

    sealed class BrowserCapture
    {
        readonly Action<Entry,string> append;
        readonly Action<DateTime,bool,string> changed;
        Entry active;
        Desktop.Target window;
        public long RowId { get { return active.Id; } }
        public string Program { get { return window.Name; } }
        BrowserPage previous;
        int busy,watchId;

        public BrowserCapture(Action<Entry,string> append,Action<DateTime,bool,string> changed)
        {
            this.append=append;
            this.changed=changed;
        }
        public void EndFocus() { active=null; window=null; previous=null; }
        public void Begin(Entry row,Desktop.Target target)
        {
            EndFocus();
            if(row==null || !AddressBar.Supported(target.BrowserKey)) return;
            active=row;
            window=target;
            if(target.Handle!=IntPtr.Zero) Watch(row,target,++watchId);
        }
        public void SwitchWindow(Desktop.Target target,DateTime at)
        {
            if(active==null || (window.Handle==target.Handle && window.Pid==target.Pid)) return;
            window=target;
            // Stop timing the old site while the next window's address is unknown.
            watchId++;
            previous=new BrowserPage {Site=""};
            changed(at,false,"");
            if(target.Handle!=IntPtr.Zero && AddressBar.Supported(target.BrowserKey))
                Watch(active,target,watchId);
        }
        async void Watch(Entry row,Desktop.Target target,int id)
        {
            var reader=new AddressBar.Reader(target);
            int delay=35;
            while(active==row && id==watchId)
            {
                await Task.Delay(delay);
                if(active!=row || id!=watchId) return;
                delay=200;
                // An owned popup can temporarily cover the browser during this focus interval.
                if(!target.IsForeground()) continue;
                if(Interlocked.CompareExchange(ref busy,1,0)!=0) continue;
                BrowserPage page;
                try { page=await Task.Run(()=>reader.Read()); }
                finally { Interlocked.Exchange(ref busy,0); }
                if(active!=row || id!=watchId || !target.IsForeground()) continue;
                var now=DateTime.UtcNow;
                if(page!=null) Sample(row,page,now);
                else if((now-row.Time.ToUniversalTime()).TotalSeconds>1) delay=900;
            }
        }
        internal void Sample(Entry row,BrowserPage page,DateTime at)
        {
            if(active!=row || row==null) return;
            var last=previous;
            previous=page;
            if(last==null)
            {
                if(!String.IsNullOrEmpty(page.Site))
                {
                    if((at-row.Time.ToUniversalTime()).TotalMilliseconds<=750) append(row,page.Site);
                    else changed(at,false,page.Site);
                }
                return;
            }
            bool newTab=page.TabId!=null && last.TabId!=null && page.TabId!=last.TabId;
            // A focused address bar is unreadable. Do not turn edits into visits.
            if(!newTab)
            {
                if(page.TabId==null) page.TabId=last.TabId;
                if(page.Site==null) page.Site=last.Site;
            }
            else if(page.Site==null) page.Site="";
            if(!newTab && page.Site==last.Site) return;
            // A blank/internal page ends the previous site's time without recording its URL.
            bool switched=!String.IsNullOrEmpty(page.Site) && (newTab || last.Site!=null);
            changed(at,switched,page.Site??"");
        }
    }

    static class AddressBar
    {
        public static bool Supported(string key)
        {
            return key=="chrome" || key=="msedge" || key=="chromium" || key=="brave";
        }
        internal static string Host(string value)
        {
            if(String.IsNullOrWhiteSpace(value) || value.Length>8192 || value.Contains("\\")) return null;
            foreach(char ch in value) if(Char.IsControl(ch)||Char.IsWhiteSpace(ch)) return null;
            bool scheme=value.IndexOf("://",StringComparison.Ordinal)>=0;
            Uri url;
            if(!Uri.TryCreate(scheme?value:"https://"+value,UriKind.Absolute,out url)
                || (url.Scheme!="https" && url.Scheme!="http") || url.UserInfo.Length>0) return null;
            string host=url.IdnHost.TrimEnd('.').ToLowerInvariant();
            if(host.Length<1 || host.Length>253 || host.Contains("%")) return null;
            var type=Uri.CheckHostName(host);
            if(type==UriHostNameType.IPv6) return "["+host.Trim('[',']')+"]";
            if(type==UriHostNameType.IPv4) return host;
            return type==UriHostNameType.Dns && (host.Contains(".") || host=="localhost") ? host:null;
        }
        internal static bool Private(string text)
        {
            if(String.IsNullOrWhiteSpace(text)) return true;
            foreach(var marker in new string[]{"incognito","private","guest","隐身","隐私","无痕","無痕","訪客","访客","私密","隱私","隐秘","隱身"})
                if(text.IndexOf(marker,StringComparison.OrdinalIgnoreCase)>=0) return true;
            return false;
        }

        // Walk native browser chrome only. Never descend into documents or inspect page values.
        static AutomationElement Find(AutomationElement root,Func<string,bool> matches,int levels,ref int budget)
        {
            if(levels<=0 || budget<=0) return null;
            var tree=TreeWalker.ControlViewWalker;
            for(var child=tree.GetFirstChild(root);child!=null;child=tree.GetNextSibling(child))
            {
                if(--budget<0) return null;
                var type=child.Current.ControlType;
                if(type==ControlType.Document) continue;
                if(matches(child.Current.ClassName)) return child;
                if(type!=ControlType.Pane && type!=ControlType.Group && type!=ControlType.Custom) continue;
                var found=Find(child,matches,levels-1,ref budget);
                if(found!=null) return found;
            }
            return null;
        }
        internal sealed class Reader
        {
            readonly Desktop.Target target;
            AutomationElement bar,avatar,strip;
            public Reader(Desktop.Target target) { this.target=target; }
            bool Connect()
            {
                var root=AutomationElement.FromHandle(target.Handle);
                if(root.Current.ClassName!="Chrome_WidgetWin_1") return false;
                int budget=150;
                var native=Find(root,c=>c=="BrowserRootView",1,ref budget);
                if(native==null) return false;
                var toolbar=Find(native,c=>c=="ToolbarView" || c=="EdgeToolbarView",8,ref budget);
                if(toolbar==null || toolbar.Current.ControlType!=ControlType.ToolBar || toolbar.Current.IsOffscreen) return false;
                avatar=Find(toolbar,c=>c=="AvatarToolbarButton" || c=="EdgeAvatarToolbarButton",2,ref budget);
                if(avatar==null || avatar.Current.IsOffscreen || Private(avatar.Current.Name)) return false;
                var input=Find(toolbar,c=>c=="OmniboxViewViews",3,ref budget);
                if(input==null || input.Current.ProcessId!=target.Pid || input.Current.ControlType!=ControlType.Edit
                    || input.Current.IsPassword) return false;
                string label=input.Current.Name;
                if(label!="地址和搜索栏" && label!="地址和搜尋列" && label!="網址列和搜尋列"
                    && !String.Equals(label,"Address and search bar",StringComparison.OrdinalIgnoreCase)) return false;
                budget=160;
                // Chrome's TabStrip is a pane. Its TabContainer owns the selection.
                strip=Find(native,c=>c=="TabContainer" || c=="TabContainerImpl" || c=="EdgeTabStripRegionView" ||
                    c=="EdgeTabContainerImpl",10,ref budget);
                bar=input;
                return true;
            }
            string SelectedTab()
            {
                object pattern;
                if(strip==null || !strip.TryGetCurrentPattern(SelectionPattern.Pattern,out pattern)) return null;
                var tabs=((SelectionPattern)pattern).Current.GetSelection();
                if(tabs.Length!=1 || tabs[0].Current.ControlType!=ControlType.TabItem ||
                    tabs[0].Current.ProcessId!=target.Pid) return null;
                return String.Join(".",tabs[0].GetRuntimeId());
            }
            public BrowserPage Read()
            {
                try
                {
                    if(!target.IsForeground() || !Supported(target.BrowserKey)) return null;
                    if(bar==null && !Connect()) return null;
                    if(avatar.Current.IsOffscreen || Private(avatar.Current.Name) || bar.Current.IsOffscreen) return null;
                    string tab=SelectedTab(),site=null;
                    object value;
                    if(!bar.Current.HasKeyboardFocus && bar.TryGetCurrentPattern(ValuePattern.Pattern,out value) &&
                        !bar.Current.HasKeyboardFocus && target.IsForeground())
                    {
                        site=Host(((ValuePattern)value).Current.Value)??"";
                        if(bar.Current.HasKeyboardFocus) site=null;
                    }
                    if(!target.IsForeground() || (tab==null && site==null)) return null;
                    return new BrowserPage {TabId=tab,Site=site};
                }
                catch(Exception) { bar=null; return null; }
            }
        }
    }
}
