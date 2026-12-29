using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using System.Diagnostics;

[assembly: AssemblyTitle("QuickCmd")]
[assembly: AssemblyProduct("QuickCmd")]
[assembly: AssemblyDescription("本地快捷命令菜单")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]
namespace QuickCmd {
    internal static class Display {
        public static void Configure() {
            RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
        }
    }
    static class App {
        [STAThread] public static void Main() {
            try {
                Display.Configure();
                var app=new Application { ShutdownMode=ShutdownMode.OnMainWindowClose };
                using(var f=Assembly.GetExecutingAssembly().GetManifestResourceStream("Theme.xaml"))
                    app.Resources=(ResourceDictionary)XamlReader.Load(f);
                var store=new Store(AppDomain.CurrentDomain.BaseDirectory);
                Library data;
                try { data=store.Load(); }
                catch(Exception ex) {
                    MessageBox.Show("无法读取命令清单，原文件未改动。\n\n"+ex.Message+"\n\n"+store.Config+
                        "\n如有备份，可先保留原文件，再将 commands.bak.json 复制为 commands.json。",
                        "QuickCmd",MessageBoxButton.OK,MessageBoxImage.Warning);
                    return;
                }
                var menu=new MenuWindow(store,data);
                app.Run(menu);
            } catch(Exception ex) {
                MessageBox.Show("QuickCmd 无法继续运行。\n\n"+ex.GetBaseException().Message,"QuickCmd",MessageBoxButton.OK,MessageBoxImage.Error);
            }
        }
    }
    static class Ui {
        public const string Ink="#152440", Quiet="#586B84", Blue="#245ACF", Line="#DCE4EE", Muted="#697B93", White="#FFFFFF";
        // All keys come from the fixed application palette. Brushes are immutable on the UI thread.
        static readonly System.Collections.Generic.Dictionary<string,Brush> palette=new System.Collections.Generic.Dictionary<string,Brush>();
        public static Brush B(string hex) {
            Brush hit;
            if(palette.TryGetValue(hex,out hit))return hit;
            var c=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            c.Freeze();palette[hex]=c;return c;
        }
        public static T Space<T>(this T x,double l,double t=0,double r=0,double b=0) where T:FrameworkElement {
            x.Margin=new Thickness(l,t,r,b);return x;
        }
        public static T Tip<T>(this T x,string hint) where T:FrameworkElement {
            x.ToolTip=new TextBlock { Text=hint,TextWrapping=TextWrapping.Wrap,MaxWidth=480 };
            AutomationProperties.SetName(x,hint);
            return x;
        }
        public static void Visible(this UIElement x,bool on) { x.Visibility=on?Visibility.Visible:Visibility.Collapsed; }
        public static T Place<T>(T c,Panel p,int col=0,int row=0) where T:UIElement {
            Grid.SetColumn(c,col);Grid.SetRow(c,row);p.Children.Add(c);return c;
        }
        static GridLength GL(string s) {return (GridLength)new GridLengthConverter().ConvertFromInvariantString(s);}
        public static Grid GridOf(string columns,string rows="*") {
            var g=new Grid();
            foreach(var s in columns.Split(',')) g.ColumnDefinitions.Add(new ColumnDefinition { Width=GL(s) });
            foreach(var s in rows.Split(',')) g.RowDefinitions.Add(new RowDefinition { Height=GL(s) });
            return g;
        }
        public static StackPanel H(params UIElement[] contents) {
            var p=new StackPanel { Orientation=Orientation.Horizontal, VerticalAlignment=VerticalAlignment.Center };
            foreach(var e in contents)p.Children.Add(e);
            return p;
        }
        public static TextBlock Txt(string s, double size=14, string fg=Ink,bool bold=false) {
            return new TextBlock { Text=s,FontSize=size,Foreground=B(fg),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
                VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis };
        }
        public static TextBlock Glyph(string g,double size=16,string color=null) {
            var t=new TextBlock { Text=g,FontSize=size,FontFamily=new FontFamily("Segoe MDL2 Assets"),VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center };
            if(color!=null)t.Foreground=B(color);return t;
        }
        public static Border Box(UIElement c,string bg,double r,double x,double y) {
            return new Border { Background=B(bg),CornerRadius=new CornerRadius(r),Padding=new Thickness(x,y,x,y),Child=c,VerticalAlignment=VerticalAlignment.Center };
        }
        public static Button Btn(string caption, Action act,string style=null,string glyph=null) {
            var b=new Button();
            if(style!=null)b.Style=(Style)Application.Current.FindResource(style);
            if(glyph!=null) {
                var icon=Glyph(glyph,caption==""?16:14);
                b.Content=caption==""?(object)icon:H(icon.Space(0,0,7,0),new TextBlock { Text=caption,VerticalAlignment=VerticalAlignment.Center });
            } else b.Content=caption;
            AutomationProperties.SetName(b,caption);
            if(act!=null)b.Click+=(s,e)=>act();
            return b;
        }
        public static Button IconBtn(string glyph,string name,Action act) {
            var b=Btn("",act,"clear",glyph).Tip(name); b.Width=34;b.Height=34;b.Padding=new Thickness(0);return b;
        }
        public static TextBox Input(string name,string text="",int max=2048) {
            var t=new TextBox { Text=text??"",MaxLength=max };
            AutomationProperties.SetName(t,name);return t;
        }
        public static ComboBox Combo(string label) {
            var b=new ComboBox { MinHeight=36 };AutomationProperties.SetName(b,label);return b;
        }
        public static Border Rule() {return new Border { Height=1,Background=B(Line) };}
        public static TextBlock Label(string s) {return Txt(s,13.5,Ink,true).Space(0,0,0,6);}
        public static StackPanel Field(string label, FrameworkElement control) {
            var p=new StackPanel(); p.Children.Add(Label(label));p.Children.Add(control);return p;
        }
        public static void Error(Window owner,string message) {
            MessageBox.Show(owner,message,"QuickCmd",MessageBoxButton.OK,MessageBoxImage.Warning);
        }
        public static bool Ask(Window owner,string text,string title) {
            return MessageBox.Show(owner,text,title+" · QuickCmd",MessageBoxButton.YesNo,MessageBoxImage.Question,
                MessageBoxResult.No)==MessageBoxResult.Yes;
        }
        static ImageSource sharedIcon;
        public static ImageSource AppIcon() {
            if(sharedIcon!=null)return sharedIcon;
            using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("QuickCmd.ico")){
                var f=new IconBitmapDecoder(s,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames;
                sharedIcon=f.OrderByDescending(x=>x.PixelWidth).First();sharedIcon.Freeze();return sharedIcon;
            }
        }
        public static void FocusLater(Control c) {
            c.Dispatcher.BeginInvoke(new Action(()=>{ if(c.IsVisible){ c.Focus(); Keyboard.Focus(c); } }),DispatcherPriority.Input);
        }
    }

