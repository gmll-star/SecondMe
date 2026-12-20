using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace SecondMe
{
    // Use the file identity supplied by NTFS, even when the old path no longer exists.
    sealed class FileActivity : IDisposable
    {
        internal sealed class Change
        {
            public int Kind;
            public long Id, Size, Written;
            public bool Folder;
            public string Path;
            public DateTime At=DateTime.UtcNow;
            public bool From { get { return Kind==2 || Kind==4; } }
        }
        readonly List<Subscription> subscriptions=new List<Subscription>();
        readonly List<Change> pending=new List<Change>();
        readonly Action<DateTime,string> emit;
        readonly Timer timer;
        bool disposed;
        static readonly StringComparer Same=StringComparer.OrdinalIgnoreCase;
        static readonly HashSet<string> ignore=new HashSet<string>(Same){
            "AppData","node_modules","__pycache__",
            "$RECYCLE.BIN","System Volume Information","Windows","ProgramData","Program Files","Program Files (x86)"
        };
        static readonly HashSet<string> temporary=new HashSet<string>(Same){
            ".tmp",".part",".crdownload",".download",".temp"
        };
        static readonly HashSet<string> documents=new HashSet<string>(Same){
            ".md",".markdown",".pdf",".txt",".doc",".docx",".xls",".xlsx",".ppt",".pptx",".csv",".rtf"
        };
        static bool Skip(string path)
        {
            var name=Path.GetFileName(path);
            return name.StartsWith(".") || name.StartsWith("~") ||
                path.Split('\\').Any(p=>ignore.Contains(p) || p.StartsWith(".",StringComparison.Ordinal)) ||
                temporary.Contains(Path.GetExtension(name));
        }
        public static string[] Normalize(IEnumerable<string> paths)
        {
            var roots=new List<string>();
            foreach(var p in paths.Where(x=>!String.IsNullOrWhiteSpace(x))
                .Select(x=>Path.GetFullPath(x.Trim()).TrimEnd('\\')+"\\").OrderBy(x=>x.Length))
            {
                if(!roots.Any(x=>p.StartsWith(x,StringComparison.OrdinalIgnoreCase))) roots.Add(p);
            }
            return roots.ToArray();
        }
        public static string[] Defaults()
        {
            var roots=new[]{
                Environment.GetEnvironmentVariable("OneDrive"),
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            };
            return Normalize(roots.Where(p=>!String.IsNullOrWhiteSpace(p) && !p.StartsWith(@"\\") && Directory.Exists(p)));
        }
        public FileActivity(IEnumerable<string> folders,Action<DateTime,string> emit,Action<string> error)
        {
            this.emit=emit;
            foreach(var path in Normalize(folders))
            {
                try { subscriptions.Add(new Subscription(path,Accept,error)); }
                catch(Exception ex) { error(path+"  "+ex.Message); }
            }
            timer=new Timer(Flush,null,500,500);
        }
        static bool SameDisk(Change a,Change b)
        {
            return Same.Equals(Path.GetPathRoot(a.Path),Path.GetPathRoot(b.Path));
        }
        void Accept(Change item)
        {
            lock(pending)
            {
                if(disposed) return;
                var other=pending.FindLast(x=>item.From!=x.From && item.Folder==x.Folder && SameDisk(item,x)
                    && item.Id!=0 && x.Id==item.Id && x.Path!=item.Path
                    && (item.At-x.At).Duration().TotalSeconds<3);
                if(other!=null)
                {
                    pending.Remove(other);
                    var src=item.From?item:other;
                    var dst=item.From?other:item;
                    bool rename=Same.Equals(Path.GetDirectoryName(src.Path),Path.GetDirectoryName(dst.Path));
                    emit(item.At,(rename?"重命名":"移动")+(item.Folder?"文件夹":"文件")+"  ·  "+src.Path+"  →  "+
                        (rename?Path.GetFileName(dst.Path):dst.Path));
                    return;
                }
                // Collapse the creation and removal of a transient file in the same batch.
                if(item.Kind==2 && item.Id!=0 && pending.RemoveAll(x=>x.Kind==1 && x.Id==item.Id && x.Path==item.Path)>0) return;
                if(pending.Count>=4096)
                {
                    pending.Clear();
                    emit(item.At,"文件变动过于密集，部分记录缺失");
                }
                pending.Add(item);
            }
        }
        void Flush(object state)
        {
            lock(pending)
            {
                if(disposed) return;
                var cutoff=DateTime.UtcNow.AddSeconds(-2);
                while(pending.Count>0 && pending[0].At<cutoff)
                {
                    var item=pending[0]; pending.RemoveAt(0);
                    // A copy followed by deletion is only a candidate, never proof of a cross-volume move.
                    if(!item.Folder && (item.Kind==1 || item.Kind==2))
                    {
                        var matches=pending.Where(x=>x.Kind==(item.Kind==1?2:1) && !x.Folder && !SameDisk(x,item)
                            && Same.Equals(Path.GetFileName(x.Path),Path.GetFileName(item.Path))
                            && (x.At-item.At).Duration().TotalSeconds<=2).Take(2).ToList();
                        if(matches.Count==1)
                        {
                            var src=item.From?item:matches[0];
                            var dst=item.From?matches[0]:item;
                            if(CrossDriveMatch(src,dst))
                            {
                                pending.Remove(matches[0]);
                                emit(src.At,"可能跨盘移动文件  ·  "+src.Path+"  →  "+dst.Path);
                                continue;
                            }
                        }
                    }
                    if(!item.Folder && documents.Contains(Path.GetExtension(item.Path)))
                        emit(item.At,(item.From?"文件移出或删除":"文件移入或新建")+"  ·  "+item.Path);
                }
            }
        }
        static bool CrossDriveMatch(Change src,Change dst)
        {
            try
            {
                var f=new FileInfo(dst.Path);
                return !File.Exists(src.Path) && f.Exists && f.Length==src.Size && src.Written>0 &&
                    src.Written==f.LastWriteTimeUtc.ToFileTimeUtc();
            }
            catch(IOException) { return false; }
            catch(UnauthorizedAccessException) { return false; }
        }
        public void Dispose()
        {
            timer.Dispose();
            lock(pending) { disposed=true; pending.Clear(); }
            foreach(var sub in subscriptions) sub.Dispose();
        }

        sealed class Subscription : IDisposable
        {
            [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
            static extern SafeFileHandle CreateFile(string path,int access,int share,IntPtr security,int mode,int flags,IntPtr template);
            [DllImport("kernel32.dll",SetLastError=true,ExactSpelling=true)]
            static extern bool ReadDirectoryChangesExW(SafeFileHandle file,IntPtr buffer,int length,bool recursive,int flags,
                IntPtr returned,IntPtr overlapped,IntPtr callback,int format);
            [DllImport("kernel32.dll",SetLastError=true)]
            static extern bool GetOverlappedResult(SafeFileHandle file,IntPtr ov,out int bytes,bool wait);
            [DllImport("kernel32.dll")] static extern bool CancelIoEx(SafeFileHandle file,IntPtr ov);
            readonly SafeFileHandle file;
            readonly string path;
            readonly Action<Change> accept;
            readonly Action<string> error;
            readonly object gate=new object();
            volatile bool stopped;
            const int Capacity=65536;
            IntPtr buffer,ov;
            public Subscription(string path,Action<Change> accept,Action<string> error)
            {
                this.path=path; this.accept=accept; this.error=error;
                file=CreateFile(path,1,7,IntPtr.Zero,3,0x42000000,IntPtr.Zero);
                if(file.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
                buffer=Marshal.AllocHGlobal(Capacity);
                ov=Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NativeOverlapped)));
                try { Request(); }
                catch { Release(); throw; }
                new Thread(Read) { IsBackground=true }.Start();
            }
            void Request()
            {
                Marshal.StructureToPtr(new NativeOverlapped(),ov,false);
                // FILE_NOTIFY_CHANGE_FILE_NAME | FILE_NOTIFY_CHANGE_DIR_NAME, extended format.
                if(!ReadDirectoryChangesExW(file,buffer,Capacity,true,3,IntPtr.Zero,ov,IntPtr.Zero,2))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            void Read()
            {
                try
                {
                    while(true)
                    {
                        int bytes;
                        if(!GetOverlappedResult(file,ov,out bytes,true))
                            throw new Win32Exception(Marshal.GetLastWin32Error());
                        if(stopped) break;
                        if(bytes==0) error(path+"  通知过多，部分文件记录缺失");
                        for(int pos=0;pos+84<=bytes;)
                        {
                            var p=IntPtr.Add(buffer,pos);
                            int next=Marshal.ReadInt32(p),kind=Marshal.ReadInt32(p,4),length=Marshal.ReadInt32(p,80);
                            if(length<0 || length>bytes-pos-84) break;
                            var relative=Marshal.PtrToStringUni(IntPtr.Add(p,84),length/2);
                            if((kind==1 || kind==2 || kind==4 || kind==5) && !Skip(relative))
                                accept(new Change { Kind=kind, Id=Marshal.ReadInt64(p,64), Size=Marshal.ReadInt64(p,48),
                                    Written=Marshal.ReadInt64(p,16), Folder=(Marshal.ReadInt32(p,56)&16)!=0,
                                    Path=path+relative });
                            if(next<84 || next>bytes-pos) break;
                            pos+=next;
                        }
                        lock(gate) { if(stopped) break; Request(); }
                    }
                }
                catch(Exception ex) { if(!stopped) error(path+"  "+ex.Message); }
                finally { lock(gate) { stopped=true; Release(); } }
            }
            void Release()
            {
                file.Dispose();
                Marshal.FreeHGlobal(ov); Marshal.FreeHGlobal(buffer);
            }
            public void Dispose()
            {
                lock(gate)
                {
                    if(stopped) return;
                    stopped=true;
                    CancelIoEx(file,ov);
                }
            }
        }
    }
}
