using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using Screen=System.Windows.Forms.Screen;

namespace QuickCmd {
    // Only optional window geometry, never a launch history. All measurements are logical pixels.
    [DataContract]
    internal sealed class WindowPrefs {
        internal const double DefaultWidth=352,MinWidth=300,MinHeight=147;
        [DataMember] public double Width=DefaultWidth;
        [DataMember] public double Height;
        [DataMember] public int Zoom=100;
        public static WindowPrefs Read(string path) {
            try {
                var f=new FileInfo(path);
                if(f.Exists && f.Length<=1024 && (f.Attributes&FileAttributes.ReparsePoint)==0)
                    using(var stream=File.OpenRead(path)) {
                        var p=(WindowPrefs)new DataContractJsonSerializer(typeof(WindowPrefs)).ReadObject(stream);
                        if(p!=null && p.Width>=MinWidth && p.Width<=10000 && (p.Height==0 || p.Height>=MinHeight && p.Height<=10000)
                            && p.Zoom>=80 && p.Zoom<=150 && p.Zoom%10==0)return p;
                    }
            } catch(Exception) { /* Missing or corrupt preferences must not disable the launcher. */ }
            return new WindowPrefs();
        }
        public bool Write(string path) {
            string tmp=Path.Combine(Path.GetDirectoryName(path),".size-"+Guid.NewGuid().ToString("N")+".tmp");
            try {
                if(File.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
                using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    new DataContractJsonSerializer(typeof(WindowPrefs)).WriteObject(f,this);
                if(File.Exists(path))File.Replace(tmp,path,null);
                else File.Move(tmp,path);
                return true;
            } catch(Exception) {return false;}
            finally {try {if(File.Exists(tmp))File.Delete(tmp);}catch(Exception){}}
        }
    }

