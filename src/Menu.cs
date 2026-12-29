using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Diagnostics;

namespace QuickCmd {
    sealed class MenuWindow:Sheet {
        readonly Store store;
        Library data;
        readonly TextBox query;
        readonly Button filter;
        string activeGroup;
        readonly ListBox list;
        readonly TextBlock count, placeholder;
        readonly Grid results;
        readonly StackPanel empty;
        readonly TextBlock none;
        readonly Button next;
        bool onlyPinned=false, refreshing=false;
        readonly DispatcherTimer transient = new DispatcherTimer { Interval=TimeSpan.FromSeconds(3.0) };
        readonly WindowLayout layout;
        readonly Button direct;
        readonly TextBlock filterLabel;
        readonly Button scale,plus,minus;
        public double ViewScale {get{return layout==null?1:layout.Percent/100.0;}}
        public MenuWindow(Store store,Library lib):base(null,"QuickCmd",WindowPrefs.DefaultWidth,true) {
            this.store=store;data=lib;
            var add=Ui.Btn("新建",()=>Edit(null,false),"clear","\uE710").Tip("新建命令  Ctrl+N");
            add.Foreground=Ui.B(Ui.Blue);add.FontSize=12;add.FontWeight=FontWeights.SemiBold;
            add.MinHeight=24;add.Height=24;add.Padding=new Thickness(4,0,3,0);Actions.Children.Add(add);
            var panel=Ui.GridOf("*","Auto,*").Space(10,0,10,0);
            Body.Child=panel;
            var search=Ui.Place(Ui.GridOf("Auto,*,Auto,Auto,Auto"),panel);search.Height=34;
            query=Ui.Input("直接运行或搜索已保存的命令","",RunLine.MaxLength);
            query.FontSize=13;query.Padding=new Thickness(27,2,96,2);
            Grid.SetColumnSpan(query,5);search.Children.Add(query);
            Ui.Place(Ui.Glyph("\uE721",13,"#737784").Space(9),search).IsHitTestVisible=false;
            placeholder=Ui.Place(Ui.Txt("运行命令或搜索",12,"#777C85").Space(6),search,1);
            placeholder.IsHitTestVisible=false;
            var clear=Ui.Place(Ui.IconBtn("\uE894","清空输入",()=>{query.Clear();query.Focus();}),search,2);
            clear.Visible(false);
            var open=Ui.Place(Ui.IconBtn("\uE8B7","浏览文件  Ctrl+O",Browse).Space(0,0,2,0),search,3);
            open.Content=Ui.Folder("#686F7B");
            direct=Ui.Place(Ui.Btn("运行",()=>RunInput(false),"primary").Space(0,0,4,0),search,4);
            direct.MinHeight=24;direct.Height=25;direct.Width=44;direct.FontSize=12;
            direct.Padding=new Thickness(0);direct.Tip("直接运行输入内容  Enter");
            direct.IsEnabled=false;
            results=Ui.Place(Ui.GridOf("*").Space(0,6,0,0),panel,0,1);
            list=Ui.Place(new CommandList(this) { Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(0),
                    HorizontalContentAlignment=HorizontalAlignment.Stretch,Focusable=false,FocusVisualStyle=null },results);
            list.Resources[typeof(ScrollBar)]=Application.Current.FindResource("slim");
            ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(list,ScrollBarVisibility.Auto);
            list.SelectionChanged+=(s,e)=>{
                if(!refreshing && list.SelectedItem!=null) {list.ScrollIntoView(list.SelectedItem);UpdateCount();}
            };
            empty=Ui.Place(new StackPanel {HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center},results);
            none=Ui.Txt("",11.5,Ui.Quiet);empty.Children.Add(none);
            next=Ui.Btn("",()=>{if(query.Text.Trim().Length!=0 || data.Commands.Count==0)Edit(null,false);
                else {ResetFilters();Rebuild(null);Ui.FocusLater(query);}},"clear");
            next.FontSize=11.5;next.Padding=new Thickness(6,0,6,0);next.MinHeight=22;next.Height=22;next.Foreground=Ui.B(Ui.Blue);
            next.HorizontalAlignment=HorizontalAlignment.Center;empty.Children.Add(next);
            var bottom=Ui.GridOf("Auto,*,Auto").Space(10,0,10,3);
            bottom.Height=25;
            filterLabel=Ui.Txt("",11.5,"#444852",true);filterLabel.MaxWidth=93;
            filter=Ui.Btn("",ShowFilters,"clear").Tip("筛选命令或管理分类");
            filter.Content=Ui.H(filterLabel,Ui.Glyph("\uE70D",9,Ui.Quiet).Space(5));
            filter.Padding=new Thickness(4,0,4,0);filter.MinHeight=23;filter.Height=23;
            Ui.Place(filter,bottom);
            count=Ui.Place(Ui.Txt("",11,Ui.Quiet).Space(6,0,4,0),bottom,1);
            plus=Ui.Btn("+",()=>layout.Zoom(10),"clear").Tip("放大  Ctrl + 加号");
            minus=Ui.Btn("−",()=>layout.Zoom(-10),"clear").Tip("缩小  Ctrl + 减号");
            foreach(var b in new[]{minus,plus}){
                b.Width=22;b.MinHeight=22;b.Height=22;b.Padding=new Thickness(0);b.FontSize=16;b.Foreground=Ui.B("#555A66");
            }
            scale=Ui.Btn("",()=>layout.Reset(),"clear").Tip("恢复默认大小及位置  Ctrl+0");
            scale.FontSize=11;scale.Padding=new Thickness(0);scale.MinHeight=22;scale.Height=22;scale.Width=35;
            Ui.Place(Ui.H(minus,scale,plus),bottom,2);
            Footer.Child=bottom;
            transient.Tick+=(s,e)=>{transient.Stop();UpdateCount();};
            layout=new WindowLayout(this,store.Root,Layout,Surface,scale,data.Commands.Count);
            zoomDot.Click+=(s,e)=>{if(layout.Percent==100)layout.Zoom(20);else layout.Reset();};
            query.PreviewMouseLeftButtonDown+=(s,e)=>{if(direct.IsEnabled){list.SelectedIndex=-1;UpdateCount();}};
            query.TextChanged+=(s,e)=>{
                bool blank=query.Text.Length==0;placeholder.Visible(blank);clear.Visible(!blank);
                direct.IsEnabled=query.Text.Trim().Length>0;
                if(!refreshing)Rebuild(null);
            };
            PreviewKeyDown+=KeyPress;
            ContentRendered+=(s,e)=>{if(ShowActivated)Ui.FocusLater(query);};
            Closed+=(s,e)=>transient.Stop();
            ResetFilters();Rebuild(null);
        }
        void Browse() {
            try {
                var file=new Microsoft.Win32.OpenFileDialog {Title="选择要运行的程序或文件",Filter="所有文件|*.*",
                    CheckFileExists=true,Multiselect=false,DereferenceLinks=false,RestoreDirectory=true};
                if(file.ShowDialog(this)==true) {
                    query.Text="\""+file.FileName+"\"";query.CaretIndex=query.Text.Length;
                }
                Ui.FocusLater(query);
            } catch(Exception ex){Ui.Error(this,ex.Message);}
        }
        void RunInput(bool admin) {
            if(!direct.IsEnabled)return;
            try {
                var plan=RunLine.Plan(query.Text,admin);
                if(admin) {
                    var entry=new Entry {Name="直接运行",Kind="run",Target=query.Text,Admin=true};
                    if(new Preview(this,entry,plan).ShowDialog()!=true)return;
                }
                Runner.Execute(plan);
                Close();
            } catch(System.ComponentModel.Win32Exception ex) {
                if(ex.NativeErrorCode==1223)Status("已取消运行");
                else if(ex.NativeErrorCode==2 || ex.NativeErrorCode==3)Ui.Error(this,"Windows 找不到该程序或路径。请检查输入，或使用右侧的文件夹按钮浏览。");
                else Ui.Error(this,ex.Message);
            } catch(Exception ex){Ui.Error(this,ex.Message);}
        }
        // Virtualize by data item. WPF creates visual trees only for rows in the viewport.
        sealed class CommandList:ListBox {
            readonly MenuWindow menu;
            public CommandList(MenuWindow owner) {
                menu=owner;
                ScrollViewer.SetCanContentScroll(this,true);
                VirtualizingPanel.SetIsVirtualizing(this,true);
                VirtualizingPanel.SetVirtualizationMode(this,VirtualizationMode.Recycling);
                VirtualizingPanel.SetScrollUnit(this,ScrollUnit.Item);
                VirtualizingPanel.SetCacheLengthUnit(this,VirtualizationCacheLengthUnit.Item);
                VirtualizingPanel.SetCacheLength(this,new VirtualizationCacheLength(1));
            }
            protected override DependencyObject GetContainerForItemOverride() {
                var row=new ListBoxItem { Focusable=true,FocusVisualStyle=null };
                row.PreviewMouseRightButtonDown+=(s,e)=>{ row.IsSelected=true; };
                row.ContextMenuOpening+=(s,e)=>{
                    var item=row.Tag as Entry;
                    if(item==null)return;
                    e.Handled=true;
                    row.IsSelected=true;
                    var menuList=menu.More(item);menuList.PlacementTarget=row;
                    menuList.Placement=PlacementMode.MousePoint;menuList.IsOpen=true;
                };
                return row;
            }
            protected override void PrepareContainerForItemOverride(DependencyObject element,object item) {
                base.PrepareContainerForItemOverride(element,item);
                var row=(ListBoxItem)element;
                var entry=(Entry)item;
                row.Tag=entry;
                AutomationPropertiesName(row,entry.Name);
                row.Content=menu.Row(entry,row);
            }
            protected override void ClearContainerForItemOverride(DependencyObject element,object item) {
                var row=(ListBoxItem)element;
                row.Tag=null;row.Content=null;
                base.ClearContainerForItemOverride(element,item);
            }
        }
        Entry Selected() {return list.SelectedItem as Entry;}
        internal static bool WantsInput(string text,int index) {
            return text.Trim().Length>0 && index<0;
        }
        void KeyPress(object sender,KeyEventArgs e) {
            if(e.Key==Key.ImeProcessed || e.Key==Key.DeadCharProcessed)return;
            var mods=Keyboard.Modifiers;
            if(mods==ModifierKeys.Control && (e.Key==Key.OemPlus || e.Key==Key.Add || e.Key==Key.OemMinus || e.Key==Key.Subtract)) {
                e.Handled=true;layout.Zoom(e.Key==Key.OemMinus || e.Key==Key.Subtract?-10:10);
            } else if(mods==ModifierKeys.Control && (e.Key==Key.D0 || e.Key==Key.NumPad0)){
                e.Handled=true;layout.Reset();
            } else if(mods==ModifierKeys.Control && e.Key==Key.O) {e.Handled=true;if(!e.IsRepeat)Browse();}
            else if(mods==ModifierKeys.Control && e.Key==Key.N) {e.Handled=true;if(!e.IsRepeat)Edit(null,false);}
            else if(mods==ModifierKeys.Control && (e.Key==Key.K || e.Key==Key.F)) {
                e.Handled=true;query.Focus();query.SelectAll();
                if(direct.IsEnabled){list.SelectedIndex=-1;UpdateCount();}
            } else if(mods==ModifierKeys.Control && e.Key==Key.R) {
                e.Handled=true;
                try {data=store.Load();ResetFilters();Rebuild(null);Status("已重新载入");}
                catch(Exception ex){Ui.Error(this,ex.Message);}
            } else if(mods==ModifierKeys.None && e.Key==Key.Escape) {
                e.Handled=true;
                if(query.Text.Length>0){query.Clear();query.Focus();}else Close();
            } else if(mods==ModifierKeys.None && e.Key==Key.F2 && Selected()!=null) {e.Handled=true;Edit(Selected(),false);}
            else if(mods==ModifierKeys.None && !filter.IsKeyboardFocusWithin && (e.Key==Key.Up || e.Key==Key.Down)) {
                e.Handled=true;
                if(list.Items.Count==0)return;
                int first=direct.IsEnabled?-1:0;
                list.SelectedIndex=Math.Max(first,Math.Min(list.Items.Count-1,list.SelectedIndex+(e.Key==Key.Down?1:-1)));
                query.Focus();UpdateCount();
            } else if(e.Key==Key.Enter && query.IsKeyboardFocusWithin && mods==(ModifierKeys.Control|ModifierKeys.Shift)) {
                e.Handled=true;if(!e.IsRepeat)RunInput(true);
            } else if(mods==ModifierKeys.None && e.Key==Key.Enter && (query.IsKeyboardFocusWithin || Keyboard.FocusedElement is ListBoxItem)) {
                e.Handled=true;
                if(e.IsRepeat)return;
                if(WantsInput(query.Text,list.SelectedIndex))RunInput(false);
                else if(Selected()!=null)Launch(Selected());
            }
        }
        void UpdateCount() {
            bool filtered=list.Items.Count!=data.Commands.Count;
            count.Text=filtered?String.Format("{0} / {1} 条",list.Items.Count,data.Commands.Count):data.Commands.Count+" 条";
            if(direct.IsEnabled) {
                if(Selected()!=null)count.Text="Enter 运行选中项";
                else count.Text=list.Items.Count>0?"↓ 选快捷命令":"Enter 直接运行";
            }
            count.Foreground=Ui.B(Ui.Quiet);
        }
        void Status(string s) {
            transient.Stop();count.Text=s;count.Foreground=Ui.B("#166850");transient.Start();
        }
        void ResetFilters() {
            refreshing=true;onlyPinned=false;activeGroup=null;query.Clear();refreshing=false;
        }
        void ApplyFilter(string group,bool pins) {
            activeGroup=group;onlyPinned=pins;Rebuild(null);Ui.FocusLater(query);
        }
        internal ContextMenu FilterOptions() {
            var menu=new ContextMenu {FontFamily=FontFamily,FontSize=12.5,Padding=new Thickness(3)};
            Action<string,bool,Action> option=(label,on,act)=>{
                var item=new MenuItem {Header=new TextBlock{Text=label},IsCheckable=true,IsChecked=on,
                    Padding=new Thickness(6,4,10,4)};
                AutomationPropertiesName(item,label);
                item.Click+=(s,e)=>act();menu.Items.Add(item);
            };
            option("全部命令",!onlyPinned && activeGroup==null,()=>ApplyFilter(null,false));
            option("只看置顶",onlyPinned,()=>ApplyFilter(activeGroup,!onlyPinned));
            menu.Items.Add(new Separator());
            option("全部分类",activeGroup==null,()=>ApplyFilter(null,onlyPinned));
            foreach(string name in data.Groups) {
                var group=name;
                option(group,activeGroup==group,()=>ApplyFilter(group,onlyPinned));
            }
            option(Labels.Other,activeGroup=="",()=>ApplyFilter("",onlyPinned));
            menu.Items.Add(new Separator());
            var manage=new MenuItem {Header="管理分类",Icon=Ui.Glyph("\uE713",13),Padding=new Thickness(6,4,10,4)};
            manage.Click+=(s,e)=>Manage();menu.Items.Add(manage);
            return menu;
        }
        void ShowFilters() {
            var menu=FilterOptions();
            menu.PlacementTarget=filter;menu.Placement=PlacementMode.Top;menu.IsOpen=true;
        }
        void Rebuild(string selected) {
            refreshing=true;transient.Stop();
            var f=activeGroup;
            filterLabel.Text=f==null?(onlyPinned?"只看置顶":"全部命令"):(onlyPinned?"★ ":"")+Labels.GroupName(f);
            filterLabel.Foreground=Ui.B(onlyPinned || f!=null?Ui.Blue:"#444852");
            var found=data.Filter(query.Text,f,onlyPinned).ToList();
            var previous=list.ItemsSource as List<Entry>;
            if(previous==null || previous.Count!=found.Count || !previous.SequenceEqual(found)) {
                list.ItemsSource=found;
            }
            int index=selected==null?-1:found.FindIndex(c=>c.Name==selected);
            list.SelectedIndex=found.Count==0?-1:index>=0?index:direct.IsEnabled?-1:0;
            list.Visible(found.Count>0);empty.Visible(found.Count==0);
            if(found.Count==0) {
                none.Text=direct.IsEnabled?"没有匹配的快捷命令":data.Commands.Count==0?"还没有快捷命令":(onlyPinned && f==null?"还没有置顶的命令":"这个分类暂无命令");
                next.Content=direct.IsEnabled?"保存为快捷命令":data.Commands.Count==0?"新建命令":"显示全部命令";
            }
            layout.CountChanged(data.Commands.Count);
            refreshing=false;
            if(list.SelectedItem!=null)list.ScrollIntoView(list.SelectedItem);
            else if(found.Count!=0)list.ScrollIntoView(found[0]);
            UpdateCount();
        }
        static void AutomationPropertiesName(DependencyObject el,string s) { System.Windows.Automation.AutomationProperties.SetName(el,s); }
        FrameworkElement Row(Entry c,ListBoxItem li) {
            var row=Ui.GridOf("Auto,*,Auto,Auto").Space(7,0,7,0);row.Height=37;
            string symbol="\uE756",bg="#4175E6";
            if(c.Kind=="folder"){bg="#F29E22";}
            else if(c.Kind=="url"){symbol="\uE774";bg="#12A894";}
            else if(c.Kind=="ps"){symbol="\uE943";bg="#665AD5";}
            else if(c.Kind=="run"){symbol="\uE768";bg="#1385F5";}
            else if(c.Kind=="python" || c.Target.EndsWith(".py",StringComparison.OrdinalIgnoreCase)){symbol="\uE943";bg="#925BCB";}
            else if(c.Kind=="file" && !new[]{".cmd",".bat",".ps1"}.Any(ext=>c.Target.EndsWith(ext,StringComparison.OrdinalIgnoreCase)))symbol="\uE8A5";
            var tile=Ui.Place(Ui.Box(c.Kind=="folder"?Ui.Folder("#FFFFFF"):(FrameworkElement)Ui.Glyph(symbol,14,"#FFFFFF"),bg,7,0,0),row);
            tile.Width=25;tile.Height=25;tile.Tip(Labels.Type(c.Kind));
            var center=Ui.Place(Ui.GridOf("*","Auto,Auto").Space(7,0,3),row,1);
            center.VerticalAlignment=VerticalAlignment.Center;
            var title=Ui.Place(Ui.GridOf("Auto,Auto,*"),center);
            var t=Ui.Place(Ui.Txt(c.Name,12.5,Ui.Ink,true),title);t.MaxWidth=166;
            var badge=Ui.Place(Ui.Box(Ui.Txt(Labels.GroupName(c.Group),10,"#555F70"),"#E4EAF2",4,4,0).Space(5),title,1);
            badge.MaxWidth=62;
            center.SizeChanged+=(s,e)=>{
                bool show=center.ActualWidth>=184 && c.Group.Length!=0 && c.Name.Length<=18;
                badge.Visible(show);
                t.MaxWidth=Math.Max(28,center.ActualWidth-(show?68:0));
            };
            // Keep the service interruption warning visible on the narrowest preset row.
            string subtitle=c.Target=="GlideX-USB.cmd" && c.Note=="重启多屏中心服务，会中断正在进行的投屏或传输。"
                ?"重启服务会中断投屏或传输":c.Summary();
            Ui.Place(Ui.Txt(subtitle,10.5,Ui.Quiet).Space(0,1,0,0),center,0,1);
            center.Tip(c.Name+"  ·  "+Labels.Type(c.Kind)+"\n"+c.Target+(c.Arguments==""?"":" "+c.Arguments)+(c.Note==""?"":"\n"+c.Note));
            var tools=Ui.Place(Ui.H(),row,2);
            var star=Ui.IconBtn(c.Pin?"\uE735":"\uE734",c.Pin?"取消置顶":"置顶",()=>Pin(c));
            if(c.Pin)star.Foreground=Ui.B("#EC9D08");
            tools.Children.Add(star);
            tools.Children.Add(Ui.IconBtn("\uE70F","编辑  F2",()=>Edit(c,false)));
            var more=Ui.IconBtn("\uE712","更多操作",null);
            more.Click+=(s,e)=>{
                li.IsSelected=true;
                var actions=More(c);actions.PlacementTarget=more;
                actions.Placement=PlacementMode.Bottom;actions.IsOpen=true;
            };
            tools.Children.Add(more);
            var run=Ui.Place(Ui.IconBtn("\uE768","运行「"+c.Name+"」"+(c.Admin?"（管理员）":""),()=>{li.IsSelected=true;Launch(c);}).Space(2),row,3);
            run.Height=25;run.Width=26;run.Background=Ui.B("#DDEBFF");run.Foreground=Ui.B("#006BE5");
            ((TextBlock)run.Content).FontSize=12;
            return row;
        }
        ContextMenu More(Entry e) {
            var menu=new ContextMenu { FontFamily=FontFamily, FontSize=12.5, Padding=new Thickness(3) };
            Action<string,string,Action,bool> item=(caption,icon,act,enabled)=>{
                var mi=new MenuItem { Header=caption,Icon=Ui.Glyph(icon,14),IsEnabled=enabled,Padding=new Thickness(7,4,10,4) };
                mi.Click+=(s,a)=>act();
                if(caption=="删除命令")mi.Foreground=Ui.B("#BA3446");
                menu.Items.Add(mi);
            };
            item("编辑命令","\uE70F",()=>Edit(e,false),true);
            item("复制为新命令","\uE8C8",()=>Edit(e,true),true);
            menu.Items.Add(new Separator());
            item("上移","\uE74A",()=>Move(e,-1),Neighbor(e,-1)!=null);
            item("下移","\uE74B",()=>Move(e,1),Neighbor(e,1)!=null);
            menu.Items.Add(new Separator());item("删除命令","\uE74D",()=>Remove(e),true);
            return menu;
        }
        Entry Neighbor(Entry e,int delta) {
            int index=list.Items.IndexOf(e);
            if(index<0)return null;
            int n=index+delta;
            if(n<0 || n>=list.Items.Count)return null;
            var other=(Entry)list.Items[n];
            return other.Pin==e.Pin?other:null;
        }
        bool Save(Library nextData,string name,string message,bool reset=false) {
            try {store.Save(nextData);} catch(Exception ex) { Ui.Error(this,ex.Message); return false; }
            data=nextData;if(reset)ResetFilters();Rebuild(name);Status(message);Ui.FocusLater(query);return true;
        }
        void Move(Entry c,int delta) {
            var other=Neighbor(c,delta);if(other==null)return;
            var copy=data.Copy();int a=data.Commands.IndexOf(c),b=data.Commands.IndexOf(other);
            var old=copy.Commands[a];copy.Commands[a]=copy.Commands[b];copy.Commands[b]=old;
            Save(copy,c.Name,"已调整顺序");
        }
        void Pin(Entry c) {
            var copy=data.Copy();copy.Commands[data.Commands.IndexOf(c)].Pin=!c.Pin;
            Save(copy,c.Name,c.Pin?"已取消置顶":"已置顶");
        }
        void Remove(Entry c) {
            if(!Ui.Ask(this,"从菜单中移除「"+c.Name+"」？\n\n只删除这条菜单记录，保留目标文件。","删除命令"))return;
            var copy=data.Copy();copy.Commands.RemoveAt(data.Commands.IndexOf(c));Save(copy,null,"已移除命令");
        }
        void Edit(Entry c,bool duplicate) {
            var copy=data.Copy();
            var draft=c==null?new Entry {Kind="run",Target=query.Text.Trim()}:c.Copy();
            int index=c==null||duplicate?-1:data.Commands.IndexOf(c);
            if(duplicate){draft.Name=draft.Name.Substring(0,Math.Min(68,draft.Name.Length))+" 副本"; draft.Confirm=true; draft.Admin=false;}
            if(c==null && activeGroup!=null)draft.Group=activeGroup;
            var dialog=new Editor(this,copy,draft,index,store.Root,lib=>store.Save(lib));
            if(dialog.ShowDialog()==true) {
                data=copy;ResetFilters();Rebuild(dialog.SavedName);Status(index<0?"已添加命令":"已保存修改");
            }
            Ui.FocusLater(query);
        }
        void Manage() {
            var nextData=data.Copy();
            if(new Groups(this,nextData,lib=>store.Save(lib)).ShowDialog()==true) {
                data=nextData;ResetFilters();Rebuild(null);Status("已保存分类");
            }
            Ui.FocusLater(query);
        }
        void Launch(Entry c) {
            try {
                store.CheckCurrent();
                ProcessStartInfo plan=Runner.Plan(store.Root,c);
                if((c.Confirm||c.Admin) && new Preview(this,c,plan).ShowDialog()!=true)return;
                store.CheckCurrent();
                Runner.Execute(plan);
                Status("已发送运行请求");Ui.FocusLater(query);
            } catch(System.ComponentModel.Win32Exception ex) {
                if(ex.NativeErrorCode==1223)Status("已取消运行");else Ui.Error(this,ex.Message);
            } catch(Exception ex){Ui.Error(this,ex.Message);}
        }
    }
}
