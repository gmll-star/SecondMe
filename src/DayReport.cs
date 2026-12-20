using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SecondMe
{
    // The preview is also the exact data message sent to the model.
    sealed class DayReport
    {
        internal sealed class Group
        {
            internal string Name;
            internal UsageItem Usage;
            internal int Count;
            internal string Title { get { return Name??"系统、文件及其他未归属操作"; } }
            internal string Detail { get { return (Usage==null?"":Duration(Usage.Ticks)+"    ")+Count+" 条"; } }
            public override string ToString() { return Title+"    "+Detail; }
        }
        readonly List<Entry> rows;
        readonly List<Group> owners=new List<Group>();
        readonly DateTime from,through,asOf;
        internal readonly List<Group> Groups=new List<Group>();
        internal bool Empty { get { return Groups.Count==0; } }
        internal string Summary { get { return Groups.Count(g=>g.Name!=null)+" 个程序    ·    "+rows.Count.ToString("N0")+" 条操作"; } }

        static string ProgramOf(string action)
        {
            var parts=action.Split(new[]{Usage.Separator},3,StringSplitOptions.None);
            if(parts.Length<2) return null;
            switch(parts[0])
            {
                case "切到": case "打开窗口": case "关闭窗口": case "最小化": case "还原窗口": return parts[1];
            }
            return parts[1]=="切换网页" ? parts[0] : null;
        }
        internal DayReport(Store store,Usage usage,DateTime date,DateTime utc)
            : this(store,usage,date,date,utc)
        {
        }
        internal DayReport(Store store,Usage usage,DateTime start,DateTime end,DateTime utc)
        {
            from=start.Date;
            through=end.Date;
            if(through<from) throw new ArgumentOutOfRangeException("end");
            asOf=utc.ToLocalTime();
            var byName=new Dictionary<string,Group>(StringComparer.Ordinal);
            var other=new Group();
            Func<string,Group> groupFor=name=>{
                if(String.IsNullOrEmpty(name)) return other;
                Group group;
                if(!byName.TryGetValue(name,out group))
                {
                    group=new Group {Name=name};
                    byName.Add(name,group);
                    Groups.Add(group);
                }
                return group;
            };
            foreach(var item in usage.ForRange(from,through,utc))
                groupFor(item.Program).Usage=item;
            rows=store.Read(from,through);
            rows.Reverse();
            foreach(var entry in rows)
            {
                var owner=groupFor(ProgramOf(entry.Action));
                owner.Count++;
                owners.Add(owner);
            }
            if(other.Count>0) Groups.Add(other);
        }
        internal static string Duration(long ticks)
        {
            var t=TimeSpan.FromTicks(ticks);
            return String.Format("{0:00}:{1:00}:{2:00}.{3:000}",(int)t.TotalHours,t.Minutes,t.Seconds,t.Milliseconds);
        }
        static string Line(string value)
        {
            return value.Replace('\r',' ').Replace('\n',' ').Replace('\t',' ').Replace('\0',' ');
        }
        internal string Preview(Group selected)
        {
            if(Empty) return "所选日期范围暂无记录。";
            var text=new StringBuilder();
            string period=from==through ? from.ToString("yyyy-MM-dd") :
                from.ToString("yyyy-MM-dd")+" 至 "+through.ToString("yyyy-MM-dd");
            text.AppendFormat("{0}  ·  本地时间  ·  {1}\r\n",period,
                selected==null?"全部记录":Line(selected.Name??"未归属操作"));
            if(through==asOf.Date) text.AppendFormat("截至 {0:HH:mm:ss.fff}\r\n",asOf);
            text.AppendLine().AppendLine("前台使用时长（时:分:秒.毫秒，已在本机计算）");
            foreach(var group in Groups)
            {
                if(group.Name==null || (selected!=null && selected!=group)) continue;
                var item=group.Usage;
                text.Append(Line(group.Name)).Append("    ").Append(item==null?"未计时":Duration(item.Ticks));
                if(item!=null && !String.IsNullOrEmpty(item.Domain))
                    text.Append("    最长访问域名  ").Append(Line(item.Domain)).Append("  ").Append(Duration(item.DomainTicks));
                text.AppendLine();
            }
            if(!Groups.Any(g=>g.Name!=null && (selected==null || selected==g))) text.AppendLine("无对应程序");
            text.AppendFormat("\r\n操作明细（{0} 条）\r\n",selected==null?rows.Count:selected.Count);
            for(int i=0;i<rows.Count;i++)
                if(selected==null || selected==owners[i])
                    text.AppendFormat(from==through?"{0:HH:mm:ss.fff}    {1}{2}\r\n":"{0:yyyy-MM-dd HH:mm:ss.fff}    {1}{2}\r\n",rows[i].Time,
                        owners[i].Name==null?"[未归属]  ":"",Line(rows[i].Action));
            return text.ToString();
        }
    }
}
