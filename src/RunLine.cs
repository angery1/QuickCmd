using System;
using System.Diagnostics;
using System.IO;

namespace QuickCmd {
    // One Windows Shell target plus its original argument string. Never infer a command interpreter.
    internal static class RunLine {
        public const int MaxLength=8191;
        static readonly string[] ExecutableExtensions={
            ".exe",".com",".cmd",".bat",".msc",".cpl",".lnk",".scr",".pif"
        };
        static bool Protocol(string value) {
            int i=value.IndexOf(':');
            return i>1 && Uri.CheckSchemeName(value.Substring(0,i));
        }
        static string Resolve(string value,string home) {
            if(value=="." || value==".." || value.StartsWith(@".\") || value.StartsWith(@"..\") ||
               value.StartsWith("./") || value.StartsWith("../"))
                return Path.GetFullPath(Path.Combine(home,value));
            if(value.StartsWith(@"\") && !value.StartsWith(@"\\"))
                return Path.GetFullPath(Path.Combine(Path.GetPathRoot(home),value.TrimStart('\\')));
            if(value.Length==2 && value[1]==':' && Char.IsLetter(value[0]))return value+@"\";
            if(value.Length>2 && value[1]==':' && value[2]!='\\' && value[2]!='/')
                throw new InvalidDataException("请输入包含盘符和反斜杠的完整路径。");
            return value;
        }
        static bool PathLike(string s) {
            return s.StartsWith(@"\") || s.StartsWith("./") || s.StartsWith("../") ||
                   s.StartsWith(@".\") || s.StartsWith(@"..\") ||
                   (s.Length>=2 && s[1]==':' && Char.IsLetter(s[0]));
        }
        // Keep an existing full path together. For an unquoted path with arguments, split
        // after a runnable file name, never at the first space inside Program Files.
        static int Split(string line,string home) {
            int space=line.IndexOf(' ');
            if(space<0)return line.Length;
            if(!PathLike(line))return space;
            if(!line.StartsWith(@"\\") && line.IndexOf('"')<0) {
                string full=Resolve(line,home);
                if(File.Exists(full) || Directory.Exists(full))return line.Length;
            }
            for(int i=space;i!=-1;i=line.IndexOf(' ',i+1)) {
                if(line[i-1]==' ')continue;
                foreach(string ext in ExecutableExtensions)
                    if(i>=ext.Length && String.Compare(line,i-ext.Length,ext,0,ext.Length,StringComparison.OrdinalIgnoreCase)==0)
                        return i;
            }
            return line.Length;
        }
        public static ProcessStartInfo Plan(string input,bool admin=false) {
            string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if(String.IsNullOrEmpty(home))home=Environment.SystemDirectory;
            var raw=Labels.OneLine(input,"要运行的命令或路径",MaxLength,false);
            string line=Protocol(raw)?raw:Environment.ExpandEnvironmentVariables(raw);
            line=Labels.OneLine(line,"展开后的命令",32700,false);
            string target,args="";
            if(line[0]=='"') {
                int close=line.IndexOf('"',1);
                if(close<0 || (close+1<line.Length && line[close+1]!=' '))
                    throw new InvalidDataException("请用一对英文双引号包住路径，参数放在引号外，中间留空格。");
                target=line.Substring(1,close-1);
                args=line.Substring(close+1).TrimStart();
            } else if(Protocol(line) || line.StartsWith("::{")) {
                target=line;
            } else {
                int split=Split(line,home);
                target=line.Substring(0,split);
                args=line.Substring(split).TrimStart();
            }
            if(String.IsNullOrWhiteSpace(target) || target.Contains("\"") || target.StartsWith(@"\\.\"))
                throw new InvalidDataException("请检查程序名或文件路径。路径中的引号需要成对出现。");
            var request=new ProcessStartInfo{UseShellExecute=true,WorkingDirectory=home,WindowStyle=ProcessWindowStyle.Normal};
            if(target.StartsWith("www.",StringComparison.OrdinalIgnoreCase))target="https://"+target;
            if(Protocol(target) || target.StartsWith("::{")) {
                if(admin || args.Length!=0)throw new InvalidDataException("网址和系统位置不支持额外参数或管理员模式。");
                if(target.StartsWith("shell:",StringComparison.OrdinalIgnoreCase) || target.StartsWith("::{")) {
                    request.FileName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
                    request.Arguments="\""+target+"\"";
                } else request.FileName=target;
                return request;
            }
            request.FileName=Resolve(target,home);
            request.Arguments=args;
            if(admin)request.Verb="runas";
            return request;
        }
    }
}
