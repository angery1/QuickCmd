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
using System.Windows.Threading;
using System.Diagnostics;

[assembly: AssemblyTitle("QuickCmd")]
[assembly: AssemblyProduct("QuickCmd")]
[assembly: AssemblyDescription("本地快捷命令菜单")]
[assembly: AssemblyVersion("1.2.1.0")]
[assembly: AssemblyFileVersion("1.2.1.0")]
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
        public const string Ink="#1D1D1F", Quiet="#666973", Blue="#006DEA", Line="#E3E4E9", Muted="#777A83", White="#FFFFFF";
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
        public static FrameworkElement Folder(string ink) {
            return new System.Windows.Shapes.Path {
                Data=Geometry.Parse("M 1.5,5 Q 1.5,3 3.5,3 L 7.4,3 L 9.6,5.4 H 16.5 Q 18.5,5.4 18.5,7.4 V 15 Q 18.5,17 16.5,17 H 3.5 Q 1.5,17 1.5,15 Z M 2,8 H 18"),
                Width=15,Height=13,Stretch=Stretch.Fill,Stroke=B(ink),StrokeThickness=1.3,
                StrokeLineJoin=PenLineJoin.Round,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center
            };
        }
        public static Border Box(UIElement c,string bg,double r,double x,double y) {
            return new Border { Background=B(bg),CornerRadius=new CornerRadius(r),Padding=new Thickness(x,y,x,y),Child=c,VerticalAlignment=VerticalAlignment.Center };
        }
        public static Button Btn(string caption, Action act,string style=null,string glyph=null) {
            var b=new Button();
            if(style!=null)b.Style=(Style)Application.Current.FindResource(style);
            if(glyph!=null) {
                var icon=Glyph(glyph,13);
                b.Content=caption==""?(object)icon:H(icon.Space(0,0,4,0),new TextBlock { Text=caption,VerticalAlignment=VerticalAlignment.Center });
            } else b.Content=caption;
            AutomationProperties.SetName(b,caption);
            if(act!=null)b.Click+=(s,e)=>act();
            return b;
        }
        public static Button IconBtn(string glyph,string name,Action act) {
            var b=Btn("",act,"clear",glyph).Tip(name); b.Width=23;b.Height=24;b.MinHeight=22;b.Padding=new Thickness(0);return b;
        }
        public static TextBox Input(string name,string text="",int max=2048) {
            var t=new TextBox { Text=text??"",MaxLength=max };
            AutomationProperties.SetName(t,name);return t;
        }
        public static ComboBox Combo(string label) {
            var b=new ComboBox { MinHeight=29 };AutomationProperties.SetName(b,label);return b;
        }
        public static Border Rule() {return new Border { Height=1,Background=B(Line) };}
        public static TextBlock Label(string s) {return Txt(s,12,Ink,true).Space(0,0,0,4);}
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
        protected readonly Grid Surface;
        protected readonly Button zoomDot;
        Button Traffic(string color,string glyph,string hint,Action action) {
            var b=Ui.Btn(glyph,action,"traffic").Tip(hint);
            b.Background=Ui.B(color);
            return b;
        }
        public Sheet(Window owner,string caption,double w,bool home=false) {
            if(owner!=null)Owner=owner;
            Title=home?"QuickCmd":caption+" · QuickCmd";Icon=Ui.AppIcon();
            FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");
            FontSize=12.5;
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
            FontWeight=FontWeights.Normal;SnapsToDevicePixels=true;UseLayoutRounding=true;
            Foreground=Ui.B(Ui.Ink);Background=Brushes.Transparent;
            WindowStyle=WindowStyle.None;AllowsTransparency=true;
            ResizeMode=home?ResizeMode.CanMinimize:ResizeMode.NoResize;
            WindowStartupLocation=owner==null?WindowStartupLocation.Manual:WindowStartupLocation.CenterOwner;
            ShowInTaskbar=home;
            Width=Math.Min(w+16,SystemParameters.WorkArea.Width-20);
            MaxHeight=Math.Max(240,SystemParameters.WorkArea.Height-18);
            SizeToContent=SizeToContent.Height;
            Surface=new Grid {Background=home?Ui.B("#01000000"):Brushes.Transparent};
            Content=Surface;
            // Keep the shadow off the interactive visual tree to avoid re-blurring on cursor movement.
            var shadow=new Border {CornerRadius=new CornerRadius(16),Background=Ui.B("#FAFAFC"),
                IsHitTestVisible=false,Margin=new Thickness(9),
                Effect=new System.Windows.Media.Effects.DropShadowEffect {BlurRadius=9,ShadowDepth=2,
                    Direction=270,Opacity=.23,Color=Color.FromRgb(23,28,41)}};
            Surface.Children.Add(shadow);
            Layout=Ui.GridOf("*","Auto,*,Auto");
            var wash=new LinearGradientBrush(Color.FromRgb(253,253,255),Color.FromRgb(242,243,247),90);
            wash.Freeze();
            Surface.Children.Add(new Border {Child=Layout,CornerRadius=new CornerRadius(15),Background=wash,
                Margin=new Thickness(8),BorderThickness=new Thickness(1),BorderBrush=Ui.B("#D9DBE1")});
            TitleBar=Ui.Place(Ui.GridOf("*,Auto,*").Space(9,0,9,0),Layout);
            TitleBar.Height=home?32:37;
            TitleBar.Background=Brushes.Transparent;
            TitleBar.MouseLeftButtonDown+=(s,e)=>{if(e.ButtonState==MouseButtonState.Pressed)DragMove();};
            var sys=Ui.Place(Ui.H(),TitleBar);
            sys.HorizontalAlignment=HorizontalAlignment.Left;
            sys.Children.Add(Traffic("#FF6059","\uE8BB","关闭",Close));
            if(home) {
                sys.Children.Add(Traffic("#FFBD44","\uE921","最小化",()=>WindowState=WindowState.Minimized));
                zoomDot=Traffic("#28C840","\uE740","放大或恢复窗口",null);
                sys.Children.Add(zoomDot);
            }
            var heading=Ui.Place(Ui.H(),TitleBar,1);
            if(home)heading.Children.Add(new Image {Source=Icon,Width=15,Height=15,Margin=new Thickness(0,0,5,0)});
            heading.Children.Add(Ui.Txt(caption,home?12.5:14,"#242426",true));
            Actions=Ui.Place(Ui.H(),TitleBar,2);
            Actions.HorizontalAlignment=HorizontalAlignment.Right;
            Body=Ui.Place(new Border(),Layout,0,1);
            Footer=Ui.Place(new Border(),Layout,0,2);
            if(!home) {
                KeyDown+=(s,e)=>{if(e.Key==Key.Escape && !e.Handled){e.Handled=true;Close();}};
                var parent=owner as MenuWindow;
                double ratio=parent==null?1:Math.Min(1.25,parent.ViewScale);
                ratio=Math.Min(ratio,(SystemParameters.WorkArea.Width-38)/w);
                Layout.LayoutTransform=new ScaleTransform(ratio,ratio);
                Width=w*ratio+16;
                SizeChanged+=(s,e)=>{
                    if(!IsLoaded || !ShowActivated || owner==null || !e.HeightChanged)return;
                    Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
                        if(IsVisible && owner.IsVisible)DesktopArea.Place(this,DesktopArea.Current(owner),false,owner);
                    }));
                };
                Loaded+=(s,e)=>{
                    if(!ShowActivated || owner==null)return;
                    var screen=DesktopArea.Current(owner);
                    double dpi=DesktopArea.Dpi(this);
                    MaxHeight=Math.Max(160,screen.WorkingArea.Height/dpi-16);
                    double fit=Math.Min(ratio,(screen.WorkingArea.Width/dpi-36)/w);
                    if(fit<ratio) {Layout.LayoutTransform=new ScaleTransform(fit,fit);Width=w*fit+16;}
                    UpdateLayout();
                    DesktopArea.Place(this,screen,false,owner);
                };
            }
        }
        protected void Buttons(string okText,Action ok,string hint) {
            var row=Ui.GridOf("*,Auto,Auto").Space(15,6,15,12);
            Ui.Place(Ui.Txt(hint,11,Ui.Quiet),row);
            Ui.Place(Ui.Btn("取消",Close).Space(8,0,8),row,1).MinWidth=60;
            Ui.Place(Ui.Btn(okText,ok,"primary"),row,2).MinWidth=68;
            Footer.Child=row;
        }
        protected void Scrolled(UIElement p) {
            Body.Child=new ScrollViewer { Content=p, VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false };
        }
    }
}
