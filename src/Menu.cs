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
        readonly ComboBox filter;
        readonly ListBox list;
        readonly Button all, pinned;
        readonly TextBlock count, placeholder;
        readonly Grid results;
        readonly StackPanel empty;
        readonly TextBlock none;
        readonly Button next;
        bool onlyPinned=false, refreshing=false;
        readonly DispatcherTimer transient = new DispatcherTimer { Interval=TimeSpan.FromSeconds(3.0) };
        readonly WindowLayout layout;
        readonly Button direct;
        readonly TextBlock inputHint;
        readonly Button scale,plus,minus;
        public double ViewScale {get{return layout==null?1:layout.Percent/100.0;}}
        public MenuWindow(Store store,Library lib):base(null,"QuickCmd",468,true) {
            this.store=store;data=lib;
            var add=Ui.Btn("新建",()=>Edit(null,false),"clear","\uE710").Tip("新建命令  Ctrl+N");
            add.Foreground=Ui.B(Ui.Blue);add.FontSize=13;add.FontWeight=FontWeights.SemiBold;
            add.MinHeight=28;add.Height=28;add.Padding=new Thickness(7,0,6,0);Actions.Children.Add(add);
            var panel=Ui.GridOf("*","Auto,Auto,*").Space(14,0,14,0);
            Body.Child=panel;
            var search=Ui.Place(Ui.GridOf("Auto,*,Auto,Auto,Auto"),panel);search.Height=44;
            query=Ui.Input("直接运行或搜索已保存的命令","",RunLine.MaxLength);
            query.FontSize=15;query.Padding=new Thickness(36,5,127,5);
            Grid.SetColumnSpan(query,5);search.Children.Add(query);
            Ui.Place(Ui.Glyph("\uE721",16,"#777B84").Space(12),search).IsHitTestVisible=false;
            placeholder=Ui.Place(Ui.Txt("输入命令、路径或搜索快捷命令",13.5,"#81848B").Space(9),search,1);
            placeholder.IsHitTestVisible=false;
            var clear=Ui.Place(Ui.IconBtn("\uE894","清空输入",()=>{query.Clear();query.Focus();}),search,2);
            clear.Visible(false);
            var open=Ui.Place(Ui.IconBtn("\uE8B7","浏览文件  Ctrl+O",Browse).Space(0,0,4,0),search,3);
            open.Foreground=Ui.B("#686F7B");open.Content=Ui.Folder("#686F7B");
            direct=Ui.Place(Ui.Btn("运行",()=>RunInput(false),"primary").Space(0,0,6,0),search,4);
            direct.MinHeight=29;direct.Height=32;direct.Width=59;direct.FontSize=13.5;
            direct.Padding=new Thickness(0);direct.Tip("直接运行上方输入的内容  Enter");
            direct.IsEnabled=false;
            var filters=Ui.Place(Ui.GridOf("Auto,*,Auto,Auto"),panel,0,1);filters.Height=42;
            all=Ui.Btn("全部",()=>{onlyPinned=false;Rebuild(null);},"clear");
            pinned=Ui.Btn("已置顶",()=>{onlyPinned=true;Rebuild(null);},"clear");
            foreach(var b in new[]{all,pinned}) {
                b.MinHeight=23;b.Height=23;b.FontSize=12.5;b.Width=58;
                b.Padding=new Thickness(3,0,3,0);b.VerticalAlignment=VerticalAlignment.Center;
            }
            Ui.Place(Ui.Box(Ui.H(all,pinned),"#E7E8ED",11,2,2),filters);
            filter=Ui.Place(Ui.Combo("按分类筛选"),filters,2);
            filter.Width=106;filter.MinHeight=27;filter.Height=27;filter.FontSize=12.5;filter.VerticalAlignment=VerticalAlignment.Center;
            Ui.Place(Ui.IconBtn("\uE713","管理分类",Manage).Space(4),filters,3);
            filter.SelectionChanged+=(s,e)=>{if(!refreshing)Rebuild(null);};
            results=Ui.Place(Ui.GridOf("*"),panel,0,2);
            list=Ui.Place(new CommandList(this) { Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(0),
                    HorizontalContentAlignment=HorizontalAlignment.Stretch,Focusable=false,FocusVisualStyle=null },results);
            list.Resources[typeof(ScrollBar)]=Application.Current.FindResource("slim");
            ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(list,ScrollBarVisibility.Auto);
            list.SelectionChanged+=(s,e)=>{
                if(!refreshing && list.SelectedItem!=null) {list.ScrollIntoView(list.SelectedItem);UpdateCount();}
            };
            empty=Ui.Place(new StackPanel {HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center},results);
            none=Ui.Txt("",13,Ui.Quiet);empty.Children.Add(none);
            next=Ui.Btn("",()=>{if(query.Text.Trim().Length!=0 || data.Commands.Count==0)Edit(null,false);
                else {ResetFilters();Rebuild(null);Ui.FocusLater(query);}},"clear");
            next.FontSize=13;next.MinHeight=25;next.Foreground=Ui.B(Ui.Blue);
            next.HorizontalAlignment=HorizontalAlignment.Center;empty.Children.Add(next);
            var bottom=Ui.GridOf("Auto,*,Auto").Space(17,0,17,4);
            bottom.Height=28;
            count=Ui.Place(Ui.Txt("",11.5,Ui.Quiet),bottom);
            inputHint=Ui.Place(Ui.Txt("",11.5,"#727681").Space(12,0,4,0),bottom,1);
            plus=Ui.Btn("+",()=>layout.Zoom(10),"clear").Tip("放大  Ctrl + 加号");
            minus=Ui.Btn("−",()=>layout.Zoom(-10),"clear").Tip("缩小  Ctrl + 减号");
            foreach(var b in new[]{minus,plus}){
                b.Width=25;b.MinHeight=24;b.Height=24;b.Padding=new Thickness(0);b.FontSize=17;b.Foreground=Ui.B("#555A66");
            }
            scale=Ui.Btn("",()=>layout.Reset(),"clear").Tip("恢复默认大小及位置  Ctrl+0");
            scale.FontSize=11.5;scale.Padding=new Thickness(0);scale.MinHeight=24;scale.Height=24;scale.Width=42;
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
                VirtualizingPanel.SetScrollUnit(this,ScrollUnit.Pixel);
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
            if(e.Key==Key.ImeProcessed || e.Key==Key.DeadCharProcessed || filter.IsDropDownOpen)return;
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
            count.Text=filtered?String.Format("{0} / {1} 条",list.Items.Count,data.Commands.Count):data.Commands.Count+" 条命令";
            inputHint.Text=WantsInput(query.Text,list.SelectedIndex)?
                (list.Items.Count==0?"Enter 直接运行":"Enter 直接运行    ↓ 选快捷命令"):
                (Selected()!=null?"↑↓ 选择    Enter 运行    F2 编辑":"Ctrl + N 新建命令");
            count.Foreground=Ui.B(Ui.Quiet);
        }
        void Status(string s) {
            transient.Stop();count.Text=s;count.Foreground=Ui.B("#166850");transient.Start();
        }
        void ResetFilters() {
            refreshing=true;
            onlyPinned=false;query.Clear();
            filter.Items.Clear();filter.Items.Add("全部分类");foreach(var g in data.Groups)filter.Items.Add(g);filter.Items.Add(Labels.Other);
            filter.SelectedIndex=0;refreshing=false;
        }
        void StyleTab(Button b,bool selected) {
            b.Background=Ui.B(selected?"#FFFFFF":"#00FFFFFF");
            b.Foreground=Ui.B(selected?Ui.Ink:Ui.Quiet);
            b.FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;
        }
        void Rebuild(string selected) {
            refreshing=true;transient.Stop();
            StyleTab(all,!onlyPinned);StyleTab(pinned,onlyPinned);
            var f=filter.SelectedIndex<=0?null:filter.SelectedIndex==filter.Items.Count-1?"":(string)filter.SelectedItem;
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
            var row=Ui.GridOf("Auto,*,Auto,Auto").Space(10,0,10,0);row.Height=54;
            string symbol="\uE756",bg="#4175E6";
            if(c.Kind=="folder"){bg="#F29E22";}
            else if(c.Kind=="url"){symbol="\uE774";bg="#12A894";}
            else if(c.Kind=="ps"){symbol="\uE943";bg="#665AD5";}
            else if(c.Kind=="run"){symbol="\uE768";bg="#1385F5";}
            else if(c.Kind=="python" || c.Target.EndsWith(".py",StringComparison.OrdinalIgnoreCase)){symbol="\uE943";bg="#925BCB";}
            else if(c.Kind=="file" && !new[]{".cmd",".bat",".ps1"}.Any(ext=>c.Target.EndsWith(ext,StringComparison.OrdinalIgnoreCase)))symbol="\uE8A5";
            var tile=Ui.Place(Ui.Box(c.Kind=="folder"?Ui.Folder("#FFFFFF"):(FrameworkElement)Ui.Glyph(symbol,17,"#FFFFFF"),bg,9,0,0),row);
            tile.Width=32;tile.Height=32;tile.Tip(Labels.Type(c.Kind));
            var center=Ui.Place(Ui.GridOf("*","Auto,Auto").Space(10,0,6),row,1);
            center.VerticalAlignment=VerticalAlignment.Center;
            var title=Ui.Place(Ui.GridOf("Auto,Auto,*"),center);
            var t=Ui.Place(Ui.Txt(c.Name,14,Ui.Ink,true),title);t.MaxWidth=166;
            var badge=Ui.Place(Ui.Box(Ui.Txt(Labels.GroupName(c.Group),10.5,"#596676"),"#E5EAF1",5,5,1).Space(7),title,1);
            badge.MaxWidth=74;
            center.SizeChanged+=(s,e)=>{
                bool show=center.ActualWidth>=205 && c.Group.Length!=0;
                badge.Visible(show);
                t.MaxWidth=Math.Max(28,center.ActualWidth-(show?83:0));
            };
            Ui.Place(Ui.Txt(c.Summary(),11.5,Ui.Quiet).Space(0,2,0,0),center,0,1);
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
            var run=Ui.Place(Ui.IconBtn("\uE768","运行「"+c.Name+"」"+(c.Admin?"（管理员）":""),()=>{li.IsSelected=true;Launch(c);}).Space(5),row,3);
            run.Height=30;run.Width=33;run.Background=Ui.B("#DDEBFF");run.Foreground=Ui.B("#006BE5");
            ((TextBlock)run.Content).FontSize=14;
            return row;
        }
        ContextMenu More(Entry e) {
            var menu=new ContextMenu { FontFamily=FontFamily, FontSize=14, Padding=new Thickness(4) };
            Action<string,string,Action,bool> item=(caption,icon,act,enabled)=>{
                var mi=new MenuItem { Header=caption,Icon=Ui.Glyph(icon,14),IsEnabled=enabled,Padding=new Thickness(9,6,14,6) };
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
            if(c==null && filter.SelectedIndex>0 && filter.SelectedIndex<=data.Groups.Count)draft.Group=(string)filter.SelectedItem;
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