    class Sheet:Window {
        protected readonly Grid Layout;
        protected readonly StackPanel Actions;
        protected readonly Border Body, Footer;
        protected readonly Grid TitleBar;
        public Sheet(Window owner,string caption,double w,bool home=false) {
            if(owner!=null)Owner=owner;
            Title=home?"QuickCmd":caption+" · QuickCmd"; Icon=Ui.AppIcon();
            FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI");FontSize=14;
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
            FontWeight=FontWeights.Normal; SnapsToDevicePixels=true;UseLayoutRounding=true;
            Foreground=Ui.B(Ui.Ink); Background=Ui.B(home?"#F7F9FC":"#FFFFFF");
            WindowStyle=WindowStyle.None;ResizeMode=home?ResizeMode.CanMinimize:ResizeMode.NoResize;
            WindowStartupLocation=owner==null?WindowStartupLocation.CenterScreen:WindowStartupLocation.CenterOwner;
            WindowChrome.SetWindowChrome(this,new WindowChrome {
                CaptionHeight=0,GlassFrameThickness=new Thickness(0),
                ResizeBorderThickness=new Thickness(0),CornerRadius=new CornerRadius(0),UseAeroCaptionButtons=false });
            ShowInTaskbar=home;
            Width=Math.Min(w,SystemParameters.WorkArea.Width-20);
            MaxHeight=Math.Max(300,SystemParameters.WorkArea.Height-18);
            SizeToContent=SizeToContent.Height;
            Layout=Ui.GridOf("*","Auto,*,Auto");
            Content=new Border { Child=Layout, BorderBrush=Ui.B("#C8D3E2"),BorderThickness=new Thickness(1) };
            TitleBar=Ui.Place(Ui.GridOf("Auto,*,Auto,Auto").Space(20,0,12,0),Layout);
            TitleBar.Height=home?66:62;
            TitleBar.Background=Brushes.Transparent;
            TitleBar.MouseLeftButtonDown+=(s,e)=>{if(e.ButtonState==MouseButtonState.Pressed) DragMove();};
            if(home)Ui.Place(new Image { Source=Icon, Width=33,Height=33 },TitleBar);
            Ui.Place(Ui.Txt(caption,home?21:19,Ui.Ink,true).Space(home?9:1),TitleBar,1);
            Actions=Ui.Place(Ui.H().Space(0,0,10,0),TitleBar,2);
            var sys=Ui.Place(Ui.H(),TitleBar,3);
            if(home)sys.Children.Add(Ui.IconBtn("\uE921","最小化",()=>WindowState=WindowState.Minimized));
            sys.Children.Add(Ui.IconBtn("\uE8BB","关闭",Close));
            Body=Ui.Place(new Border(),Layout,0,1);
            Footer=Ui.Place(new Border { BorderThickness=new Thickness(0,1,0,0), BorderBrush=Ui.B(Ui.Line) },Layout,0,2);
            if(!home) KeyDown+=(s,e)=>{if(e.Key==Key.Escape && !e.Handled){e.Handled=true;Close();}};
        }
        protected void Buttons(string okText,Action ok,string hint) {
            var row=Ui.GridOf("*,Auto,Auto").Space(22,13,22,14);
            Ui.Place(Ui.Txt(hint,12.5,Ui.Quiet),row);
            Ui.Place(Ui.Btn("取消",Close).Space(8,0,8),row,1).MinWidth=80;
            Ui.Place(Ui.Btn(okText,ok,"primary"),row,2).MinWidth=90;
            Footer.Child=row;
        }
        protected void Scrolled(UIElement p) {
            Body.Child=new ScrollViewer { Content=p, VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false };
        }
    }
}
