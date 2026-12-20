using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SecondMe
{
    // A per-pixel layered window keeps the desktop clickable around the artwork.
    sealed class Pet : Form
    {
        [StructLayout(LayoutKind.Sequential,Pack=1)]
        struct Blend { public byte Op,Flags,Alpha,Format; }
        [StructLayout(LayoutKind.Sequential)]
        struct BitmapInfo
        {
            public int Size,Width,Height;
            public ushort Planes,BitCount;
            public int Compression,ImageSize,Xppm,Yppm,Used,Important;
        }
        [DllImport("gdi32.dll",SetLastError=true)] static extern IntPtr CreateDIBSection(IntPtr dc,ref BitmapInfo info,
            uint usage,out IntPtr bits,IntPtr section,uint offset);
        [DllImport("user32.dll",SetLastError=true)] static extern bool UpdateLayeredWindow(IntPtr hwnd,IntPtr screen,
            ref Point dest,ref Size size,IntPtr dc,ref Point source,int key,ref Blend blend,int flags);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd,int command);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        readonly Usage usage;
        readonly Func<string> status;
        readonly Action dismiss;
        readonly Timer tick=new Timer();
        readonly bool fixture;
        Point anchor,fox,card,down,origin;
        bool expanded,held,dragged,blink;
        int seconds;
        public Pet(Usage usage,Func<string> status,Action dismiss,bool fixture=false)
        {
            this.usage=usage; this.status=status; this.dismiss=dismiss; this.fixture=fixture;
            Text="Second Me · 今日前三";
            SetStyle(ControlStyles.Opaque,true);
            SetStyle(ControlStyles.Selectable,false);
            ShowInTaskbar=false; FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;
            AutoScaleMode=AutoScaleMode.None;
            ClientSize=Fox.Canvas;
            var area=Screen.PrimaryScreen.WorkingArea;
            anchor=(!fixture ? Settings.PetPosition : null)??new Point(area.Right-152,area.Bottom-143);
            Cursor=Cursors.Hand;
            tick.Tick+=delegate {
                if(blink) blink=false;
                else if(!expanded || ++seconds>=4) { seconds=0; blink=true; }
                Redraw();
            };
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { var cp=base.CreateParams; cp.ExStyle |= 0x08000000|0x00080000|0x80|0x08; return cp; }
        }
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x21) { m.Result=(IntPtr)3; return; } // MA_NOACTIVATE
            if(m.Msg==0x46 && m.LParam!=IntPtr.Zero) // WM_WINDOWPOSCHANGING
            {
                // Keep topmost positioning from taking focus away from the recorded app.
                int flags=2*IntPtr.Size+4*sizeof(int);
                Marshal.WriteInt32(m.LParam,flags,Marshal.ReadInt32(m.LParam,flags)|0x10); // SWP_NOACTIVATE
            }
            base.WndProc(ref m);
        }
        internal static Point Clamp(Point pt,Rectangle area,int w,int h)
        {
            return new Point(Math.Max(area.Left,Math.Min(pt.X,area.Right-w)),
                             Math.Max(area.Top,Math.Min(pt.Y,area.Bottom-h)));
        }
        public void SetVisible(bool value)
        {
            expanded=false; blink=false;
            if(!value) { tick.Stop(); if(IsHandleCreated) ShowWindow(Handle,0); return; }
            Location=fixture ? new Point(SystemInformation.VirtualScreen.Left-450,0) : anchor;
            Redraw();
            ShowWindow(Handle,4); // SW_SHOWNOACTIVATE, including when the timeline owns foreground focus
        }
        void Redraw()
        {
            tick.Stop();
            var size=Fox.Canvas;
            var area=Screen.FromRectangle(new Rectangle(anchor,size)).WorkingArea;
            anchor=Clamp(anchor,area,size.Width,size.Height);
            Point pos=anchor;
            UsageItem[] items=null;
            fox=card=Point.Empty;
            string label=status();
            if(expanded)
            {
                try { items=usage.Top(DateTime.UtcNow); }
                catch(IOException) { items=new UsageItem[0]; label="读取失败"; }
                int h=Ranking.Height(items);
                bool above=anchor.Y-area.Top>=h || anchor.Y+size.Height+h>area.Bottom;
                pos=Clamp(new Point(anchor.X-215,above?anchor.Y-h:anchor.Y),area,Ranking.Width,h+size.Height);
                fox=new Point(anchor.X-pos.X,above?h:0);
                card=new Point(0,above?0:size.Height);
            }
            if(fixture) pos.X=SystemInformation.VirtualScreen.Left-450;
            using(var image=Ranking.Render(1,items,label,fox,card,blink,expanded)) Present(image,pos);
            tick.Interval=blink?145:expanded?1000:4100;
            tick.Start();
        }
        // Preserve premultiplied alpha down to the DIB consumed by UpdateLayeredWindow.
        internal static IntPtr Surface(Bitmap bitmap,out IntPtr bits)
        {
            var info=new BitmapInfo { Size=Marshal.SizeOf(typeof(BitmapInfo)), Width=bitmap.Width,
                Height=-bitmap.Height,Planes=1,BitCount=32 };
            var image=CreateDIBSection(IntPtr.Zero,ref info,0,out bits,IntPtr.Zero,0);
            if(image==IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                var data=bitmap.LockBits(new Rectangle(Point.Empty,bitmap.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
                try
                {
                    int stride=bitmap.Width*4;
                    var scanline=new byte[stride];
                    for(int y=0;y<bitmap.Height;y++)
                    {
                        Marshal.Copy(data.Scan0+y*data.Stride,scanline,0,stride);
                        Marshal.Copy(scanline,0,bits+y*stride,stride);
                    }
                }
                finally { bitmap.UnlockBits(data); }
                return image;
            }
            catch { DeleteObject(image); throw; }
        }
        void Present(Bitmap bitmap,Point pos)
        {
            IntPtr bits;
            IntPtr image=Surface(bitmap,out bits);
            IntPtr dc=CreateCompatibleDC(IntPtr.Zero);
            IntPtr previous=SelectObject(dc,image);
            try
            {
                var source=Point.Empty;
                var size=bitmap.Size;
                var blend=new Blend {Alpha=255,Format=1};
                if(!UpdateLayeredWindow(Handle,IntPtr.Zero,ref pos,ref size,dc,ref source,0,ref blend,2))
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            }
            finally { SelectObject(dc,previous); DeleteObject(image); DeleteDC(dc); }
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if(e.Button==MouseButtons.Right) { dismiss(); return; }
            if(e.Button!=MouseButtons.Left) return;
            if(expanded && !new Rectangle(fox,Fox.Canvas).Contains(e.Location))
            {
                if(new Rectangle(card.X+292,card.Y+21,34,34).Contains(e.Location)) ToggleCard();
                return;
            }
            held=true; dragged=false;
            down=PointToScreen(e.Location); origin=anchor;
            Capture=true;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if(!held || !Capture) return;
            Point cursor=PointToScreen(e.Location);
            int dx=cursor.X-down.X,dy=cursor.Y-down.Y;
            if(!dragged && Math.Abs(dx)<4 && Math.Abs(dy)<4) return;
            dragged=true;
            expanded=false;
            anchor=new Point(origin.X+dx,origin.Y+dy);
            Redraw();
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if(!held || e.Button!=MouseButtons.Left) return;
            held=false; Capture=false;
            if(!dragged) ToggleCard();
            else if(!fixture) Settings.PetPosition=anchor;
        }
        void ToggleCard()
        {
            expanded=!expanded; blink=false; seconds=0;
            Redraw();
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing) tick.Dispose();
            base.Dispose(disposing);
        }
    }
}
