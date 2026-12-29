using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QuickCmd;

// In-process layout and view tests. Nothing is dispatched to an external application.
internal static class ViewTests {
    static int tests;
    static T Field<T>(object view,string name) {
        return (T)view.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(view);
    }
    static void Check(bool condition,string test) {
        if(!condition)throw new InvalidOperationException("FAIL "+test);
        tests++;Console.WriteLine("OK "+test);
    }
    static void Paint(FrameworkElement element,string path) {
        var bmp=new RenderTargetBitmap((int)element.ActualWidth*2,(int)element.ActualHeight*2,192,192,PixelFormats.Pbgra32);
        var background=new DrawingVisual();
        using(var dc=background.RenderOpen())
            dc.DrawRectangle(Ui.B("#E4EAF3"),null,new Rect(0,0,element.ActualWidth,element.ActualHeight));
        bmp.Render(background);
        bmp.Render(element);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using(var stream=File.Create(path))encoder.Save(stream);
    }
    static IEnumerable<T> Find<T>(DependencyObject el) where T:DependencyObject {
        if(el is T)yield return (T)el;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(el);i++)
            foreach(var child in Find<T>(VisualTreeHelper.GetChild(el,i)))yield return child;
    }
    static void Settle(Window win) {
        win.UpdateLayout();
        win.Dispatcher.Invoke(DispatcherPriority.ContextIdle,new Action(()=>{}));
        win.UpdateLayout();
    }
    static void Visit(MenuWindow home,ListBox list,int i) {
        list.SelectedIndex=i;
        list.ScrollIntoView(list.SelectedItem);
        Settle(home);
        var row=(ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(i);
        var target=(Entry)list.Items[i];
        Check(row!=null && row.Tag==target && list.SelectedItem==target &&
            Find<TextBlock>(row).Any(x=>x.Text==target.Name) &&
            Find<Button>(row).Any(x=>System.Windows.Automation.AutomationProperties.GetName(x).Contains(target.Name)),
            "container, selection, label and action agree at "+i);
    }
    static void InDialog(Window dialog,Action action,bool accepted) {
        dialog.WindowStartupLocation=WindowStartupLocation.Manual;
        dialog.Left=-20000;dialog.Top=2;dialog.ShowActivated=false;dialog.ShowInTaskbar=false;
        Exception error=null;
        dialog.ContentRendered+=(s,e)=>{
            try { action(); }
            catch(Exception ex) {error=ex;}
            finally {if(dialog.IsVisible)dialog.Close();}
        };
        bool? result=dialog.ShowDialog();
        if(error!=null)throw new Exception("Dialog test failed",error);
        if((result==true)!=accepted)throw new Exception("Unexpected dialog result for "+dialog.Title);
    }
    static void Press(Window dialog,string caption) {
        var button=Find<Button>(dialog).Single(b=>b.Content as string==caption);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    static void VerifyChanges(MenuWindow owner,string seed) {
        var folder=Path.Combine(seed,"dialog");
        Directory.CreateDirectory(folder);
        File.Copy(Path.Combine(seed,"commands.json"),Path.Combine(folder,"commands.json"));
        var store=new Store(folder);
        var lib=store.Load();
        var create=new Editor(owner,lib,new Entry(),-1,folder,store.Save);
        InDialog(create,()=>{
            Press(create,"保存");
            Check(Field<TextBlock>(create,"alert").IsVisible && store.Load().Commands.Count==1,"empty editor stays open, no write");
            Field<TextBox>(create,"name").Text="测试 甲";
            Field<ComboBox>(create,"group").Text="分组甲";
            Field<Button[]>(create,"modes")[3].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Field<TextBox>(create,"target").Text="echo hello>should-not-exist.txt";
            Press(create,"保存");
        },true);
        var result=store.Load().Commands.Last();
        Check(result.Name=="测试 甲" && result.Kind=="cmd" && result.Group=="分组甲" && result.Confirm && !result.Admin,"new named command saved with new group");
        Check(!File.Exists(Path.Combine(folder,"should-not-exist.txt")),"saving a command does not run it");
        var edit=new Editor(owner,lib,result.Copy(),1,folder,store.Save);
        InDialog(edit,()=>{
            Field<TextBox>(edit,"name").Text=lib.Commands[0].Name;
            Press(edit,"保存");
            Check(Field<TextBlock>(edit,"alert").IsVisible && store.Load().Commands.Last().Name=="测试 甲","duplicate rejected without writing");
            Field<TextBox>(edit,"name").Text="改名 乙";
            Field<CheckBox>(edit,"pin").IsChecked=true;
            Press(edit,"保存");
        },true);
        var edited=store.Load();
        Check(edited.Commands.Count==2 && edited.Commands[1].Name=="改名 乙" && edited.Commands[1].Pin,"rename and pin survive reload");
        var cancel=new Editor(owner,lib,edited.Commands[1].Copy(),1,folder,store.Save);
        InDialog(cancel,()=>{
            Field<TextBox>(cancel,"name").Text="取消编辑";
            Press(cancel,"取消");
        },false);
        Check(store.Load().Commands[1].Name=="改名 乙","cancel edit retains saved name");
        var direct=new Editor(owner,lib,new Entry {Kind="run",Target="notepad \"文档 A.txt\""},-1,folder,store.Save);
        InDialog(direct,()=>{
            Check(Field<TextBox>(direct,"target").Text=="notepad \"文档 A.txt\"","run input retained when saving as a shortcut");
            Field<TextBox>(direct,"name").Text="文本编辑器";
            Press(direct,"保存");
        },true);
        var saved=store.Load().Commands.Last();
        Check(saved.Kind=="run" && saved.Target=="notepad \"文档 A.txt\"" && saved.Confirm && !saved.Admin,"named run command persists with confirmation and normal permissions");
        var groups=new Groups(owner,lib,store.Save);
        InDialog(groups,()=>{
            Field<TextBox>(groups,"input").Text="新增分类";
            Press(groups,"保存");
        },true);
        Check(store.Load().Groups.Last()=="新增分类","manage categories writes pending group");
        var preview=new Preview(owner,result,Runner.Plan(folder,result));
        InDialog(preview,()=>{
            Check(Find<TextBlock>(preview).Any(x=>x.Text.Contains("should-not-exist.txt")),"confirmation displays actual command");
            Press(preview,"取消");
        },false);
        Check(!File.Exists(Path.Combine(folder,"should-not-exist.txt")),"cancelled preview has no execution effect");
    }
    static void VerifyLayout(MenuWindow win,string seed,string outPath) {
        var menu=Field<WindowLayout>(win,"layout");
        double w=win.Width,h=win.Height;
        Check(win.AllowsTransparency && w<=369 && h<=305,"compact window including shadow");
        Check(Find<System.Windows.Controls.Primitives.Thumb>(win).Count(b=>b.Parent is Grid && b.Opacity==0)>=8,"resize handles on four edges and corners");
        menu.Zoom(-100);Settle(win);
        Check(menu.Percent==80 && win.Width<w && win.Height<h,"smaller proportional zoom and lower limit");
        Check(Field<TextBox>(win,"query").ActualWidth>300 && Field<Button>(win,"direct").ActualWidth>=43,"input and run controls at smallest zoom");
        menu.Zoom(100);Settle(win);
        Check(menu.Percent==150 && win.ActualWidth<=SystemParameters.WorkArea.Width && win.ActualHeight<=SystemParameters.WorkArea.Height,"upper zoom limit inside work area");
        menu.Reset();Settle(win);
        Check(menu.Percent==100 && Math.Abs(win.Width-w)<1 && Math.Abs(win.Height-h)<1,"one click reset");
        var loc=DesktopArea.Fit(new Rect(-1600,70,1600,880),484,242,-1600,950);
        Check(loc.Left==-1600 && loc.Bottom==950,"bottom left on monitor with negative origin and top toolbar");
        var clamped=DesktopArea.Fit(new Rect(42,0,1240,690),484,242,1250,780);
        Check(clamped.Right==1282 && clamped.Bottom==690,"clamp to work area after resize");
        var little=DesktopArea.Fit(new Rect(0,0,360,212),484,242,0,212);
        Check(little.Width==360 && little.Height==212,"extremely small desktop bounds");
        string settings=Path.Combine(seed,"preferences-test.json");
        var p=new WindowPrefs{Width=409,Height=271,Zoom=90};
        Check(p.Write(settings) && WindowPrefs.Read(settings).Zoom==90 && WindowPrefs.Read(settings).Width==409,"size and zoom survive reopen");
        p.Zoom=110;
        Check(p.Write(settings) && WindowPrefs.Read(settings).Height==271 && WindowPrefs.Read(settings).Zoom==110,"replace previous dimensions");
        string json=File.ReadAllText(settings);
        Check(!json.Contains("command") && !json.Contains("query") && !json.Contains("Target") && json.Length<100,"only size preferences persisted");
        File.WriteAllText(settings,"bad preferences");
        Check(WindowPrefs.Read(settings).Zoom==100 && File.ReadAllText(settings)=="bad preferences","corrupt settings ignored without changing the file");
        p.Width=-400;p.Zoom=888;p.Write(settings);
        Check(WindowPrefs.Read(settings).Width==352,"out of range dimensions ignored");
        var script=RunLine.Plan("notepad \"test.txt\"");
        var raw=new Preview(win,new Entry{Name="直接运行",Kind="run",Target="notepad",Admin=true},script);
        InDialog(raw,()=>{
            Check(Find<TextBlock>(raw).Any(t=>t.Text.Contains("管理员")),"elevated launch has a dedicated confirmation");
            Press(raw,"取消");
        },false);
    }
    static void Verify(string seed,string outPath) {
        var store=new Store(seed);var model=store.Load();
        var compact=new MenuWindow(store,model){WindowStartupLocation=WindowStartupLocation.Manual,Left=-20000,Top=1,ShowActivated=false,ShowInTaskbar=false};
        compact.Show();Settle(compact);
        Check(compact.Width<=369 && compact.Height<=167,"compact one-item size");
        Paint((FrameworkElement)compact.Content,Path.Combine(outPath,"compact.png"));
        Field<TextBox>(compact,"query").Text="notepad";Settle(compact);
        Paint((FrameworkElement)compact.Content,Path.Combine(outPath,"typed.png"));
        var compactLayout=Field<WindowLayout>(compact,"layout");
        Check(Field<TextBox>(compact,"query").ActualHeight<=35 && Field<TextBox>(compact,"query").FontSize<=13,"compact direct input");
        Check(Field<StackPanel>(compact,"empty").ActualHeight<=Field<Grid>(compact,"results").ActualHeight+1,"empty action fits the one-row viewport");
        compactLayout.Zoom(-20);Settle(compact);
        Check(compact.Width<=300 && compact.Height<=137,"single entry fits at 80 percent");
        compactLayout.Reset();Settle(compact);
        compact.Close();
        model.Groups.Add("常用工具");
        model.Commands.Add(new Entry {Name="打开下载文件夹",Kind="folder",Group="常用工具",Target=@"%USERPROFILE%\Downloads"});
        model.Commands.Add(new Entry {Name="查看网络配置",Kind="cmd",Group="系统维护",Target="ipconfig /all",KeepOpen=true});
        model.Commands.Add(new Entry {Name="访问项目主页",Kind="url",Group="常用工具",Target="https://github.com/angery1/QuickCmd"});
        var win=new MenuWindow(store,model){WindowStartupLocation=WindowStartupLocation.Manual,Left=-20000,Top=1,ShowActivated=false,ShowInTaskbar=false};
        win.Show();Settle(win);
        var list=Field<ListBox>(win,"list");var q=Field<TextBox>(win,"query");
        Check(list.Items.Count==4 && ((Entry)list.SelectedItem).Pin,"preset selected");
        Check(win.ActualWidth<=SystemParameters.WorkArea.Width && win.ActualHeight<=SystemParameters.WorkArea.Height,"fits desktop");
        Paint((FrameworkElement)win.Content,Path.Combine(outPath,"preview.png"));
        VerifyLayout(win,seed,outPath);
        Check(!Field<Button>(win,"direct").IsEnabled,"empty input cannot run a direct launch");
        q.Text="iPad 连接";Settle(win);
        Check(list.Items.Count==1 && ((Entry)list.Items[0]).Name.Contains("USB") && list.SelectedIndex==-1,"search across name");
        Check(Field<Button>(win,"direct").IsEnabled && MenuWindow.WantsInput(q.Text,list.SelectedIndex),"typed command takes priority over a matching saved entry");
        list.SelectedIndex=0;
        Check(!MenuWindow.WantsInput(q.Text,list.SelectedIndex),"explicit selection takes precedence");
        q.Text="无结果";Settle(win);
        Check(list.Items.Count==0 && list.SelectedItem==null && Field<StackPanel>(win,"empty").IsVisible,"no matches cannot run stale selection");
        q.Text="";Settle(win);
        Action<string> chooseFilter=caption=>{
            var choice=win.FilterOptions().Items.OfType<MenuItem>().Single(mi=>
                System.Windows.Automation.AutomationProperties.GetName(mi)==caption);
            choice.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Settle(win);
        };
        chooseFilter("常用工具");
        Check(list.Items.Count==2 && list.Items.Cast<Entry>().All(e=>e.Group=="常用工具"),"category filter");
        chooseFilter("只看置顶");
        Check(list.Items.Count==0 && Field<StackPanel>(win,"empty").IsVisible,"combine category and pin filter");
        chooseFilter("全部分类");
        Check(list.Items.Count==1,"pinned only");
        chooseFilter("全部命令");
        Check(list.Items.Count==4,"all after pinned");
        for(int i=0;i<1000;i++)model.Commands.Add(new Entry {Name="Item "+i,Kind="file",Target="dummy.txt"});
        q.Text="Item";Settle(win);
        Check(list.Items.Count==1000,"1000 synthetic items");
        Paint((FrameworkElement)win.Content,Path.Combine(outPath,"longlist.png"));
        foreach(int i in new[]{0,1,20,500,999,10,952,0})Visit(win,list,i);
        var layout=Field<WindowLayout>(win,"layout");
        foreach(var zoom in new[]{80,90,100,110,120,130,140,150}){
            layout.Zoom(zoom-layout.Percent);
            Settle(win);
            Visit(win,list,999);Visit(win,list,0);
            Check(layout.Percent==zoom && win.ActualHeight<=SystemParameters.WorkArea.Height,"scroll and fit at "+zoom+" percent");
        }
        layout.Reset();Settle(win);
        Check(Enumerable.Range(0,list.Items.Count).Count(i=>list.ItemContainerGenerator.ContainerFromIndex(i)!=null)<24,"bounded number of visual rows");
        for(int j=0;j<16;j++){q.Text="Item 9";Settle(win);q.Text="Item";Settle(win);}
        Visit(win,list,901);
        q.Text="Item 999";Settle(win);
        Check(list.Items.Count==1 && ((Entry)list.Items[0]).Name=="Item 999" && list.SelectedIndex==-1,"selection reset after filtering");
        var editor=new Editor(win,model.Copy(),new Entry(),-1,store.Root,lib=>{throw new Exception("editor must not write");}){
            WindowStartupLocation=WindowStartupLocation.Manual,Left=-20000,Top=2,ShowActivated=false,ShowInTaskbar=false};
        editor.Show();Settle(editor);
        var choices=Field<Button[]>(editor,"modes");
        Paint((FrameworkElement)editor.Content,Path.Combine(outPath,"edit-file.png"));
        Check(choices.Length==7 && Field<CheckBox>(editor,"confirm").IsChecked==true && Field<CheckBox>(editor,"admin").IsChecked==false,"seven modes, normal user by default");
        for(int i=0;i<choices.Length;i++){
            choices[i].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Settle(editor);
            Check(choices[i].ActualWidth>=35 && choices[i].IsVisible,"compact mode button "+i);
            if(i==6) {
                Paint((FrameworkElement)editor.Content,Path.Combine(outPath,"edit-run.png"));
                Check(editor.ActualWidth<=447 && editor.ActualHeight<=356,"direct editor fits compact sheet");
            }
            Check((i!=1 && i!=2)==Field<CheckBox>(editor,"admin").IsVisible &&
                (i==0 || i==5)==Field<FrameworkElement>(editor,"arguments").IsVisible &&
                (i==0 || i==1 || i==5)==Field<Button>(editor,"browse").IsVisible,
                "fields and permission for "+Labels.Kinds[i]);
        }
        editor.Close();
        VerifyChanges(win,seed);
        win.Close();
    }
    [STAThread] public static int Main(string[] args) {
        try {
            Display.Configure();
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
            using(var f=Assembly.GetExecutingAssembly().GetManifestResourceStream("Theme.xaml"))
                app.Resources=(ResourceDictionary)XamlReader.Load(f);
            Verify(args[0],args[1]);app.Shutdown();
            Console.WriteLine("PASS "+tests);
            return 0;
        } catch(Exception e){Console.Error.WriteLine(e.ToString());return 1;}
    }
}
