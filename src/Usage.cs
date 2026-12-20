using System;
using System.Collections.Generic;
using System.Linq;

namespace SecondMe
{
    sealed class UsageItem
    {
        public string Program,Domain;
        public long Ticks,DomainTicks;
    }

    // Durations stay separate for each browser, even when the same host appears in both.
    sealed class SiteTotals
    {
        readonly Dictionary<string,Dictionary<string,long>> browsers=new Dictionary<string,Dictionary<string,long>>(StringComparer.Ordinal);
        public void Add(string program,string site,long ticks)
        {
            if(ticks<=0 || String.IsNullOrEmpty(site)) return;
            Dictionary<string,long> hosts;
            if(!browsers.TryGetValue(program,out hosts))
                browsers.Add(program,hosts=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase));
            Usage.Accumulate(hosts,site,ticks);
        }
        public void Rank(UsageItem item,string currentSite,long liveTicks)
        {
            Dictionary<string,long> hosts;
            if(!String.IsNullOrEmpty(currentSite) && liveTicks>0)
            {
                item.Domain=currentSite;
                item.DomainTicks=liveTicks;
            }
            if(!browsers.TryGetValue(item.Program,out hosts)) return;
            foreach(var pair in hosts)
            {
                long ticks=pair.Value+(hosts.Comparer.Equals(pair.Key,currentSite)?liveTicks:0);
                if(ticks>item.DomainTicks || (ticks==item.DomainTicks && String.CompareOrdinal(pair.Key,item.Domain)<0))
                {
                    item.Domain=pair.Key;
                    item.DomainTicks=ticks;
                }
            }
        }
    }

    sealed class Usage
    {
        public const string Separator="  ·  ";
        public const string Prefix="切到"+Separator;
        readonly Store store;
        DateTime cachedDay, since;
        Dictionary<string,long> closed;
        SiteTotals sites;
        string current,activeSite;
        DateTime siteSince;
        long id;

        public Usage(Store store) { this.store=store; }
        public static void Accumulate(Dictionary<string,long> totals,string name,long ticks)
        {
            long previous;
            totals.TryGetValue(name,out previous);
            totals[name]=previous+ticks;
        }
        public bool IsCurrent(string name) { return current!=null && current==name; }
        public void Begin(long row,DateTime utc,string name)
        {
            id=row;
            since=siteSince=utc;
            current=name;
            activeSite=null;
        }
        public void DomainSaved(long row,string site)
        {
            if(current!=null && id==row && siteSince==since) activeSite=site;
            closed=null;
        }
        public void SiteChanged(long row,DateTime utc,string site)
        {
            if(current==null || row!=id || utc<siteSince || String.Equals(activeSite,site,StringComparison.OrdinalIgnoreCase)) return;
            store.ChangeSite(row,utc,site);
            activeSite=site;
            siteSince=utc;
            closed=null;
        }
        public void Stop(DateTime utc)
        {
            if(current==null) return;
            current=null;
            closed=null;
            store.EndFocus(id,utc);
        }
        public void Deleted(DateTime day)
        {
            closed=null;
            if(current!=null && (since.ToLocalTime().Date==day.Date || day.Date==DateTime.Today)) current=null;
        }
        public UsageItem[] Top(DateTime utc)
        {
            var day=utc.ToLocalTime().Date;
            if(closed==null || cachedDay!=day)
            {
                sites=new SiteTotals();
                closed=store.Durations(day,sites,current!=null?id:0,siteSince.Ticks);
                cachedDay=day;
            }
            // Only the pet reuses the closed intervals. Never add live ticks to its cache.
            return Rank(new Dictionary<string,long>(closed),sites,day,day,utc,3);
        }
        public UsageItem[] ForRange(DateTime from,DateTime to,DateTime utc)
        {
            var allSites=new SiteTotals();
            var totals=store.Durations(from,to,allSites,current!=null?id:0,siteSince.Ticks);
            return Rank(totals,allSites,from.Date,to.Date,utc,Int32.MaxValue);
        }
        UsageItem[] Rank(Dictionary<string,long> totals,SiteTotals domains,DateTime from,DateTime to,DateTime utc,int limit)
        {
            long start=from.ToUniversalTime().Ticks;
            long end=Math.Min(utc.Ticks,to.AddDays(1).ToUniversalTime().Ticks);
            long ticks=end-Math.Max(start,since.Ticks);
            if(current!=null && ticks>0) Accumulate(totals,current,ticks);
            long siteTicks=Math.Max(0,end-Math.Max(start,siteSince.Ticks));
            var items=totals.OrderByDescending(x=>x.Value).ThenBy(x=>x.Key,StringComparer.Ordinal).Take(limit)
                .Select(x=>new UsageItem {Program=x.Key,Ticks=x.Value}).ToArray();
            foreach(var item in items)
                domains.Rank(item,item.Program==current?activeSite:null,siteTicks);
            return items;
        }
    }
}
