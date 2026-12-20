using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace SecondMe
{
    // Keep old control history isolated from the single process timeline.
    enum RecordLevel { Process, Control }

    // Store absolute times and query calendar days using local boundaries.
    sealed class Store : IDisposable
    {
        public const int ExportPageSize=1024;
        const string Lib = "winsqlite3.dll";
        [DllImport(Lib, CharSet=CharSet.Unicode, ExactSpelling=true)] static extern int sqlite3_open16(string path, out IntPtr db);
        [DllImport(Lib)] static extern int sqlite3_close(IntPtr db);
        [DllImport(Lib)] static extern long sqlite3_last_insert_rowid(IntPtr db);
        [DllImport(Lib)] static extern int sqlite3_changes(IntPtr db);
        [DllImport(Lib)] static extern IntPtr sqlite3_errmsg16(IntPtr db);
        [DllImport(Lib, CharSet=CharSet.Unicode, ExactSpelling=true)] static extern int sqlite3_prepare16_v2(IntPtr db, string sql, int length, out IntPtr stmt, IntPtr tail);
        [DllImport(Lib)] static extern int sqlite3_bind_int64(IntPtr stmt, int i, long n);
        [DllImport(Lib, CharSet=CharSet.Unicode, ExactSpelling=true)] static extern int sqlite3_bind_text16(IntPtr stmt, int i, string value, int n, IntPtr transient);
        [DllImport(Lib)] static extern int sqlite3_step(IntPtr stmt);
        [DllImport(Lib)] static extern int sqlite3_finalize(IntPtr stmt);
        [DllImport(Lib)] static extern long sqlite3_column_int64(IntPtr stmt, int col);
        [DllImport(Lib)] static extern IntPtr sqlite3_column_text16(IntPtr stmt, int col);
        IntPtr db;
        public Store(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            Check(sqlite3_open16(path, out db));
            Execute("PRAGMA secure_delete=ON", null);
            Execute("CREATE TABLE IF NOT EXISTS events(id INTEGER PRIMARY KEY, utc INTEGER NOT NULL, action TEXT NOT NULL)", null);
            Execute("CREATE INDEX IF NOT EXISTS by_time ON events(utc)", null);
            Execute("CREATE TABLE IF NOT EXISTS boot_cursor(slot INTEGER PRIMARY KEY, recordId INTEGER NOT NULL)",null);
            var columns=new HashSet<string>();
            Execute("PRAGMA table_info(events)",s=>columns.Add(Text(s,1)));
            if(!columns.Contains("focusUntil")) Execute("ALTER TABLE events ADD COLUMN focusUntil INTEGER",null);
            if(!columns.Contains("level")) SplitHistory();
            Execute("CREATE INDEX IF NOT EXISTS by_level_time ON events(level,utc)",null);
            Execute("CREATE INDEX IF NOT EXISTS by_focus_end ON events(focusUntil) WHERE focusUntil IS NOT NULL",null);
            Execute("PRAGMA foreign_keys=ON",null);
            Execute(@"CREATE TABLE IF NOT EXISTS site_changes(
                focus INTEGER NOT NULL REFERENCES events(id) ON DELETE CASCADE,
                utc INTEGER NOT NULL, site TEXT NOT NULL, PRIMARY KEY(focus,utc))",null);
        }
        void Transaction(Action write)
        {
            Execute("BEGIN IMMEDIATE",null);
            try
            {
                write();
                Execute("COMMIT",null);
            }
            catch { Execute("ROLLBACK",null); throw; }
        }
        void SplitHistory()
        {
            // Legacy controls used "program  ·  action". Match only the first separator.
            Transaction(delegate {
                Execute("ALTER TABLE events ADD COLUMN level INTEGER NOT NULL DEFAULT 0",null);
                Execute(@"UPDATE events SET level=1 WHERE focusUntil IS NULL AND instr(action,?1)>1 AND id IN
                    (SELECT id FROM (SELECT id,substr(action,instr(action,?1)+length(?1)) AS detail FROM events)
                     WHERE detail GLOB '点击「*」' OR detail GLOB '触发「*」' OR detail GLOB '选中「*」'
                     OR detail IN ('点击按钮','点击菜单项','点击链接','点击复选框','点击单选按钮','点击标签页','点击列表项','点击树节点'))",
                    null,Usage.Separator);
            });
        }
        void Check(int rc)
        {
            if (rc != 0) throw new IOException(db == IntPtr.Zero ? "无法打开本地记录" : Marshal.PtrToStringUni(sqlite3_errmsg16(db)));
        }
        void Execute(string sql, Action<IntPtr> row, params object[] values)
        {
            IntPtr s;
            Check(sqlite3_prepare16_v2(db, sql, -1, out s, IntPtr.Zero));
            try
            {
                for (int i=0; i<values.Length; i++)
                    Check(values[i] is string ? sqlite3_bind_text16(s, i+1, (string)values[i], -1, new IntPtr(-1))
                                              : sqlite3_bind_int64(s, i+1, (long)values[i]));
                int rc;
                while ((rc = sqlite3_step(s)) == 100) if (row != null) row(s);
                if (rc != 101) Check(rc);
            }
            finally { sqlite3_finalize(s); }
        }
        static string Text(IntPtr statement,int column)
        {
            return Marshal.PtrToStringUni(sqlite3_column_text16(statement,column));
        }
        long Scalar(string sql,params object[] values)
        {
            long result=0;
            Execute(sql,s=>result=sqlite3_column_int64(s,0),values);
            return result;
        }
        public long Add(DateTime time, string action, bool foreground=false,RecordLevel level=RecordLevel.Process)
        {
            // An unclosed interval contributes zero on restart, never the time the recorder was off.
            Execute(foreground ? "INSERT INTO events(utc,action,level,focusUntil) VALUES(?1,?2,?3,?1)" :
                "INSERT INTO events(utc,action,level) VALUES(?,?,?)", null, time.ToUniversalTime().Ticks, action,(long)level);
            return sqlite3_last_insert_rowid(db);
        }
        public void ImportBoot(DateTime time,long recordId)
        {
            // Keep just the Windows log ID so deleting a day also survives the next launch.
            if(Scalar("SELECT recordId FROM boot_cursor WHERE slot=1")==recordId) return;
            Transaction(delegate {
                Execute(@"INSERT INTO events(utc,action,level) SELECT ?1,?2,0
                    WHERE NOT EXISTS(SELECT 1 FROM events WHERE level=0 AND utc=?1 AND action=?2)",
                    null,time.ToUniversalTime().Ticks,"系统启动（Windows 日志）");
                Execute("INSERT OR REPLACE INTO boot_cursor(slot,recordId) VALUES(1,?)",null,recordId);
            });
        }
        public void EndFocus(long id,DateTime until)
        {
            Execute("UPDATE events SET focusUntil=max(utc,?) WHERE id=? AND focusUntil IS NOT NULL",null,until.Ticks,id);
        }
        public void ChangeSite(long focus,DateTime at,string site)
        {
            Execute("INSERT OR REPLACE INTO site_changes(focus,utc,site) VALUES(?,?,?)",null,focus,at.Ticks,site??"");
        }
        void CountSites(SiteTotals sites,long id,string program,string initial,long start,long end)
        {
            if(end<=start) return;
            // Walk backwards to include the last site already open at midnight.
            Execute("SELECT utc,site FROM site_changes WHERE focus=? AND utc<? ORDER BY utc DESC",s=>{
                long at=sqlite3_column_int64(s,0);
                sites.Add(program,Text(s,1),end-Math.Max(start,at));
                end=at;
            },id,end);
            sites.Add(program,initial,end-start);
        }
        public Dictionary<string,long> Durations(DateTime day,SiteTotals sites=null,long activeId=0,long activeUntil=0)
        {
            return Durations(day,day,sites,activeId,activeUntil);
        }
        public Dictionary<string,long> Durations(DateTime from,DateTime through,SiteTotals sites=null,long activeId=0,long activeUntil=0)
        {
            var totals=new Dictionary<string,long>(StringComparer.Ordinal);
            var range=Range(from,through);
            long start=(long)range[0], limit=(long)range[1];
            long next=0;
            // Older versions only stored the action. Count pairs with an observed endpoint.
            Execute(@"SELECT utc,action,ifnull(focusUntil,0),id,
                EXISTS(SELECT 1 FROM site_changes WHERE focus=events.id) FROM events
                WHERE level=0 AND ((utc>=?1 AND utc<?2) OR (utc<?1 AND focusUntil>?1) OR id=?3)
                AND (action LIKE '切到  ·  %' OR action IN ('锁定电脑','系统挂起','解锁电脑','系统恢复','系统启动（Windows 日志）'))
                ORDER BY utc DESC,id DESC", s=>{
                    long at=sqlite3_column_int64(s,0), end=sqlite3_column_int64(s,2);
                    string action=Text(s,1);
                    if(action.StartsWith(Usage.Prefix,StringComparison.Ordinal))
                    {
                        bool legacy=end==0;
                        if(legacy) end=next;
                        long intervalStart=Math.Max(start,at), ticks=Math.Min(end,limit)-intervalStart;
                        string name=action.Substring(Usage.Prefix.Length);
                        int split=name.IndexOf(Usage.Separator,StringComparison.Ordinal);
                        string domain=split>=0 ? name.Substring(split+Usage.Separator.Length) : null;
                        if(split>=0) name=name.Substring(0,split);
                        long id=sqlite3_column_int64(s,3);
                        if(sites!=null)
                        {
                            long to=Math.Min(id==activeId?activeUntil:end,limit);
                            if(sqlite3_column_int64(s,4)==0) sites.Add(name,domain,to-intervalStart);
                            else CountSites(sites,id,name,domain,intervalStart,to);
                        }
                        if(ticks>0 && name.Length>0) Usage.Accumulate(totals,name,ticks);
                        next=legacy ? at : 0;
                    }
                    else next=action=="锁定电脑" || action=="系统挂起" ? at : 0;
                },start,limit,activeId);
            return totals;
        }
        public bool AppendDomain(long id,DateTime utc,string action,string site)
        {
            Execute("UPDATE events SET action=? WHERE id=? AND utc=? AND action=?",null,
                action+Usage.Separator+site,id,utc.Ticks,action);
            return sqlite3_changes(db)==1;
        }
        static object[] Range(DateTime from,DateTime through)
        {
            if(through.Date<from.Date) throw new ArgumentOutOfRangeException("through");
            return new object[]{from.Date.ToUniversalTime().Ticks, through.Date.AddDays(1).ToUniversalTime().Ticks};
        }
        // Timeline rows use local time. Export cursors must keep the original UTC ticks.
        static Entry ReadEntry(IntPtr s,bool local)
        {
            var utc=new DateTime(sqlite3_column_int64(s,0),DateTimeKind.Utc);
            return new Entry { Time=local?utc.ToLocalTime():utc, Action=Text(s,1), Id=sqlite3_column_int64(s,2) };
        }
        public List<Entry> Read(DateTime day,RecordLevel level=RecordLevel.Process)
        {
            return Read(day,day,level);
        }
        public List<Entry> Read(DateTime from,DateTime through,RecordLevel level=RecordLevel.Process)
        {
            var list=new List<Entry>();
            var range=Range(from,through);
            Execute("SELECT utc,action,id FROM events WHERE utc>=? AND utc<? AND level=? ORDER BY utc DESC,id DESC",
                s=>list.Add(ReadEntry(s,local:true)),range[0],range[1],(long)level);
            return list;
        }
        public long Count(RecordRange range,RecordLevel level=RecordLevel.Process)
        {
            return Scalar("SELECT count(*) FROM events WHERE utc>=? AND utc<? AND level=?",range.StartUtc.Ticks,range.EndUtc.Ticks,(long)level);
        }
        public long LastId()
        {
            return Scalar("SELECT max(id) FROM events");
        }
        public DateTime? OldestDay()
        {
            DateTime? first=null;
            Execute("SELECT utc FROM events WHERE level=0 ORDER BY utc LIMIT 1",s=>
                first=new DateTime(sqlite3_column_int64(s,0),DateTimeKind.Utc).ToLocalTime().Date);
            return first;
        }
        // Finish each query before writing the file. Keep the time and ID together so
        // simultaneous actions are neither repeated nor skipped at a page boundary.
        public List<Entry> ExportPage(RecordRange range,long maxId,Entry after)
        {
            var page=new List<Entry>(ExportPageSize);
            Execute(@"SELECT utc,action,id FROM events WHERE utc>=?1 AND utc<?2
                      AND id<=?3 AND (utc>?1 OR id>?4) AND level=0 ORDER BY utc,id LIMIT ?5",
                s=>page.Add(ReadEntry(s,local:false)),after==null?range.StartUtc.Ticks:after.Time.Ticks,
                range.EndUtc.Ticks,maxId,after==null?0L:after.Id,(long)ExportPageSize);
            return page;
        }
        public void Delete(DateTime day,RecordLevel level=RecordLevel.Process)
        {
            var range=Range(day,day);
            if(level==RecordLevel.Process)
            {
                Execute("DELETE FROM site_changes WHERE utc>=? AND utc<?",null,range);
                Execute("UPDATE events SET focusUntil=?1 WHERE utc<?1 AND focusUntil>?1",null,range[0]);
            }
            Execute("DELETE FROM events WHERE utc>=? AND utc<? AND level=?",null,range[0],range[1],(long)level);
        }
        public void Dispose() { if(db!=IntPtr.Zero) sqlite3_close(db); db=IntPtr.Zero; }
    }
    sealed class Entry
    {
        public long Id;
        public DateTime Time;
        public string Action;
    }
}
