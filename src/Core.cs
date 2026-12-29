using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace QuickCmd {
    [DataContract]
    public sealed class Entry {
        [DataMember(Order=0,IsRequired=true)] public string Name { get; set; }
        [DataMember(Order=1)] public string Group { get; set; }
        [DataMember(Order=2,IsRequired=true)] public string Kind { get; set; }
        [DataMember(Order=3,IsRequired=true)] public string Target { get; set; }
        [DataMember(Order=4)] public string Arguments { get; set; }
        [DataMember(Order=5)] public string Directory { get; set; }
        [DataMember(Order=6)] public string Note { get; set; }
        [DataMember(Order=7)] public bool Pin { get; set; }
        [DataMember(Order=8)] public bool Confirm { get; set; }
        [DataMember(Order=9)] public bool Admin { get; set; }
        [DataMember(Order=10)] public bool KeepOpen { get; set; }

        [OnDeserializing]
        void SetDefaults(StreamingContext context) { Confirm=true; }

        public Entry() {
            Name = Group = Target = Arguments = Directory = Note = "";
            Kind = "file";
            Confirm = true;
        }

        public Entry Copy() { return (Entry)MemberwiseClone(); }
        public bool IsShell { get { return Kind == "cmd" || Kind == "ps"; } }
        public string Summary() {
            return String.IsNullOrWhiteSpace(Note) ? Target + (Arguments == "" ? "" : " " + Arguments) : Note;
        }
        public bool Matches(string[] words) {
            foreach(string w in words) {
                if(Name.IndexOf(w,StringComparison.OrdinalIgnoreCase)<0 &&
                   Target.IndexOf(w,StringComparison.OrdinalIgnoreCase)<0 &&
                   Note.IndexOf(w,StringComparison.OrdinalIgnoreCase)<0 &&
                   Group.IndexOf(w,StringComparison.OrdinalIgnoreCase)<0 &&
                   Arguments.IndexOf(w,StringComparison.OrdinalIgnoreCase)<0 &&
                   Labels.Type(Kind).IndexOf(w,StringComparison.OrdinalIgnoreCase)<0) return false;
            }
            return true;
        }
    }
    static class Labels {
        public static readonly string[] Kinds = { "file", "folder", "url", "cmd", "ps", "python", "run" };
        public static readonly string[] Names = { "程序、文件或脚本", "文件夹", "网址", "CMD 命令", "PowerShell 命令", "Python 脚本", "直接运行" };
        public static string Type(string k) {
            var i = Array.IndexOf(Kinds, k);
            return i == -1 ? "未知" : Names[i];
        }
        public const string Other = "未分类";
        public static bool Same(string x, string y) { return String.Equals(x,y,StringComparison.OrdinalIgnoreCase); }
        public static string GroupName(string g) { return String.IsNullOrEmpty(g) ? Other : g; }
        public static string OneLine(string value, string field, int n, bool blank) {
            var s=(value ?? "").Trim();
            if (!blank && s.Length==0) throw new InvalidDataException("请填写"+field+"。");
            if(s.Length>n) throw new InvalidDataException(field+"最多可填 "+n+" 个字符。");
            if(s.Any(c=>Char.IsControl(c))) throw new InvalidDataException(field+"不能包含换行符或控制字符。");
            return s;
        }
        public static string CleanGroup(string value) {
            string s=OneLine(value,"分类名称",26,false);
            if(new[]{"全部分类","全部命令",Other,"已置顶"}.Any(x=>Same(x,s))) throw new InvalidDataException("请换一个分类名称，这个名称由菜单使用。");
            return s;
        }
    }
    [DataContract]
    public sealed class Library {
        [DataMember(Order=0,IsRequired=true)] public int Version { get; set; }
        [DataMember(Order=1,IsRequired=true)] public List<string> Groups { get; set; }
        [DataMember(Order=2,IsRequired=true)] public List<Entry> Commands { get; set; }

        public Library() { Version=1; Groups=new List<string>(); Commands=new List<Entry>(); }
        public Library Copy() {
            return new Library { Version=Version, Groups=Groups.ToList(), Commands=Commands.Select(c=>c.Copy()).ToList() };
        }
        public void Validate() {
            if (Version!=1 || Groups==null || Commands==null) throw new InvalidDataException("命令清单的格式或版本不正确。");
            var groupSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for(int i=0;i<Groups.Count;i++) {
                Groups[i]=Labels.CleanGroup(Groups[i]);
                if(!groupSet.Add(Groups[i])) throw new InvalidDataException("这个分类已经存在。");
            }
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(Entry e in Commands) {
                if(e==null || !Labels.Kinds.Contains(e.Kind)) throw new InvalidDataException("发现不支持的命令类型。");
                e.Name=Labels.OneLine(e.Name,"名称",72,false);
                if(!names.Add(e.Name)) throw new InvalidDataException("已有同名命令，请换个名称。");
                e.Group=Labels.OneLine(e.Group,"分类名称",26,true);
                if(e.Group!="" && !Groups.Contains(e.Group)) throw new InvalidDataException("请先创建分类「"+e.Group+"」。");
                e.Arguments=Labels.OneLine(e.Arguments,"参数",4096,true);
                e.Directory=Labels.OneLine(e.Directory,"工作目录",2048,true);
                e.Note=Labels.OneLine(e.Note,"备注",240,true);
                e.Target=Labels.OneLine(e.Target,e.IsShell?"命令":"目标",e.Kind=="run"?RunLine.MaxLength:e.IsShell?7200:2048,false);
                if(e.Kind=="url") Runner.Url(e.Target);
                if((e.Kind=="folder" || e.Kind=="url") && (e.Admin || e.Arguments!="")) throw new InvalidDataException("文件夹和网址不支持管理员模式或额外参数。");
                if(e.Kind=="run" && (e.Arguments!="" || e.Directory!="" || e.KeepOpen))throw new InvalidDataException("请把直接运行的程序和参数写在同一行。");
                if(e.Admin) e.Confirm=true;
            }
        }
        public void ChangeGroup(int index, string value) {
            if(index<0 || index>=Groups.Count) throw new InvalidDataException("未找到分类。");
            var old=Groups[index];
            if(value=="") Groups.RemoveAt(index);
            else {
                value=Labels.CleanGroup(value);
                if(Groups.Where((g,i)=>i!=index).Any(g=>Labels.Same(g,value))) throw new InvalidDataException("这个分类已经存在。");
                Groups[index]=value;
            }
            foreach(var item in Commands.Where(c=>c.Group==old)) item.Group=value;
        }
        public IEnumerable<Entry> Filter(string query, string group, bool pinned) {
            var words=(query??"").Split(new[]{' ','\t','　'},StringSplitOptions.RemoveEmptyEntries);
            foreach(Entry c in Commands)
                if(c.Pin && (group==null || c.Group==group) && c.Matches(words))yield return c;
            if(pinned)yield break;
            foreach(Entry c in Commands)
                if(!c.Pin && (group==null || c.Group==group) && c.Matches(words))yield return c;
        }
    }
    // Command library edits use a new model and are committed atomically.
    sealed class Store {
        public readonly string Root;
        public readonly string Config;
        public readonly string Backup;
        string snapshot;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false,true);
        public Store(string root) {
            Root=Path.GetFullPath(root);
            Config=Path.Combine(Root,"commands.json");
            Backup=Path.Combine(Root,"commands.bak.json");
        }
        static DataContractJsonSerializer Serializer() {
            return new DataContractJsonSerializer(typeof(Library));
        }
        internal static string Format(Library model) {
            model.Validate();
            using(var stream=new MemoryStream()) {
                using(var writer=JsonReaderWriterFactory.CreateJsonWriter(stream,Utf8,false,true,"  ")) {
                    Serializer().WriteObject(writer,model);
                    writer.Flush();
                }
                if(stream.Length>15999990)throw new InvalidDataException("命令清单过大，未保存。");
                return Utf8.GetString(stream.GetBuffer(),0,(int)stream.Length)+Environment.NewLine;
            }
        }
        string ReadCurrent() {
            var f = new FileInfo(Config);
            if(!f.Exists) throw new FileNotFoundException("找不到 commands.json。请把清单与 QuickCmd.exe 放在同一文件夹中。");
            if(f.Length>16000000) throw new InvalidDataException("命令清单过大。");
            if((f.Attributes & FileAttributes.ReparsePoint)!=0) throw new InvalidDataException("命令清单必须是本文件夹里的普通文件。");
            return File.ReadAllText(Config,Utf8);
        }
        public Library Load() {
            string data=ReadCurrent();
            Library lib;
            using(var stream=new MemoryStream(Utf8.GetBytes(data)))
                lib=(Library)Serializer().ReadObject(stream);
            if(lib==null)throw new InvalidDataException("命令清单为空或无法读取。");
            lib.Validate();
            snapshot=data;
            return lib;
        }
        public void CheckCurrent() {
            if(ReadCurrent()!=snapshot) throw new IOException("清单已在其他窗口修改。为避免覆盖，请退出编辑，按 Ctrl+R 重新载入后再操作。");
        }
        public void Save(Library lib) {
            string output=Format(lib);
            string temp=Path.Combine(Root,".quick-"+Guid.NewGuid().ToString("N")+".tmp");
            // A session-local lock only serializes concurrent writes. No process stays resident.
            using(var mutex=new Mutex(false,@"Local\QuickCmd_63A0980C_Save")) {
                bool locked=false;
                try {
                    try { locked=mutex.WaitOne(2000); } catch(AbandonedMutexException) { locked=true; }
                    if(!locked) throw new IOException("另一个窗口正在保存，请稍后再试。");
                    CheckCurrent();
                    if(output==snapshot) return;
                    if(File.Exists(Backup)&&(File.GetAttributes(Backup)&FileAttributes.ReparsePoint)!=0) throw new IOException("备份文件不能是链接。");
                    byte[] body=Utf8.GetBytes(output);
                    using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                        stream.Write(body,0,body.Length); stream.Flush(true);
                    }
                    CheckCurrent();
                    File.Replace(temp,Config,Backup,true);
                    snapshot=output;
                } finally {
                    if(locked) mutex.ReleaseMutex();
                    try { if(File.Exists(temp)) File.Delete(temp); } catch(IOException) { }
                }
            }
        }
    }
    static class Runner {
        internal static string Url(string s) {
            Uri uri;
            if(!Uri.TryCreate(s,UriKind.Absolute,out uri) || (uri.Scheme!="https" && uri.Scheme!="http") ||
               String.IsNullOrEmpty(uri.Host) || s.Contains("\r") || s.Contains("\n"))
                throw new InvalidDataException("请填写以 https:// 或 http:// 开头的完整网址。");
            return uri.AbsoluteUri;
        }
        internal static string CleanPath(string input) {
            var s=(input??"").Trim();
            if(s.Length>1 && s[0]=='"' && s[s.Length-1]=='"') s=s.Substring(1,s.Length-2);
            if(s.Contains("\"")) throw new InvalidDataException("路径中有多余的引号。程序参数请单独填在「参数」栏。");
            return s;
        }
        public static string FullPath(string root,string path) {
            string p=Environment.ExpandEnvironmentVariables(CleanPath(path));
            if(p.StartsWith(@"\\.\") || p.StartsWith(@"\\?\") || (p.Length>1 && p[1]==':' && (p.Length<3 || !(p[2]=='\\' || p[2]=='/'))))
                throw new InvalidDataException("请使用完整盘符路径或相对路径。");
            return Path.GetFullPath(Path.Combine(root,p));
        }
        static string Quote(string path) { return "\""+path+"\""; }
        // Quote one argument using the normal Windows argv rules, including backslashes before quotes.
        static string Arg(string s) {
            var result=new StringBuilder("\""); int back=0;
            foreach(char c in s) {
                if(c=='\\') { back++; continue; }
                if(c=='"') { result.Append('\\',2*back+1).Append('"'); back=0; continue; }
                result.Append('\\',back).Append(c); back=0;
            }
            return result.Append('\\',2*back).Append('"').ToString();
        }
        static string Python() {
            var list=(Environment.GetEnvironmentVariable("PATH")??"").Split(';');
            foreach(string exe in new[]{"python.exe","py.exe"}) foreach(string path in list) {
                var d=path.Trim().Trim('"');
                if(String.IsNullOrWhiteSpace(d) || !Path.IsPathRooted(d) || d.IndexOf("WindowsApps",StringComparison.OrdinalIgnoreCase)>=0) continue;
                var target=Path.Combine(d,exe);
                if(File.Exists(target)) return target;
            }
            throw new FileNotFoundException("找不到 Python。可以改用程序类型，直接指定 python.exe 并将脚本路径填入参数。");
        }
        public static ProcessStartInfo Plan(string baseDir,Entry entry) {
            if(entry.Kind=="run")return RunLine.Plan(entry.Target,entry.Admin);
            var c=entry.Copy();
            string sys=Environment.SystemDirectory;
            string ps=Path.Combine(sys,@"WindowsPowerShell\v1.0\powershell.exe");
            var start=new ProcessStartInfo { UseShellExecute=true, WorkingDirectory=baseDir, WindowStyle=ProcessWindowStyle.Normal };
            if(c.Kind=="url") {
                start.FileName=Url(c.Target); return start;
            }
            if(c.Admin) start.Verb="runas";
            if(c.Directory!="") {
                start.WorkingDirectory=FullPath(baseDir,c.Directory);
                if(!Directory.Exists(start.WorkingDirectory)) throw new DirectoryNotFoundException("找不到工作目录，请编辑后再运行。\n"+start.WorkingDirectory);
            }
            var keepArg=c.KeepOpen?" /k ":" /c ";
            var psOptions="-NoLogo -NoProfile "+(c.KeepOpen?"-NoExit ":"");
            if(c.Kind=="cmd") {
                start.FileName=Path.Combine(sys,"cmd.exe");
                start.Arguments="/d /s"+keepArg+Quote(c.Target);
            } else if(c.Kind=="ps") {
                start.FileName=ps;
                start.Arguments=psOptions+"-Command "+Arg(c.Target);
            } else {
                var target=FullPath(baseDir,c.Target);
                if(c.Kind=="folder") {
                    if(!Directory.Exists(target)) throw new DirectoryNotFoundException("找不到文件夹，请编辑目标路径。\n"+target);
                    start.FileName=target; start.Verb="open"; return start;
                }
                if(c.Kind!="file" && c.Kind!="python") throw new InvalidDataException("不支持该命令类型。");
                if(!File.Exists(target)) throw new FileNotFoundException("找不到目标文件，请编辑路径后再运行。\n"+target);
                if(c.Directory=="") start.WorkingDirectory=Path.GetDirectoryName(target);
                var ext=Path.GetExtension(target).ToLowerInvariant();
                var args=String.IsNullOrWhiteSpace(c.Arguments)?"":" "+c.Arguments;
                if(c.Kind=="python" || ext==".py") {
                    if(ext!=".py" && ext!=".pyw") throw new InvalidDataException("请选择 .py 或 .pyw 文件。");
                    var py=Python();
                    if(c.KeepOpen) {
                        start.FileName=Path.Combine(sys,"cmd.exe");
                        start.Arguments="/d /s /k "+Quote(Quote(py)+" "+Quote(target)+args);
                    } else {
                        start.FileName=py; start.Arguments=Quote(target)+args;
                    }
                } else if(ext==".cmd" || ext==".bat") {
                    if(target.Contains("%")) throw new InvalidDataException("批处理路径中不能包含百分号。");
                    start.FileName=Path.Combine(sys,"cmd.exe");
                    start.Arguments="/d /s"+keepArg+Quote(Quote(target)+args);
                } else if(ext==".ps1") {
                    start.FileName=ps; start.Arguments=psOptions+"-File "+Quote(target)+args;
                } else {
                    if(c.Admin && ext!=".exe") throw new InvalidDataException("只有程序和受支持的脚本可选管理员模式。");
                    start.FileName=target; start.Arguments=c.Arguments;
                }
            }
            return start;
        }
        public static void Execute(ProcessStartInfo plan) {
            var started=Process.Start(plan);
            if(started!=null) started.Dispose();
        }
    }
}
