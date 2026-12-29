using QuickCmd;
using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Diagnostics;

class Tests {
    static int total;
    static void Assert(bool ok,string label) {
        if(!ok)throw new Exception("FAILED "+label);
        Console.WriteLine("OK "+label);total++;
    }
    static void Fails(Action action,string label) {
        bool failed=false;
        try {action();}catch(Exception) {failed=true;}Assert(failed,label);
    }
    static int Run(ProcessStartInfo info) {
        if(!String.IsNullOrEmpty(info.Verb)) throw new Exception("Unexpected verb");
        info.WindowStyle=ProcessWindowStyle.Hidden;
        using(var p=Process.Start(info)) {
            if(!p.WaitForExit(17000)) throw new Exception("Test command timeout");
            return p.ExitCode;
        }
    }
    static int Main(string[] args) {
      try{
        string dir=Path.Combine(Path.GetFullPath(args[0]),"演示 A - "+Guid.NewGuid().ToString("N").Substring(0,7));
        System.IO.Directory.CreateDirectory(dir);
        foreach(string fn in new[]{"commands.json","GlideX-USB.cmd"})File.Copy(Path.Combine(args[1],fn),Path.Combine(dir,fn));
        var store=new Store(dir);
        var initial=store.Load();
        var ipad=initial.Commands.Single();
        Assert(ipad.Name=="恢复 iPad USB 连接" && ipad.Pin && !ipad.Admin && ipad.Target=="GlideX-USB.cmd","preset label, pin and permission");
        var p=Runner.Plan(dir,ipad);
        Assert(p.Arguments.Contains("GlideX-USB.cmd\"\"")&&p.WorkingDirectory==dir,"portable relative script resolves with spaces");
        var chk=ipad.Copy();chk.Arguments="--check";
        var checkPlan=Runner.Plan(dir,chk);
        if(!checkPlan.Arguments.EndsWith(" --check\""))throw new Exception("refusing to run without --check");
        int status=Run(checkPlan);Console.WriteLine("Read-only status "+status);
        Assert(status==0||status==2||status==3,"original iPad check-only invocation");
        var doc=initial.Copy();
        doc.Groups.Add("我的文件");
        doc.Commands.Add(new Entry { Name="使用 PDF – 资料", Kind="folder",Target=dir,Group="我的文件",Note="查找文件" });
        doc.Commands.Add(new Entry { Name="计算", Kind="cmd",Target="echo 2 + 3", Pin=true });
        store.Save(doc);
        Assert(File.Exists(store.Backup) && File.ReadAllText(store.Backup).Contains("恢复 iPad") && !File.ReadAllText(store.Backup).Contains("我的文件"),"first save retains previous data");
        doc=store.Load();
        Assert(doc.Commands.Count==3 && doc.Filter("PdF 查找",null,false).Single().Group=="我的文件","Chinese, multiple terms, reload");
        Assert(doc.Filter("",null,true).Count()==2 && doc.Filter("USB","系统维护",true).Count()==1,"pin and group filter");
        Assert(doc.Filter("",null,false).Last().Kind=="folder","stable ordering");
        doc.ChangeGroup(1,"文档");
        Assert(doc.Commands[1].Group=="文档","category rename applies");
        doc.ChangeGroup(1,"");
        Assert(doc.Commands[1].Group=="" && doc.Commands.Count==3,"removing category leaves its items intact");
        var stale=new Store(dir);var second=stale.Load();doc.Commands[1].Name="新名称";store.Save(doc);
        Fails(()=>stale.Save(second),"concurrent stale write prevented");
        Assert(store.Load().Commands[1].Name=="新名称","new name persisted");
        var dup=doc.Copy();dup.Commands.Add(ipad.Copy());
        Fails(()=>store.Save(dup),"duplicate name rejected");
        Fails(()=>Runner.Plan(dir,new Entry {Kind="file",Target="missing.cmd"}),"missing file blocked");
        Fails(()=>Runner.Plan(dir,new Entry {Kind="url",Target="file://sandbox/example"}),"non-web scheme refused");
        Assert(Runner.Plan(dir,new Entry {Kind="url",Target="https://example.org/"}).FileName=="https://example.org/","web plan only");
        Assert(Runner.Plan(dir,doc.Commands[1]).FileName==dir,"folder plan only");
        var elevate=doc.Commands[2].Copy();elevate.Admin=true;elevate.Confirm=false;
        var demo=new Library();demo.Commands.Add(elevate);demo.Validate();
        Assert(elevate.Confirm && Runner.Plan(dir,elevate).Verb=="runas","admin request always asks first, plan only");
        var cmd=new Entry { Kind="cmd",Target="echo ok>\"test cmd.out\"" };
        Assert(Run(Runner.Plan(dir,cmd))==0 && File.ReadAllText(Path.Combine(dir,"test cmd.out")).Trim()=="ok","real CMD, quoted file name");
        var ps=new Entry {Kind="ps",Target="[IO.File]::WriteAllText((Join-Path $pwd 'test ps.out'), \"中文 Hello\")"};
        Assert(Run(Runner.Plan(dir,ps))==0 && File.ReadAllText(Path.Combine(dir,"test ps.out"))=="中文 Hello","real PowerShell with Chinese text and quotes");
        string pyFile=Path.Combine(dir,"测试 文件.py");
        File.WriteAllText(pyFile,"import sys\nwith open('python.out','w',encoding='utf-8') as f: f.write(sys.argv[1])\n",new UTF8Encoding(false));
        var py=new Entry {Kind="python", Target="测试 文件.py", Arguments="\"两个 字段\""};
        Assert(Run(Runner.Plan(dir,py))==0 && File.ReadAllText(Path.Combine(dir,"python.out"))=="两个 字段","real Python, quoted Chinese argument");
        File.WriteAllText(Path.Combine(dir,"arg file.cmd"),"@echo off\r\necho %~1>batch.out\r\n",Encoding.ASCII);
        Assert(Run(Runner.Plan(dir,new Entry { Kind="file",Target="arg file.cmd",Arguments="\"a b\"" }))==0 && File.ReadAllText(Path.Combine(dir,"batch.out")).Trim()=="a b","real CMD file, argument with spaces");
        Assert(!Runner.Plan(dir,new Entry {Kind="cmd",Target="echo hello",KeepOpen=true}).Arguments.Contains("/c "),"console persistence option");
        var appOpt=new Entry{Kind="file",Target="%SystemRoot%\\System32\\where.exe",Arguments="cmd.exe"};
        Assert(Run(Runner.Plan(dir,appOpt))==0,"launch local application without changes");
        var safeDefaults=new Entry();
        Assert(safeDefaults.Confirm && !safeDefaults.Admin && !safeDefaults.KeepOpen,"safe defaults");
        Fails(()=>Labels.OneLine(" \t ","name",32,false),"blank name");
        Fails(()=>Labels.OneLine("first\nsecond","argument",64,true),"multiline arguments");
        Fails(()=>Labels.OneLine(new string('a',73),"name",72,false),"long name");
        Fails(()=>Labels.CleanGroup("未分类"),"reserved group name");
        Fails(()=>Runner.CleanPath("\"sample.cmd\" extra"),"quoted target with parameters mixed in");
        Assert(Runner.CleanPath("\"file name\"")=="file name","quoted file name");
        Fails(()=>Runner.FullPath(dir,@"C:relative"),"ambiguous drive-relative path");
        Fails(()=>Runner.Plan(dir,new Entry{Kind="folder",Target="not-a-folder"}),"missing folder");
        Fails(()=>Runner.Plan(dir,new Entry{Kind="cmd",Target="echo ok",Directory="absent"}),"missing working directory");
        Fails(()=>Runner.Plan(dir,new Entry{Kind="url",Target="example.org"}),"missing URL scheme");
        Fails(()=>Runner.Plan(dir,new Entry{Kind="url",Target="mailto:example@example.org"}),"external non-web protocol");
        Fails(()=>Runner.Plan(dir,new Entry{Kind="python",Target="commands.json"}),"wrong script type");
        Fails(()=>Runner.Plan(dir,new Entry{Kind="file",Target="commands.json",Admin=true}),"no admin for documents");
        Fails(()=>Runner.Plan(dir,new Entry{Kind="unknown",Target="commands.json"}),"unsupported kind");
        var quoted=doc.Copy();quoted.Commands[1].Name="研讨会 \"A & B\" 🌿";quoted.Commands[1].Note="文字 · 中文 \u03bc \u03c0";
        store.Save(quoted);
        Assert(store.Load().Commands[1].Name==quoted.Commands[1].Name && store.Load().Commands[1].Note==quoted.Commands[1].Note,"Unicode and quotes round trip");
        var shape=doc.Copy();shape.Groups.Add("系统维护");
        Fails(()=>shape.Validate(),"duplicate group");
        var dangling=doc.Copy();dangling.Commands[0].Group="missing";
        Fails(()=>dangling.Validate(),"dangling group");
        var folders=doc.Copy();folders.Commands[1].Admin=true;
        Fails(()=>folders.Validate(),"privileged folder entry blocked");
        var keep=Runner.Plan(dir,new Entry{Kind="ps",Target="Get-Date",KeepOpen=true});
        Assert(keep.Arguments.Contains("-NoProfile")&&keep.Arguments.Contains("-NoExit"),"retain PowerShell window without profiles");
        File.WriteAllText(Path.Combine(dir,"script.ps1"),"Write-Output 'hello'",Encoding.ASCII);
        var psFile=Runner.Plan(dir,new Entry{Kind="file",Target="script.ps1",Arguments="one"});
        Assert(psFile.Arguments.Contains("-File ") && !psFile.Arguments.Contains("-ExecutionPolicy"),"PowerShell file respects system policy");
        string extraDir=Path.Combine(dir,"working dir");
        Directory.CreateDirectory(extraDir);
        var extra=new Entry {Kind="cmd",Target="echo ok>test.out",Directory="working dir"};
        var plan=Runner.Plan(dir,extra);
        Assert(!File.Exists(Path.Combine(extraDir,"test.out")) && plan.WorkingDirectory==extraDir,"planning has no execution side effect");
        Assert(Run(plan)==0 && File.Exists(Path.Combine(extraDir,"test.out")),"working directory honored");
        string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var direct=RunLine.Plan("  cmd /d /c echo run-ok>\""+Path.Combine(dir,"run test.txt")+"\"  ");
        Assert(direct.UseShellExecute && direct.FileName=="cmd" && direct.WorkingDirectory==home,"single run with no extension and profile working directory");
        Assert(Run(direct)==0 && File.ReadAllText(Path.Combine(dir,"run test.txt")).Trim()=="run-ok","Windows Shell actually ran cmd with Chinese and spaced output path");
        var directPs=RunLine.Plan("powershell -NoLogo -NoProfile -NonInteractive -Command \"exit 19\"");
        Assert(Run(directPs)==19,"Windows Shell resolved PowerShell and preserved exit code");
        var sys=RunLine.Plan(@"%SystemRoot%\System32\where.exe cmd.exe");
        Assert(Path.IsPathRooted(sys.FileName) && Run(sys)==0,"system environment variable and executable");
        Assert(Run(RunLine.Plan("where cmd.exe"))==0,"Windows Shell resolved a console utility");
        var quotedFile=RunLine.Plan("\""+Path.Combine(dir,"arg file.cmd")+"\" \"two words\"");
        Assert(quotedFile.FileName==Path.Combine(dir,"arg file.cmd") && quotedFile.Arguments=="\"two words\"","quoted batch keeps argument boundary");
        quotedFile.WorkingDirectory=dir;
        Assert(Run(quotedFile)==0 && File.ReadAllText(Path.Combine(dir,"batch.out")).Trim()=="two words","Windows Shell launched a quoted script");
        Assert(RunLine.Plan(dir).FileName==dir,"folder path with spaces");
        Assert(RunLine.Plan(Path.Combine(dir,"test cmd.out")).FileName==Path.Combine(dir,"test cmd.out"),"full document path with spaces");
        var rawPath=RunLine.Plan(Path.Combine(dir,"arg file.cmd")+" \"a b\"");
        Assert(rawPath.FileName==quotedFile.FileName && rawPath.Arguments=="\"a b\"","unquoted local program path with spaces");
        Assert(RunLine.Plan(@"C:\Program Files\Demo App\demo.exe --name ""a b""").FileName==@"C:\Program Files\Demo App\demo.exe","do not split Program Files into wrong executable");
        Assert(RunLine.Plan("notepad \"my file.txt\"").Arguments=="\"my file.txt\"","program name plus quoted argument");
        Assert(RunLine.Plan("control printers").Arguments=="printers" && RunLine.Plan("services.msc").FileName=="services.msc","Control Panel and MMC");
        Assert(RunLine.Plan("ms-settings:display").FileName=="ms-settings:display","settings URI plan only");
        Assert(RunLine.Plan("shell:Common Startup").Arguments=="\"shell:Common Startup\"","shell namespace with spaces");
        Assert(RunLine.Plan("https://example.org/x%20y?k=1&v=2").FileName=="https://example.org/x%20y?k=1&v=2","URL preserved as one target");
        Assert(RunLine.Plan(@"\\example.invalid\shared folder\report.txt").FileName==@"\\example.invalid\shared folder\report.txt","UNC path parsed without network access");
        Assert(RunLine.Plan(".").FileName==home && RunLine.Plan(@"\").FileName==Path.GetPathRoot(home),"profile and current drive root");
        Assert(RunLine.Plan("%USERPROFILE%").FileName==home,"profile variable");
        Assert(RunLine.Plan("cmd",true).Verb=="runas" && RunLine.Plan("cmd").Verb=="","elevate only on explicit request, never launched");
        Fails(()=>RunLine.Plan("https://example.org",true),"no elevated URL");
        Fails(()=>RunLine.Plan("  "),"blank direct command");
        Fails(()=>RunLine.Plan("cmd\r\ncalc"),"multiple commands on separate lines blocked");
        Fails(()=>RunLine.Plan("\"missing quote"),"missing closing quote");
        Fails(()=>RunLine.Plan("\"one.exe\"two"),"missing argument separator");
        Fails(()=>RunLine.Plan("\"\" any"),"empty quoted filename");
        Fails(()=>RunLine.Plan("C:relative"),"ambiguous drive-relative direct command");
        var savedRun=new Entry {Kind="run",Name="运行示例",Target="notepad \"文档 1.txt\""};
        var runLib=new Library();runLib.Commands.Add(savedRun);store.Save(runLib);
        var runSaved=store.Load().Commands.Single();
        Assert(runSaved.Target==savedRun.Target && runSaved.Confirm && Runner.Plan(dir,runSaved).FileName=="notepad","saved launch line retains original spelling and confirmation");
        savedRun.Arguments="/extra";
        Fails(()=>runLib.Validate(),"no hidden second set of arguments on a saved launch line");
        var stress=new Library();
        for(int i=0;i<1000;i++)stress.Commands.Add(new Entry{Name="压力测试 "+i,Kind="cmd",Target="echo "+i,Pin=i%2==0,Arguments="",Note="标记"});
        store.Save(stress);
        var current=store.Load();
        Assert(current.Commands.Count==1000 && current.Commands.Last().Name=="压力测试 999","1000 real entries saved and reloaded");
        Assert(current.Filter("标记",null,true).Count()==500 && !current.Filter("missing",null,false).Any(),"large list filter");
        var same=File.GetLastWriteTimeUtc(store.Config);
        store.Save(current);
        Assert(File.GetLastWriteTimeUtc(store.Config)==same,"no write on unchanged data");
        string backupState=File.ReadAllText(store.Backup);
        using(var reader=new FileStream(store.Config,FileMode.Open,FileAccess.Read,FileShare.Read))
            Fails(()=>store.Save(doc),"locked configuration preserved");
        Assert(store.Load().Commands.Count==1000 && File.ReadAllText(store.Backup)==backupState,"locked save cannot lose previous data");
        string good=File.ReadAllText(store.Config);
        foreach(var invalid in new[]{"{}","null","[]","{\"Version\":1,\"Groups\":[]}","{\"Version\":2,\"Groups\":[],\"Commands\":[]}","{\"Version\":1,\"Groups\":[],\"Commands\":[null]}"}) {
            File.WriteAllText(store.Config,invalid, new UTF8Encoding(false));
            Fails(()=>store.Load(),"invalid or unsupported list refused");
        }
        File.WriteAllText(store.Config,"{\"Version\":1,\"Groups\":[],\"Commands\":[{\"Name\":\"A\",\"Target\":\"data.txt\",\"Kind\":\"file\"}]}",new UTF8Encoding(true));
        Assert(store.Load().Commands.Single().Confirm,"missing confirm defaults to true with UTF-8 BOM");
        File.WriteAllText(store.Config,good,new UTF8Encoding(false));store.Load();
        doc.Commands.Clear();store.Save(doc);
        Assert(store.Load().Commands.Count==0 && File.Exists(Path.Combine(dir,"GlideX-USB.cmd")),"deleting entries preserves target and empty list");
        File.WriteAllText(store.Config,"bad_json");
        Fails(()=>store.Load(),"damaged JSON rejected");
        Assert(File.ReadAllText(store.Config)=="bad_json"&&!System.IO.Directory.GetFiles(dir,"*.tmp").Any(),"invalid config not overwritten, no temporary files");
        Console.WriteLine("PASS "+total);return 0;
      }catch(Exception ex) {Console.Error.WriteLine(ex.ToString());return 1;}
    }
}
