using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SecondMe
{
    static class Settings
    {
        const string UserSettings=@"HKEY_CURRENT_USER\Software\SecondMe";
        internal static bool ShowPet
        {
            get { return Object.Equals(Registry.GetValue(UserSettings,"ShowPet",1)??1,1); }
            set { Registry.SetValue(UserSettings,"ShowPet",value?1:0); }
        }
        internal static Point? PetPosition
        {
            get
            {
                var value=Registry.GetValue(UserSettings,"PetPosition",null) as string;
                int x,y;
                var parts=(value??"").Split(',');
                if(parts.Length!=2 || !int.TryParse(parts[0],out x) || !int.TryParse(parts[1],out y)) return null;
                return new Point(x,y);
            }
            set { if(value.HasValue) Registry.SetValue(UserSettings,"PetPosition",value.Value.X+","+value.Value.Y); }
        }
        const string Key=@"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name="SecondMe";
        static readonly string command="\""+Application.ExecutablePath+"\" --startup";
        static readonly string config=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SecondMe","folders.txt");
        public static bool Startup
        {
            get { return String.Equals(command,Registry.GetValue(@"HKEY_CURRENT_USER\"+Key,Name,null) as string,StringComparison.OrdinalIgnoreCase); }
            set
            {
                using(var key=Registry.CurrentUser.CreateSubKey(Key))
                {
                    if(value)
                    {
                        if(key.GetValue(Name)!=null && !Startup) throw new IOException("已有其他路径的 SecondMe 启动项");
                        key.SetValue(Name,command);
                    }
                    else if(Startup) key.DeleteValue(Name,false);
                }
            }
        }
        public static string[] Folders()
        {
            return File.Exists(config)?FileActivity.Normalize(File.ReadAllLines(config)):FileActivity.Defaults();
        }
        public static bool Edit(IWin32Window parent)
        {
            using(var dialog=new Form {Text="文件记录范围",Icon=Ui.AppIcon,StartPosition=FormStartPosition.CenterParent,
                BackColor=Ui.Canvas,ForeColor=Ui.Ink,ClientSize=new Size(660,380),MinimizeBox=false,MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog,
                Font=new Font("Microsoft YaHei UI",10)})
            {
                var label=new Label { Left=18,Top=16,Width=624,Height=52,
                    Text="每行一个本地 NTFS 文件夹，包含子目录。留空可关闭文件记录。\n仅保存路径和操作，不读取文件正文。后台程序产生的变动也可能出现。" };
                var box=new TextBox { Left=30,Top=84,Width=600,Height=214,Multiline=true,
                    ScrollBars=ScrollBars.Both,WordWrap=false,Lines=Folders() };
                var add=new ActionButton("添加文件夹") { Left=18,Top=326,Width=112,Height=36 };
                var defaults=new ActionButton("恢复默认") { Left=140,Top=326,Width=112,Height=36 };
                var save=new ActionButton("保存",ButtonStyle.Primary) { Left=528,Top=326,Width=114,Height=36 };
                dialog.Controls.AddRange(new Control[]{label,box,add,defaults,save});
                Ui.Frame(box,12,12);
                add.Click+=delegate {
                    using(var browser=new FolderBrowserDialog())
                        if(browser.ShowDialog(dialog)==DialogResult.OK) box.Lines=box.Lines.Concat(new[]{browser.SelectedPath}).ToArray();
                };
                defaults.Click+=delegate { box.Lines=FileActivity.Defaults(); };
                save.Click+=delegate {
                    try
                    {
                        foreach(string entry in box.Lines.Where(s=>!String.IsNullOrWhiteSpace(s)))
                        {
                            var path=entry.Trim();
                            if(path.Length<3 || path[1]!=':' || path[2]!='\\' || !Directory.Exists(path)
                                || new DriveInfo(path.Substring(0,3)).DriveFormat!="NTFS")
                                throw new IOException("请填写有效的本地 NTFS 文件夹。"+path);
                        }
                        File.WriteAllLines(config,FileActivity.Normalize(box.Lines));
                        dialog.DialogResult=DialogResult.OK;
                    }
                    catch(Exception e) { MessageBox.Show(dialog,e.Message,"未保存"); }
                };
                return dialog.ShowDialog(parent)==DialogResult.OK;
            }
        }
    }
}