    internal static class DesktopArea {
        [StructLayout(LayoutKind.Sequential)]
        struct Bounds {public int left,top,right,bottom;}
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr handle,out Bounds rect);
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr handle,IntPtr after,int x,int y,int cx,int cy,uint flags);
        public static double Dpi(Visual w) {
            var src=PresentationSource.FromVisual(w);
            return src==null?1:src.CompositionTarget.TransformToDevice.M11;
        }
        public static Rect Fit(Rect area,double width,double height,double x,double bottom) {
            width=Math.Min(area.Width,width);height=Math.Min(area.Height,height);
            return new Rect(Math.Max(area.Left,Math.Min(area.Right-width,x)),
                Math.Max(area.Top,Math.Min(area.Bottom-height,bottom-height)),width,height);
        }
        public static Screen Current(Window win) {
            return Screen.FromHandle(new WindowInteropHelper(win).Handle);
        }
        public static void Place(Window win,Screen screen,bool start,Window owner=null) {
            var hwnd=new WindowInteropHelper(win).Handle;
            if(hwnd==IntPtr.Zero || !win.ShowActivated || win.WindowState!=WindowState.Normal)return;
            Bounds r;
            if(!GetWindowRect(hwnd,out r))return;
            var work=screen.WorkingArea;
            double dpi=Dpi(win),gap=Math.Round(8*dpi);
            var area=new Rect(work.Left+gap,work.Top+gap,Math.Max(1,work.Width-2*gap),Math.Max(1,work.Height-2*gap));
            double width=Math.Round(win.Width*dpi),height=Math.Round(win.Height*dpi);
            double x=start?area.Left:r.left,end=start?area.Bottom:r.bottom;
            if(owner!=null) {
                width=r.right-r.left;height=r.bottom-r.top;
                Bounds host;
                if(GetWindowRect(new WindowInteropHelper(owner).Handle,out host)){
                    x=(host.left+host.right-width)/2;end=(host.top+host.bottom+height)/2;
                }
            }
            var rect=Fit(area,width,height,x,end);
            // Only reposition this application's own window. No activation or change in stacking order.
            SetWindowPos(hwnd,IntPtr.Zero,(int)Math.Round(rect.X),(int)Math.Round(rect.Y),0,0,0x0015);
        }
    }

    internal sealed class WindowLayout {
        readonly MenuWindow win;
        readonly string path;
        readonly Grid grid;
        readonly Button scale;
        readonly ScaleTransform transform=new ScaleTransform();
        WindowPrefs prefs;
        int rows;
        bool dirty;
        public int Percent {get{return prefs.Zoom;}}
        public WindowLayout(MenuWindow menu,string root,Grid visual,Grid surface,Button scaleButton,int count) {
            win=menu;grid=visual;scale=scaleButton;
            path=Path.Combine(root,"window.json");
            prefs=WindowPrefs.Read(path);
            rows=Rows(count);
            grid.LayoutTransform=transform;
            win.WindowStartupLocation=WindowStartupLocation.Manual;
            win.SizeToContent=SizeToContent.Manual;
            var work=SystemParameters.WorkArea;
            Resize(work.Width,work.Height);
            win.Left=work.Left+8;win.Top=work.Bottom-win.Height-8;
            win.Loaded+=(s,e)=>{
                if(!win.ShowActivated)return;
                var screen=Screen.FromPoint(System.Windows.Forms.Cursor.Position);
                DesktopArea.Place(win,screen,true);
                FitScreen(screen);
                DesktopArea.Place(win,screen,true);
            };
            win.PreviewMouseWheel+=(s,e)=>{
                if(Keyboard.Modifiers!=ModifierKeys.Control || e.Delta==0)return;
                e.Handled=true;Zoom(e.Delta>0?10:-10);
            };
            win.Closing+=(s,e)=>{if(dirty)prefs.Write(path);};
            foreach(int dx in new[]{-1,0,1})foreach(int dy in new[]{-1,0,1})
                if(dx!=0 || dy!=0)AddGrip(surface,dx,dy);
        }
        static int Rows(int n){return Math.Min(5,Math.Max(1,n));}
        void FitScreen(Screen screen) {
            var area=screen.WorkingArea;
            var dpi=DesktopArea.Dpi(win);
            Resize(area.Width/dpi,area.Height/dpi);
        }
        void Resize(double width,double height) {
            double s=Math.Min(prefs.Zoom/100.0,Math.Min((width-32)/WindowPrefs.MinWidth,(height-32)/WindowPrefs.MinHeight));
            s=Math.Max(.5,s);
            transform.ScaleX=transform.ScaleY=s;
            win.MinWidth=0;win.MinHeight=0;
            win.MaxWidth=Math.Max(150,width-16);win.MaxHeight=Math.Max(120,height-16);
            win.MinWidth=Math.Min(win.MaxWidth,Math.Ceiling(WindowPrefs.MinWidth*s)+16);
            win.MinHeight=Math.Min(win.MaxHeight,Math.Ceiling(WindowPrefs.MinHeight*s)+16);
            win.Width=Math.Min(win.MaxWidth,Math.Ceiling(prefs.Width*s)+16);
            double h=prefs.Height==0?WindowPrefs.MinHeight+(rows-1)*44:prefs.Height;
            win.Height=Math.Min(win.MaxHeight,Math.Ceiling(h*s)+16);
            scale.Content=Math.Round(s*100)+"%";
        }
        void Apply(bool start) {
            if(!win.IsLoaded){Resize(SystemParameters.WorkArea.Width,SystemParameters.WorkArea.Height);return;}
            var screen=DesktopArea.Current(win);
            double bottom=win.Top+win.Height;
            FitScreen(screen);
            if(win.ShowActivated)win.Top=bottom-win.Height;
            DesktopArea.Place(win,screen,start);
        }
        public void CountChanged(int n) {
            var next=Rows(n);if(next==rows)return;
            rows=next;
            if(prefs.Height==0)Apply(false);
        }
        public void Zoom(int delta) {
            int next=Math.Max(80,Math.Min(150,prefs.Zoom+delta));
            if(next==prefs.Zoom)return;
            prefs.Zoom=next;dirty=true;Apply(false);
        }
        public void Reset() {
            prefs=new WindowPrefs();dirty=true;Apply(true);
        }
        void AddGrip(Grid host,int dx,int dy) {
            var grip=new Thumb {Focusable=false,IsTabStop=false,Opacity=0,
                HorizontalAlignment=dx==0?HorizontalAlignment.Stretch:dx<0?HorizontalAlignment.Left:HorizontalAlignment.Right,
                VerticalAlignment=dy==0?VerticalAlignment.Stretch:dy<0?VerticalAlignment.Top:VerticalAlignment.Bottom,
                Cursor=dx==0?Cursors.SizeNS:dy==0?Cursors.SizeWE:dx==dy?Cursors.SizeNWSE:Cursors.SizeNESW,
                Width=dx==0?Double.NaN:dy==0?11:17,Height=dy==0?Double.NaN:dx==0?11:17,
                Margin=dx==0?new Thickness(17,0,17,0):dy==0?new Thickness(0,17,0,17):new Thickness(0)};
            Point pointer=new Point();
            Rect original=new Rect();
            grip.DragStarted+=(s,e)=>{
                pointer=win.PointToScreen(Mouse.GetPosition(win));
                original=new Rect(win.Left,win.Top,win.ActualWidth,win.ActualHeight);
            };
            grip.DragDelta+=(s,e)=>{
                Vector d=(win.PointToScreen(Mouse.GetPosition(win))-pointer)/DesktopArea.Dpi(win);
                if(dx!=0) {
                    double width=Math.Max(win.MinWidth,Math.Min(win.MaxWidth,original.Width+dx*d.X));
                    if(dx<0)win.Left=original.Right-width;
                    win.Width=width;
                    prefs.Width=Math.Max(WindowPrefs.MinWidth,Math.Round((width-16)/transform.ScaleX));
                }
                if(dy!=0) {
                    double height=Math.Max(win.MinHeight,Math.Min(win.MaxHeight,original.Height+dy*d.Y));
                    if(dy<0)win.Top=original.Bottom-height;
                    win.Height=height;
                    prefs.Height=Math.Max(WindowPrefs.MinHeight,Math.Round((height-16)/transform.ScaleY));
                }
                dirty=true;
            };
            grip.DragCompleted+=(s,e)=>Apply(false);
            host.Children.Add(grip);
        }
    }
}
