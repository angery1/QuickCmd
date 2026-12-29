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
        public MenuWindow(Store store,Library lib):base(null,"QuickCmd",740,true) {
            this.store=store;data=lib;
            var add=Ui.Btn("新建命令",()=>Edit(null,false),"primary","\uE710").Tip("新建命令  Ctrl+N");
            add.Height=35;Actions.Children.Add(add);
            Actions.Children.Add(new Border { Background=Ui.B("#D4DDE9"),Width=1,Height=21 }.Space(17));
            var panel=Ui.GridOf("*","Auto,Auto,Auto").Space(20,0,20,9);
            Body.Child=panel;

            var search=Ui.Place(Ui.GridOf("Auto,*,Auto"),panel);
            search.Height=46;
            query=Ui.Input("搜索命令","",180); query.FontSize=16;
            query.Padding=new Thickness(39,5,52,5);
            Grid.SetColumnSpan(query,3);search.Children.Add(query);
            Ui.Place(Ui.Glyph("\uE721",17,Ui.Quiet).Space(14),search).IsHitTestVisible=false;
            placeholder=Ui.Place(Ui.Txt("搜索名称、命令或备注",15,Ui.Muted).Space(12),search,1);
            placeholder.IsHitTestVisible=false;
            var hint=Ui.Place(Ui.Box(Ui.Txt("Ctrl K",12,Ui.Quiet),"#EDF1F7",4,6,2).Space(0,0,12),search,2);
            hint.IsHitTestVisible=false;
            var clear=Ui.Place(Ui.IconBtn("\uE894","清空搜索",()=>{ query.Clear();query.Focus(); }).Space(0,0,6),search,2);
            clear.Visible(false);

            var filters=Ui.Place(Ui.GridOf("Auto,Auto,*,Auto,Auto"),panel,0,1);filters.Height=59;
            all=Ui.Place(Ui.Btn("全部命令",()=>{onlyPinned=false;Rebuild(null);},"clear"),filters,0);
            pinned=Ui.Place(Ui.Btn("已置顶",()=>{onlyPinned=true;Rebuild(null);},"clear","\uE734").Space(5),filters,1);
            foreach(var b in new[]{all,pinned}) {b.Padding=new Thickness(12,4,12,4);b.VerticalAlignment=VerticalAlignment.Center;}
            filter=Ui.Place(Ui.Combo("按分类筛选"),filters,3);
            filter.Width=144;filter.MinHeight=32;filter.Height=32;filter.VerticalAlignment=VerticalAlignment.Center;
            Ui.Place(Ui.Btn("管理分类",Manage,"clear","\uE8B7").Space(8,0,0,0),filters,4).VerticalAlignment=VerticalAlignment.Center;
            filter.SelectionChanged+=(s,e)=>{if(!refreshing)Rebuild(null);};
            results=Ui.Place(Ui.GridOf("*"),panel,0,2);
            list=Ui.Place(new CommandList(this) { Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(0),
                    HorizontalContentAlignment=HorizontalAlignment.Stretch,Focusable=false,FocusVisualStyle=null },results);
            ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(list,ScrollBarVisibility.Auto);

            list.SelectionChanged+=(s,e)=>{if(!refreshing && list.SelectedItem!=null)list.ScrollIntoView(list.SelectedItem);};
            empty=Ui.Place(new StackPanel { HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center }.Space(0,11,0,18),results);
            none=Ui.Txt("",15,Ui.Quiet,true).Space(0,0,0,10);none.HorizontalAlignment=HorizontalAlignment.Center;empty.Children.Add(none);
            next=Ui.Btn("",()=>{if(data.Commands.Count==0) Edit(null,false);else {ResetFilters();Rebuild(null);Ui.FocusLater(query);}});
            next.HorizontalAlignment=HorizontalAlignment.Center;empty.Children.Add(next);

            var bottom=Ui.GridOf("*,Auto").Space(21,10,21,11);
            count=Ui.Place(Ui.Txt("",13,Ui.Quiet),bottom);
            var keys=Ui.Place(Ui.H(),bottom,1);
            foreach(var pair in new[]{"↑ ↓|选择","Enter|运行","F2|编辑","Esc|关闭"}) {
                var t=pair.Split('|');
                keys.Children.Add(Ui.Box(Ui.Txt(t[0],12,"#455976",true),"#E9EEF5",4,5,1).Space(12));
                keys.Children.Add(Ui.Txt(t[1],12.5,Ui.Quiet).Space(5));
            }
            Footer.Child=bottom;
            transient.Tick+=(s,e)=>{transient.Stop();UpdateCount();};
            query.TextChanged+=(s,e)=>{
                bool blank=query.Text.Length==0; placeholder.Visible(blank);hint.Visible(blank);clear.Visible(!blank);
                if(!refreshing)Rebuild(null);
            };
            PreviewKeyDown+=KeyPress;
            ContentRendered+=(s,e)=>Ui.FocusLater(query);
            Closed+=(s,e)=>transient.Stop();
            ResetFilters();Rebuild(null);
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
        void KeyPress(object sender,KeyEventArgs e) {
            if(e.Key==Key.ImeProcessed || e.Key==Key.DeadCharProcessed || filter.IsDropDownOpen) return;
            var mods=Keyboard.Modifiers;
            if(mods==ModifierKeys.Control && e.Key==Key.N) { e.Handled=true;if(!e.IsRepeat)Edit(null,false); }
            else if(mods==ModifierKeys.Control && (e.Key==Key.K || e.Key==Key.F)) {e.Handled=true;query.Focus();query.SelectAll();}
            else if(mods==ModifierKeys.Control && e.Key==Key.R) {
                e.Handled=true;
                try { data=store.Load();ResetFilters();Rebuild(null);Status("已重新载入"); }
                catch(Exception ex){Ui.Error(this,ex.Message);}
            } else if(mods==ModifierKeys.None && e.Key==Key.Escape) {
                e.Handled=true;
                if(query.Text.Length>0) {query.Clear();query.Focus();} else Close();
            } else if(mods==ModifierKeys.None && e.Key==Key.F2 && Selected()!=null) { e.Handled=true;Edit(Selected(),false); }
            else if(mods==ModifierKeys.None && !filter.IsKeyboardFocusWithin && (e.Key==Key.Up || e.Key==Key.Down)) {
                e.Handled=true;
                if(list.Items.Count==0) return;
                list.SelectedIndex=Math.Max(0,Math.Min(list.Items.Count-1,list.SelectedIndex+(e.Key==Key.Down?1:-1)));
                query.Focus();
            } else if(mods==ModifierKeys.None && e.Key==Key.Enter && (query.IsKeyboardFocusWithin || Keyboard.FocusedElement is ListBoxItem)) {
                e.Handled=true;
                if(!e.IsRepeat && Selected()!=null) Launch(Selected());
            }
        }
        void UpdateCount() {
            bool filtered=list.Items.Count!=data.Commands.Count;
            count.Text=filtered?String.Format("显示 {0} / {1} 条命令",list.Items.Count,data.Commands.Count):"共 "+data.Commands.Count+" 条命令";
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
            b.Background=Ui.B(selected?"#E2EBFF":"#F7F9FC");
            b.Foreground=Ui.B(selected?"#194FBA":Ui.Quiet);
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
            int index=selected==null?0:found.FindIndex(c=>c.Name==selected);
            list.SelectedIndex=found.Count==0 ? -1 : Math.Max(index,0);
            list.Visible(found.Count>0);empty.Visible(found.Count==0);
            if(found.Count==0) {
                none.Text=data.Commands.Count==0?"添加第一条快捷命令":(onlyPinned && query.Text=="" && f==null?"还没有置顶的命令":"没有找到符合条件的命令");
                next.Content=data.Commands.Count==0?"新建命令":"显示全部命令";
            }
            double max=Math.Max(85,Math.Min(MaxHeight-244,SystemParameters.WorkArea.Height-Top-242));
            if(Double.IsNaN(max) || !IsLoaded) max=Math.Max(85,MaxHeight-244);
            list.MaxHeight=Math.Min(max,6*84);
            refreshing=false;
            if(list.SelectedItem!=null)list.ScrollIntoView(list.SelectedItem);
            UpdateCount();
        }
        static void AutomationPropertiesName(DependencyObject el,string s) { System.Windows.Automation.AutomationProperties.SetName(el,s); }
        FrameworkElement Row(Entry c,ListBoxItem li) {
            var row=Ui.GridOf("Auto,*,Auto,Auto").Space(14,0,14,0);row.Height=76;
            string symbol="\uE756",fg="#245ACF",bg="#DDEAFF";
            if(c.Kind=="folder"){symbol="\uE8B7";fg="#A95908";bg="#FFF0D6";}
            else if(c.Kind=="url"){symbol="\uE774";fg="#117A64";bg="#D8F4EC";}
            else if(c.Kind=="ps"){symbol="\uE943";fg="#4548BB";bg="#E7E6FF";}
            else if(c.Kind=="python" || c.Target.EndsWith(".py",StringComparison.OrdinalIgnoreCase)){symbol="\uE943";fg="#674CBD";bg="#EFE7FC";}
            else if(c.Kind=="file" && !new[]{".cmd",".bat",".ps1"}.Any(ext=>c.Target.EndsWith(ext,StringComparison.OrdinalIgnoreCase)))symbol="\uE8A5";
            var tile=Ui.Place(Ui.Box(Ui.Glyph(symbol,21,fg),bg,10,0,0),row);tile.Width=42;tile.Height=42;tile.Tip(Labels.Type(c.Kind));
            var center=Ui.Place(Ui.GridOf("*","Auto,Auto").Space(13,0,10),row,1);
            center.VerticalAlignment=VerticalAlignment.Center;
            var title=Ui.Place(Ui.GridOf("Auto,Auto,*"),center);
            var t=Ui.Place(Ui.Txt(c.Name,16.5,Ui.Ink,true),title);t.MaxWidth=247;
            var badge=Ui.Place(Ui.Box(Ui.Txt(Labels.GroupName(c.Group),11.8,"#426081"),"#E3EBF6",5,7,2).Space(9),title,1);
            badge.MaxWidth=90;
            center.SizeChanged+=(s,e)=>t.MaxWidth=Math.Max(30,center.ActualWidth-badge.ActualWidth-14);
            Ui.Place(Ui.Txt(c.Summary(),13.3,Ui.Quiet).Space(0,5,0,0),center,0,1);
            center.Tip(c.Name+"  ·  "+Labels.Type(c.Kind)+"\n"+c.Target+(c.Arguments==""?"":" "+c.Arguments)+(c.Note==""?"":"\n"+c.Note));
            var tools=Ui.Place(Ui.H(),row,2);
            var star=Ui.IconBtn(c.Pin?"\uE735":"\uE734",c.Pin?"取消置顶":"置顶",()=>Pin(c));
            if(c.Pin)star.Foreground=Ui.B("#CB7C08");
            tools.Children.Add(star);
            tools.Children.Add(Ui.IconBtn("\uE70F","编辑  F2",()=>Edit(c,false)));
            var more=Ui.IconBtn("\uE712","更多操作",null);
            more.Click+=(s,e)=>{
                li.IsSelected=true;
                var actions=More(c);actions.PlacementTarget=more;
                actions.Placement=PlacementMode.Bottom;actions.IsOpen=true;
            };
            tools.Children.Add(more);
            var run=Ui.Place(Ui.Btn("运行",()=>{li.IsSelected=true;Launch(c);},"primary","\uE768").Space(12),row,3);
            run.Height=35;run.Width=86;run.Padding=new Thickness(6,4,6,4);run.VerticalAlignment=VerticalAlignment.Center;
            run.Tip("运行「"+c.Name+"」"+(c.Admin?"（管理员）":""));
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
            var draft=c==null?new Entry():c.Copy();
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
