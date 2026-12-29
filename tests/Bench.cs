using QuickCmd;
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Threading;

// Compile only in the benchmark executable. No input injection, real commands or user profiles.
internal static class Bench {
    static readonly Stopwatch timer=Stopwatch.StartNew();
    static Process proc;
    static MenuWindow home;
    static int size;
    static double first,ws,privateMb;
    static TimeSpan cpu;
    static T Field<T>(string name) {
        return (T)typeof(MenuWindow).GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(home);
    }
    static void Later(int ms,Action act) {
        var delay=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(ms)};
        delay.Tick+=(s,e)=>{delay.Stop();act();};
        delay.Start();
    }
    static double Mb(long n){return n/1048576.0;}
    static void Sample() {
        proc.Refresh(); ws=Mb(proc.WorkingSet64);privateMb=Mb(proc.PrivateMemorySize64);
        cpu=proc.TotalProcessorTime;
        Later(2000,Search);
    }
    static void Search() {
        proc.Refresh();var idle=(proc.TotalProcessorTime-cpu).TotalMilliseconds;
        var edit=Field<TextBox>("query");
        var list=Field<ListBox>("list");
        var watch=Stopwatch.StartNew();
        foreach(string t in new[]{"Row","missing","01",""}) {
            edit.Text=t;home.UpdateLayout();
            if(list.Items.Count!=(t=="missing"?0:t=="01"?Enumerable.Range(0,size).Count(x=>x.ToString("D5").Contains("01")):size))
                throw new Exception("search count mismatch");
        }
        double elapsed=watch.Elapsed.TotalMilliseconds;
        int realized=Enumerable.Range(0,size).Count(i=>list.ItemContainerGenerator.ContainerFromIndex(i)!=null);
        list.SelectedIndex=size-1;list.ScrollIntoView(list.SelectedItem);home.UpdateLayout();
        list.SelectedIndex=0;list.ScrollIntoView(list.SelectedItem);home.UpdateLayout();
        proc.Refresh();
        Console.WriteLine(String.Format(CultureInfo.InvariantCulture,
            "N={0} firstMs={1:F1} privateMiB={2:F1} workMiB={3:F1} idleCpuMs2s={4:F2} filter4Ms={5:F1} realized={6} peakMiB={7:F1}",
            size, first, privateMb, ws, idle, elapsed, realized, Mb(proc.PeakWorkingSet64)));
        home.Close();
    }
    [STAThread] public static int Main(string[] args) {
        timer.Start(); size=int.Parse(args[0]);
#if DISPLAY
        Display.Configure();
#endif
        var app=new Application { ShutdownMode=ShutdownMode.OnMainWindowClose };
        using(var f=Assembly.GetExecutingAssembly().GetManifestResourceStream("Theme.xaml"))
            app.Resources=(ResourceDictionary)XamlReader.Load(f);
        var store=new Store(Path.GetFullPath(args[1]));
        Library lib=store.Load();
        lib.Commands.Clear();
        for(int i=0;i<size;i++)lib.Commands.Add(new Entry {Name="Row "+i.ToString("D5"),Kind="file",Target="sample.cmd",Note="本地操作",Pin=i==0});
        home=new MenuWindow(store,lib) {WindowStartupLocation=WindowStartupLocation.Manual,Left=-20000,Top=2,ShowActivated=false,ShowInTaskbar=false};
        bool measured=false;
        home.ContentRendered+=(s,e)=>{
            if(measured)return;
            measured=true;first=timer.Elapsed.TotalMilliseconds;proc=Process.GetCurrentProcess();Later(500,Sample);
        };
        return app.Run(home);
    }
}
