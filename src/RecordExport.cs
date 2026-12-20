using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SecondMe
{
    static class RecordExport
    {
        static string Csv(string value)
        {
            // Do not let an action supplied by an application become a spreadsheet formula.
            string trimmed=value.TrimStart();
            if(trimmed.Length>0 && "=+-@".IndexOf(trimmed[0])>=0) value="'"+value;
            return "\""+value.Replace("\"","\"\"")+"\"";
        }
        public static async Task<long> Write(Store store,RecordRange range,string path,bool overwrite,
            CancellationToken cancel,Action<long> progress=null)
        {
            var ext=Path.GetExtension(path).ToLowerInvariant();
            if(ext!=".csv" && ext!=".txt") throw new ArgumentException("请选择 .csv 或 .txt 文件。");
            bool csv=ext==".csv";
            string temp=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)),".SecondMe-"+Guid.NewGuid().ToString("N")+".tmp");
            long limit=store.LastId(),count=0;
            Entry after=null;
            try
            {
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true))
                using(var writer=new StreamWriter(stream,new UTF8Encoding(true)))
                {
                    writer.WriteLine(csv?"时间,操作":"时间\t操作");
                    while(true)
                    {
                        cancel.ThrowIfCancellationRequested();
                        var page=store.ExportPage(range,limit,after);
                        if(page.Count==0) break;
                        var text=new StringBuilder();
                        foreach(var item in page)
                        {
                            text.Append(item.Time.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff",CultureInfo.InvariantCulture));
                            if(csv) text.Append(',').Append(Csv(item.Action));
                            else text.Append('\t').Append(item.Action.Replace("\r"," ").Replace("\n"," ").Replace("\t"," "));
                            text.AppendLine();
                        }
                        await writer.WriteAsync(text.ToString());
                        after=page[page.Count-1];
                        count+=page.Count;
                        if(progress!=null) progress(count);
                        if(page.Count<Store.ExportPageSize) break;
                        await Task.Delay(1,cancel);
                    }
                    await writer.FlushAsync();
                }
                cancel.ThrowIfCancellationRequested();
                if(count==0) return 0;
                if(overwrite && File.Exists(path)) File.Replace(temp,path,null);
                else File.Move(temp,path);
                return count;
            }
            finally { if(File.Exists(temp)) File.Delete(temp); }
        }
    }
}
