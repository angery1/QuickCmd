using System;
using System.Windows;
using System.Linq;
using System.IO;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Input;
using System.Diagnostics;
using Microsoft.Win32;

namespace QuickCmd {
    sealed class Editor:Sheet {
        readonly TextBox name, target,args, note, work;
        readonly ComboBox group;
        readonly Button[] modes=new Button[7];
        int selectedType;
        readonly CheckBox pin,confirm,admin,keep;
        readonly Button browse;
        readonly TextBlock targetLabel,help,alert;
        readonly FrameworkElement arguments, working;
        readonly string root;
        readonly Library library;
        readonly int index;
        readonly Action<Library> commit;
        public string SavedName {get;private set;}
        string Current { get { return Labels.Kinds[selectedType]; } }
        static CheckBox Check(string text,bool val) {
            return new CheckBox { Content=text,IsChecked=val,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,3,11,5) };
        }
        public Editor(Window owner,Library library,Entry draft,int index, string root,Action<Library> save)
            :base(owner,index<0?"新建命令":"编辑命令",544) {
            this.library=library;this.index=index;this.root=root;commit=save;
            var panel=new StackPanel().Space(22,1,22,6);Scrolled(panel);
            var first=Ui.GridOf("3*,2*").Space(0,0,0,11);panel.Children.Add(first);
            name=Ui.Input("命令名称",draft.Name,72);group=Ui.Combo("分类，可直接输入新名称");
            group.IsEditable=true;group.IsTextSearchEnabled=false;
            group.Items.Add(Labels.Other);foreach(var g in library.Groups)group.Items.Add(g);
            group.Text=Labels.GroupName(draft.Group);
            Ui.Place(Ui.Field("命令名称",name).Space(0,0,12),first);
            Ui.Place(Ui.Field("分类 · 可输入新名称",group),first,1);
            selectedType=Array.IndexOf(Labels.Kinds,draft.Kind);
            var kinds=Ui.GridOf("*,*,*,*,*,*,*,*,*,*,*,*","Auto,Auto");
            string[] captions={"程序或文件","文件夹","网址","CMD 命令","PowerShell","Python","直接运行"};
            string[] glyphs={"\uE8A5","\uE8B7","\uE774","\uE756","\uE943","\uE943","\uE768"};
            for(int i=0;i<modes.Length;i++){
                int id=i;
                var b=Ui.Btn(captions[i],()=>{
                    if(selectedType==id)return;
                    selectedType=id;keep.IsChecked=Current=="cmd"||Current=="ps"||Current=="python";
                    Update();
                },null,glyphs[id]);
                if(i==1)b.Content=Ui.H(Ui.Folder(Ui.Quiet).Space(0,0,6,0),Ui.Txt("文件夹",13));
                int pos=i==6?0:i+1;
                int col=pos<4?pos*3:(pos-4)*4;
                int span=pos<4?3:4;
                b.Margin=new Thickness(col==0?0:3,pos<4?0:6,col+span==12?0:3,0);
                b.MinHeight=30;b.Height=32;b.Padding=new Thickness(2,1,2,1);b.FontSize=13;
                modes[id]=Ui.Place(b,kinds,col,pos<4?0:1);
                Grid.SetColumnSpan(b,span);
            }
            panel.Children.Add(Ui.Field("运行方式",kinds).Space(0,0,0,11));
            targetLabel=Ui.Label("文件路径");panel.Children.Add(targetLabel);
            var path=Ui.GridOf("*,Auto");panel.Children.Add(path);
            target=Ui.Place(Ui.Input("目标或命令",draft.Target,RunLine.MaxLength),path);
            browse=Ui.Place(Ui.Btn("浏览",()=>Pick(target,Current=="folder")).Space(8),path,1);browse.Height=36;
            help=Ui.Txt("",12.5,Ui.Quiet).Space(0,6,0,0);help.TextWrapping=TextWrapping.Wrap;panel.Children.Add(help);
            args=Ui.Input("参数",draft.Arguments,4096);
            arguments=Ui.Field("参数（可选）",args).Space(0,12,0,0);panel.Children.Add(arguments);
            var loc=Ui.GridOf("*,Auto");
            work=Ui.Place(Ui.Input("工作目录",draft.Directory),loc);Ui.Place(Ui.Btn("浏览",()=>Pick(work,true)).Space(8),loc,1).Height=36;
            working=Ui.Field("工作目录（可选）",loc).Space(0,12,0,0);panel.Children.Add(working);
            note=Ui.Input("备注",draft.Note,240);
            panel.Children.Add(Ui.Field("备注（可选）",note).Space(0,12,0,0));
            pin=Check("置顶",draft.Pin);
            confirm=Check("运行前确认",draft.Confirm);
            admin=Check("以管理员身份运行",draft.Admin);
            keep=Check("保留窗口",draft.KeepOpen);
            var opts=new WrapPanel().Space(0,15);
            opts.Children.Add(pin);opts.Children.Add(confirm);opts.Children.Add(admin);opts.Children.Add(keep);panel.Children.Add(opts);
            admin.Tip("只向 Windows 申请这条命令所需的权限，并在运行前预览。");
            keep.Tip("程序执行完毕后保持控制台打开，便于查看输出。");
            var msg=Ui.Txt("命令以明文保存在本地，请勿填写密码或密钥。",12.5,Ui.Quiet).Space(0,4,0,8);
            panel.Children.Add(msg);
            alert=Ui.Txt("",13,"#B43646").Space(0,2,0,9);alert.TextWrapping=TextWrapping.Wrap;alert.Visible(false);panel.Children.Add(alert);
            Buttons("保存",Accept,"Ctrl + Enter 保存");

            admin.Click+=(s,e)=>Update();
            target.TextChanged+=(s,e)=>Update();
            KeyDown+=(s,e)=>{ if(e.Key==Key.Enter && Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;Accept();} };
            ContentRendered+=(s,e)=>{Ui.FocusLater(name);name.SelectAll();};
            Update();
        }
        void Update() {
            for(int i=0;i<modes.Length;i++){
                bool on=i==selectedType;
                modes[i].Background=Ui.B(on?"#E9F3FF":"#FFFFFF");
                modes[i].Foreground=Ui.B(on?"#0065CA":Ui.Quiet);
                modes[i].BorderBrush=Ui.B(on?"#82B6FF":"#D8E0EB");
                modes[i].FontWeight=on?FontWeights.SemiBold:FontWeights.Normal;
            }
            string k=Current;
            bool file=k=="file"||k=="python", folder=k=="folder",shell=k=="cmd"||k=="ps";
            bool executable=file||shell||k=="run";
            browse.Visible(file||folder);arguments.Visible(file);working.Visible(file||shell);
            admin.Visible(executable);if(executable && admin.IsChecked==true)confirm.IsChecked=true;
            confirm.IsEnabled=!(executable&&admin.IsChecked==true);
            bool console=shell||k=="python" || (file && new[]{".bat",".cmd",".ps1",".py"}.Any(ext=>target.Text.Trim(' ','"').EndsWith(ext,StringComparison.OrdinalIgnoreCase)));
            keep.Visible(console);
            string[] titles={"文件路径","文件夹路径","网址","CMD 命令","PowerShell 命令","Python 脚本路径","运行内容"};
            string[] hints={
                "支持应用、文件、快捷方式及脚本。相对路径从 QuickCmd 所在文件夹开始。",
                "可以填写完整路径、相对路径或 %USERPROFILE% 等环境变量。",
                "请输入完整的 http:// 或 https:// 地址，运行时使用默认浏览器。",
                "填写单行命令，如 ipconfig /all。多行命令可保存为 .cmd 文件。",
                "填写单行命令，如 Get-Process。使用 Windows PowerShell，无需填写程序名。",
                "选择 .py 文件。运行时使用本机 PATH 中的 Python。",
                "像 Win + R 一样输入程序和参数，例如 notepad、cmd /k echo Hello 或 %TEMP%。"
            };
            targetLabel.Text=titles[selectedType];help.Text=hints[selectedType];
            target.MinHeight=shell?66:36;
            target.TextWrapping=shell?TextWrapping.Wrap:TextWrapping.NoWrap;
            target.MaxHeight=shell?110:36;
            target.VerticalScrollBarVisibility=shell?ScrollBarVisibility.Auto:ScrollBarVisibility.Hidden;
        }
        void Pick(TextBox t,bool folder) {
            try {
                if(folder) {
                    using(var dialog=new System.Windows.Forms.FolderBrowserDialog()) {
                        dialog.Description="选择文件夹";dialog.ShowNewFolderButton=false;
                        if(dialog.ShowDialog(new DialogOwner(new System.Windows.Interop.WindowInteropHelper(this).Handle))==System.Windows.Forms.DialogResult.OK)t.Text=dialog.SelectedPath;
                    }
                } else {
                    var dialog=new OpenFileDialog { Title="选择目标文件", CheckFileExists=true,Multiselect=false,
                        Filter=Current=="python"?"Python 脚本|*.py;*.pyw|所有文件|*.*":"所有文件|*.*|应用和脚本|*.exe;*.lnk;*.cmd;*.bat;*.ps1;*.py", DereferenceLinks=false,RestoreDirectory=true };
                    if(dialog.ShowDialog(this)==true)t.Text=dialog.FileName;
                }
            } catch(Exception ex) { Ui.Error(this,ex.Message); }
        }
        sealed class DialogOwner:System.Windows.Forms.IWin32Window {
            public IntPtr Handle {get;private set;}
            public DialogOwner(IntPtr h) { Handle=h; }
        }
        void Accept() {
            try {
                var e=new Entry { Name=name.Text.Trim(), Group=group.Text.Trim(), Kind=Current,
                    Pin=pin.IsChecked==true, Confirm=confirm.IsChecked==true, Note=note.Text.Trim(),
                    Admin=admin.Visibility==Visibility.Visible && admin.IsChecked==true,
                    KeepOpen=keep.Visibility==Visibility.Visible && keep.IsChecked==true };
                e.Name=Labels.OneLine(e.Name,"命令名称",72,false);
                string address=Labels.OneLine(target.Text,targetLabel.Text,Current=="run"?RunLine.MaxLength:e.IsShell?7200:2048,false);
                e.Target=(e.IsShell||Current=="url"||Current=="run")?address:Runner.CleanPath(address);
                if(working.Visibility==Visibility.Visible)e.Directory=Runner.CleanPath(work.Text);
                if(arguments.Visibility==Visibility.Visible)e.Arguments=args.Text.Trim();
                var copy=library.Copy();
                if(e.Group==Labels.Other)e.Group="";
                if(e.Group!="") {
                    e.Group=Labels.CleanGroup(e.Group);
                    string groupName=copy.Groups.FirstOrDefault(x=>Labels.Same(x,e.Group));
                    if(groupName==null)copy.Groups.Add(e.Group);else e.Group=groupName;
                }
                if(index==-1)copy.Commands.Add(e);else copy.Commands[index]=e;
                copy.Validate();
                // Only build a launch plan. Nothing is executed from the editor.
                Runner.Plan(root,e);
                commit(copy);
                library.Commands=copy.Commands;library.Groups=copy.Groups;
                SavedName=e.Name;DialogResult=true;
            } catch(Exception ex) {
                alert.Text=ex.Message;alert.Visible(true);alert.BringIntoView();
            }
        }
    }
    sealed class Preview:Sheet {
        public Preview(Window owner,Entry e,ProcessStartInfo plan):base(owner,"运行前确认",548) {
            var details=new StackPanel().Space(22,4,22,18);Scrolled(details);
            var title=Ui.Txt(e.Name,18,Ui.Ink,true);title.TextWrapping=TextWrapping.Wrap;details.Children.Add(title);
            if(e.Note!="") {
                var note=Ui.Txt(e.Note,14,Ui.Quiet).Space(0,7,0,0);note.TextWrapping=TextWrapping.Wrap;details.Children.Add(note);
            }
            details.Children.Add(Ui.Label("将要打开").Space(0,15,0,6));
            var content=Ui.Txt(plan.FileName+(plan.Arguments.Length>0?"\n"+plan.Arguments:""),14);
            content.TextWrapping=TextWrapping.Wrap;
            details.Children.Add(Ui.Box(content,"#F1F5FC",8,12,10));
            if(e.Kind!="folder"&&e.Kind!="url") {
                var wd=Ui.Txt("工作目录  "+plan.WorkingDirectory,12.5,Ui.Quiet).Space(0,9);
                wd.TextWrapping=TextWrapping.Wrap;details.Children.Add(wd);
            }
            if(e.Admin) {
                var why=Ui.Txt("此命令会请求 Windows 管理员权限。",14,"#96500A",true).Space(0,12);
                details.Children.Add(why);
            }
            Buttons("确认运行",()=>DialogResult=true,Labels.Type(e.Kind));
        }
    }
    sealed class Groups:Sheet {
        readonly Library lib;
        readonly StackPanel rows;
        readonly TextBox input;
        readonly Button action,reset;
        readonly Action<Library> commit;
        int editing=-1;
        bool dirty;
        public Groups(Window owner,Library l,Action<Library> save):base(owner,"管理分类",484) {
            lib=l;commit=save;
            var pane=new StackPanel().Space(21,2,21,17);Scrolled(pane);
            var field=Ui.GridOf("*,Auto,Auto").Space(0,0,0,15);
            input=Ui.Place(Ui.Input("分类名称","",26),field);
            action=Ui.Place(Ui.Btn("添加",()=>Change(),"primary").Space(9),field,1);action.Height=36;
            reset=Ui.Place(Ui.IconBtn("\uE7A7","取消本次重命名",Clear).Space(4),field,2);
            reset.Visible(false);
            action.Content="添加";

            pane.Children.Add(Ui.Label("分类名称"));pane.Children.Add(field);
            rows=new StackPanel();pane.Children.Add(rows);
            var hint=Ui.Txt("移除分类后，其中的命令会保留在「未分类」。",13,Ui.Quiet).Space(0,10);
            hint.TextWrapping=TextWrapping.Wrap;pane.Children.Add(hint);
            Buttons("保存",Save,"保存后生效");
            ContentRendered+=(s,e)=>Ui.FocusLater(input);
            input.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;Change();}};
            Paint();
        }
        void Paint() {
            rows.Children.Clear();
            foreach(var name in lib.Groups) {
                var i=lib.Groups.IndexOf(name);
                var row=Ui.GridOf("*,Auto,Auto,Auto").Space(12,6,6,6);
                Ui.Place(Ui.Txt(name,14.5,Ui.Ink,true),row);
                Ui.Place(Ui.Txt(lib.Commands.Count(x=>x.Group==name)+" 条",13,Ui.Quiet).Space(6,0,12),row,1);
                Ui.Place(Ui.IconBtn("\uE70F","重命名",()=>{editing=i;input.Text=name;action.Content="改名";reset.Visible(true);input.SelectAll();Ui.FocusLater(input);}),row,2);
                Ui.Place(Ui.IconBtn("\uE74D","移除分类",()=>Remove(i)),row,3);
                rows.Children.Add(Ui.Box(row,"#F4F7FC",7,0,0).Space(0,0,0,5));
            }
        }
        void Clear() { editing=-1;reset.Visible(false);action.Content="添加";input.Text="";Ui.FocusLater(input); }
        void Remove(int i) {
            if(!Ui.Ask(this,"移除分类「"+lib.Groups[i]+"」并将其中的命令归入「未分类」？","移除分类"))return;
            lib.ChangeGroup(i,"");dirty=true;Clear();Paint();
        }
        bool Change() {
            try {
                var value=Labels.CleanGroup(input.Text);
                if(editing>=0)lib.ChangeGroup(editing,value);
                else {
                    if(lib.Groups.Any(g=>Labels.Same(g,value)))throw new InvalidDataException("这个分类已经存在。");
                    lib.Groups.Add(value);
                }
                dirty=true;Clear();Paint();return true;
            }catch(Exception ex) {Ui.Error(this,ex.Message);return false;}
        }
        void Save() {
            if((editing>=0 || input.Text.Trim()!="") && !Change())return;
            if(!dirty){Close();return;}
            try {commit(lib);DialogResult=true;}catch(Exception ex) {Ui.Error(this,ex.Message);}
        }
    }
}
