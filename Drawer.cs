using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Diagnostics;
using F=System.Windows.Forms;

[assembly:System.Reflection.AssemblyVersion("0.0.2.0")]
[assembly:System.Reflection.AssemblyProduct("Windows桌面抽屉")]
[assembly:System.Reflection.AssemblyTitle("Windows桌面抽屉")]
class Drawer:Window {
 static string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DeskDrawerCN");
 static string file=Path.Combine(dir,"items.txt");
 List<string> items=new List<string>();
  sealed class TileGrid:WrapPanel{
 protected override Size MeasureOverride(Size available){
 if(!double.IsInfinity(available.Width)&&available.Width>0){
 int cols=Children.Count>0&&Children[0] is Border?Math.Max(1,(int)(available.Width/124)):1;
 ItemWidth=Math.Floor(available.Width*100/cols)/100;
 }
 return base.MeasureOverride(available);
 }}
 WrapPanel tiles=new TileGrid();
 TextBlock count;
 Border panel,bar;
 F.NotifyIcon tray=new F.NotifyIcon();
 DispatcherTimer timer=new DispatcherTimer();
 
 bool opened,held,busy,exiting;
 static Brush B(string s){return (Brush)new BrushConverter().ConvertFromString(s);}
 static TextBlock Label(string s,double size,string color){
 return new TextBlock{Text=s,FontSize=size,Foreground=B(color),VerticalAlignment=VerticalAlignment.Center};}
 static Border Box(double r,string bg){return new Border{CornerRadius=new CornerRadius(r),Background=B(bg)};}
 static Border ButtonBox(string s,Action act){
 var a=Box(9,"#20FFFFFF");a.Padding=new Thickness(13,7,13,7);a.Margin=new Thickness(6,0,0,0);a.Child=Label(s,13,"White");a.Cursor=Cursors.Hand;
 a.MouseEnter+=delegate{a.Background=B("#4061BFFE");};a.MouseLeave+=delegate{a.Background=B("#20FFFFFF");};
 a.MouseLeftButtonUp+=(o,e)=>{e.Handled=true;act();};return a;}
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
 struct Info{public IntPtr icon;public int index;public uint attr;
 [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]public string name;
 [MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)]public string type;}
 [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SHGetFileInfo(string p,uint a,out Info i,uint n,uint flags);
 [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr h);
 Dictionary<string,ImageSource> cache=new Dictionary<string,ImageSource>();
 ImageSource IconFor(string p){
 ImageSource src;if(cache.TryGetValue(p,out src))return src;if(cache.Count>1600)cache.Clear();
 Info i;SHGetFileInfo(p,0,out i,(uint)Marshal.SizeOf(typeof(Info)),256);
 if(i.icon==IntPtr.Zero)return Imaging.CreateBitmapSourceFromHIcon(System.Drawing.SystemIcons.Application.Handle,Int32Rect.Empty,null);
 try{src=Imaging.CreateBitmapSourceFromHIcon(i.icon,Int32Rect.Empty,null);src.Freeze();return cache[p]=src;}finally{DestroyIcon(i.icon);}}
 static readonly StringComparer ci=StringComparer.OrdinalIgnoreCase;
 string[] roots={Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)};
 HashSet<string> live=new HashSet<string>(ci),hidden=new HashSet<string>(ci);
 List<FileSystemWatcher> monitors=new List<FileSystemWatcher>();
 DispatcherTimer debounce=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(320)};
 DispatcherTimer rescan=new DispatcherTimer{Interval=TimeSpan.FromSeconds(20)};
 string hiddenFile=Path.Combine(dir,"desktop-hidden.txt");
 bool dirtyLinks;
 IEnumerable<string> Catalog(){
 return items.Concat(live.OrderBy(p=>Path.GetFileName(p),ci)).Distinct(ci).Where(p=>!hidden.Contains(p));}
 void WriteHidden(){
 try{Directory.CreateDirectory(dir);File.WriteAllLines(hiddenFile,hidden);}catch(Exception ex){Error(ex);}
 }
 void RemoveItem(string p){
 if(live.Contains(p)){hidden.Add(p);WriteHidden();}
 Save(items.Where(x=>!ci.Equals(x,p)).ToList());}
 void Schedule(FileSystemEventArgs e){
 if(exiting)return;
 Dispatcher.BeginInvoke(new Action(()=>{
 if(exiting)return;
 var rename=e as RenamedEventArgs;
 if(rename!=null&&live.Contains(rename.OldFullPath)){
 string old=rename.OldFullPath,next=rename.FullPath;
 live.Remove(old);live.Add(next);
 if(hidden.Remove(old)){hidden.Add(next);WriteHidden();}
 foreach(var g in groups)if(g.Paths.Remove(old))g.Paths.Add(next);
 for(int i=0;i<items.Count;i++)if(ci.Equals(items[i],old))items[i]=next;
 dirtyLinks=true;cache.Remove(old);kinds.Remove(old);}
 cache.Remove(e.FullPath);kinds.Remove(e.FullPath);
 if(e.ChangeType==WatcherChangeTypes.Changed&&new[]{".lnk",".url",".ico",".exe"}.Contains(Path.GetExtension(e.FullPath).ToLowerInvariant()))refreshIcons=true;
 debounce.Stop();debounce.Start();
 }));
 }
 bool refreshIcons;
 void RefreshDesktop(bool initial){
 var found=new HashSet<string>(ci);
 foreach(string root in roots){
 try{
 foreach(var f in new DirectoryInfo(root).GetFileSystemInfos()){
 if((f.Attributes&(FileAttributes.Hidden|FileAttributes.System))==0&&!f.Name.StartsWith("~$"))found.Add(f.FullName);}
 }catch(IOException){return;}catch(UnauthorizedAccessException){return;}}
 foreach(var gone in live.Except(found,ci)){cache.Remove(gone);kinds.Remove(gone);}
 bool changed=!found.SetEquals(live)||refreshIcons;refreshIcons=false;
 live=found;
 if(hidden.RemoveWhere(p=>!live.Contains(p))>0)WriteHidden();
 Func<string,bool> stale=p=>roots.Contains(Path.GetDirectoryName(p),ci)&&!live.Contains(p)&&!File.Exists(p)&&!Directory.Exists(p);
 if(items.RemoveAll(p=>stale(p))>0)dirtyLinks=true;
 foreach(var g in groups)if(g.Paths.RemoveWhere(p=>stale(p))>0)dirtyLinks=true;
 if(initial)return;
 if(!changed&&!dirtyLinks)return;
 double y=scroll.VerticalOffset;var previousSelection=selected.ToArray();
 if(dirtyLinks){dirtyLinks=false;Save(items.Distinct(ci).ToList());}else RenderItems();
 selected.UnionWith(previousSelection.Intersect(results,ci));if(selected.Count>0)Highlight();
 scroll.ScrollToVerticalOffset(y);
 }
 void StartDesktop(){
 roots=roots.Where(x=>!string.IsNullOrEmpty(x)).Distinct(ci).ToArray();
 if(File.Exists(hiddenFile))hidden.UnionWith(File.ReadAllLines(hiddenFile));
 debounce.Tick+=delegate{debounce.Stop();RefreshDesktop(false);};
 rescan.Tick+=delegate{RefreshDesktop(false);};rescan.Start();
 foreach(var root in roots){
 try{if(!Directory.Exists(root))continue;
 var w=new FileSystemWatcher(root){NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.LastWrite|NotifyFilters.Attributes};
 w.Created+=(o,e)=>Schedule(e);w.Deleted+=(o,e)=>Schedule(e);w.Renamed+=(o,e)=>Schedule(e);w.Changed+=(o,e)=>Schedule(e);
 monitors.Add(w);w.EnableRaisingEvents=true;
 }catch(IOException){}catch(UnauthorizedAccessException){}}
 RefreshDesktop(true);
 }
 void StopDesktop(){debounce.Stop();rescan.Stop();foreach(var w in monitors)w.Dispose();monitors.Clear();}
 void Save(List<string> next){
 try{Directory.CreateDirectory(dir);File.WriteAllLines(file+".tmp",next);
 if(File.Exists(file))File.Replace(file+".tmp",file,file+".bak");else File.Move(file+".tmp",file);
 items=next;if(groups.Count>0){foreach(var g in groups)g.Paths.IntersectWith(Catalog());PersistGroups();}RenderItems();}catch(Exception ex){Error(ex);}}
 void Error(Exception ex){busy=true;MessageBox.Show(this,ex.Message,"桌面抽屉");busy=false;Activate();}
 void Add(IEnumerable<string> paths){if(hidden.RemoveWhere(p=>paths.Contains(p,ci))>0)WriteHidden();if(category==4&&paths.Any(p=>!live.Contains(p)))category=0;if(category>0&&category<4&&paths.Any(p=>Kind(p)!=category))category=0;if(category>=5)groups[category-5].Paths.UnionWith(paths);query.Clear();Save(items.Concat(paths).Distinct(StringComparer.OrdinalIgnoreCase).ToList());}
 [ComImport,Guid("D57C7288-D4AD-4768-BE02-9D969532D960"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface FolderPicker{
 [PreserveSig]int Show(IntPtr owner);
 void SetFileTypes();void SetFileTypeIndex();void GetFileTypeIndex();void Advise();void Unadvise();
 void SetOptions(uint flags);void GetOptions(out uint flags);
 void SetDefaultFolder();void SetFolder();void GetFolder();void GetCurrentSelection();void SetFileName();void GetFileName();
 void SetTitle([MarshalAs(UnmanagedType.LPWStr)]string s);
 void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)]string s);
 void SetFileNameLabel();void GetResult();void AddPlace();void SetDefaultExtension();void Close();void SetClientGuid();void ClearClientData();void SetFilter();
 void GetResults(out ShellItems items);
 }
 [ComImport,Guid("B63EA76D-1F85-456F-A19C-48159EFA858B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface ShellItems{
 void BindToHandler();void GetPropertyStore();void GetPropertyDescriptionList();void GetAttributes();
 void GetCount(out uint n);void GetItemAt(uint index,out ShellItem item);}
 [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface ShellItem{
 void BindToHandler();void GetParent();void GetDisplayName(uint mode,[MarshalAs(UnmanagedType.LPWStr)]out string path);}
 FolderPicker CreatePicker(){
 var picker=(FolderPicker)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")));
 uint flags;picker.GetOptions(out flags);
 picker.SetOptions(flags|0x20u|0x40u|0x200u|0x800u);
 picker.SetTitle("选择文件夹 · 按 Ctrl 多选或 Shift 连选");picker.SetOkButtonLabel("添加所选文件夹");
 return picker;}
 void PickFolders(){
 var picker=CreatePicker();
 try{
 int hr=picker.Show(new WindowInteropHelper(this).Handle);
 if(hr==unchecked((int)0x800704C7))return;
 Marshal.ThrowExceptionForHR(hr);
 ShellItems list;picker.GetResults(out list);
 try{uint n;list.GetCount(out n);var paths=new List<string>();
 for(uint i=0;i<n;i++){ShellItem entry;list.GetItemAt(i,out entry);
 try{string path;entry.GetDisplayName(0x80058000,out path);paths.Add(path);}finally{Marshal.ReleaseComObject(entry);}}
 if(paths.Count>0)Add(paths);}
 finally{Marshal.ReleaseComObject(list);}
 }finally{Marshal.ReleaseComObject(picker);}
 }
 HashSet<string> selected=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
 int anchor=-1;
 void Highlight(){
 for(int i=0;i<results.Count;i++){
 var tile=(Border)tiles.Children[i];tile.Background=selected.Contains(results[i])?B("#BC396CE0"):(Brush)tile.Tag;}
 count.Text=selected.Count>0?"已选 "+selected.Count+" 项":results.Count+" 项";}
 void SelectItem(string p,bool range){
 int end=results.IndexOf(p);
 if(range&&anchor>=0)selected.UnionWith(results.Skip(Math.Min(anchor,end)).Take(Math.Abs(end-anchor)+1));
 else{if(!selected.Add(p))selected.Remove(p);anchor=end;}
 Highlight();}
 void BatchMenu(Border tile,string p,ContextMenu normal){
 if(!selected.Contains(p)||selected.Count<2){tile.ContextMenu=normal;return;}
 var menu=new ContextMenu();menu.Items.Add(new MenuItem{Header="已选 "+selected.Count+" 项",IsEnabled=false});
 foreach(var group in groups){
 var g=group;var mi=new MenuItem{Header=new TextBlock{Text="加入分组 · "+g.Name}};
 mi.Click+=delegate{if(hidden.RemoveWhere(x=>selected.Contains(x))>0)WriteHidden();var added=selected.ToArray();SelectTab(groups.IndexOf(g)+5);Add(added);};menu.Items.Add(mi);}
 var create=new MenuItem{Header="新建分组并加入…"};
 create.Click+=delegate{var paths=selected.ToArray();int n=groups.Count;EditGroup(null);if(groups.Count>n)Add(paths);};menu.Items.Add(create);
 if(category>=5){var remove=new MenuItem{Header="从当前分组移除所选项"};remove.Click+=delegate{groups[category-5].Paths.ExceptWith(selected);PersistGroups();RenderItems();};menu.Items.Add(remove);}
 tile.ContextMenu=menu;
 }
 void PasteItems(object sender,KeyEventArgs e){
 if(!body.IsVisible||e.Key!=Key.V||Keyboard.Modifiers!=ModifierKeys.Control)return;
 try{if(!Clipboard.ContainsFileDropList())return;
 var paths=Clipboard.GetFileDropList().Cast<string>().ToArray();
 if(paths.Length>0){e.Handled=true;Add(paths);}}
 catch(Exception ex){Error(ex);}
 }
 void Pick(bool folder){
 busy=true;
 try{if(folder){PickFolders();}
 else{var d=new Microsoft.Win32.OpenFileDialog{Multiselect=true,DereferenceLinks=false};if(d.ShowDialog(this)==true)Add(d.FileNames);}}
 catch(Exception ex){Error(ex);}finally{busy=false;Activate();}}
 void Run(string p,bool locate){
 try{if(locate)Process.Start("explorer.exe","/select,\""+p+"\"");else Process.Start(new ProcessStartInfo(p){UseShellExecute=true});Toggle(false);}catch(Exception ex){Error(ex);}}
 TextBox query=new TextBox{Background=Brushes.Transparent,Foreground=Brushes.White,CaretBrush=Brushes.White,BorderThickness=new Thickness(0),FontSize=16,VerticalContentAlignment=VerticalAlignment.Center};
 class Group{
 public string Name;
 public HashSet<string> Paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
 }
 List<Group> groups=new List<Group>();
 string groupFile=Path.Combine(dir,"groups.tsv");
 string[] fixedTabs={"全部","应用与快捷方式","文件夹","文件","桌面"};
 StackPanel strip=new StackPanel{Orientation=Orientation.Horizontal};
 ScrollViewer tabView=new ScrollViewer{HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
 void LoadGroups(){
 groups.Clear();
 try{if(File.Exists(groupFile))foreach(string line in File.ReadAllLines(groupFile)){
 var parts=line.Split('\t');if(parts[0].Length==0)continue;
 var g=new Group{Name=parts[0]};g.Paths.UnionWith(parts.Skip(1));groups.Add(g);}}
 catch(Exception ex){Error(ex);}
 }
 void PersistGroups(){
 try{Directory.CreateDirectory(dir);File.WriteAllLines(groupFile+".tmp",groups.Select(g=>string.Join("\t",new[]{g.Name}.Concat(g.Paths))));
 if(File.Exists(groupFile))File.Replace(groupFile+".tmp",groupFile,groupFile+".bak");else File.Move(groupFile+".tmp",groupFile);}
 catch(Exception ex){Error(ex);LoadGroups();category=0;BuildTabs();}
 }
 void SelectTab(int idx){
 category=idx;RenderItems();FocusSearch();
 Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{if(category<tabs.Count)tabs[category].BringIntoView();}));
 }
 void EditGroup(Group g){
 busy=true;
 try{
 var win=new Window{Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,Title=g==null?"新建分组":"重命名分组",Width=380,Height=204,WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false};
 var shell=Box(18,"#192940");shell.BorderBrush=B("#7195BEDF");shell.BorderThickness=new Thickness(1);win.Content=shell;
 var box=new StackPanel{Margin=new Thickness(22,18,22,12)};shell.Child=box;box.Children.Add(Label(win.Title,18,"White"));
 var name=new TextBox{Text=g==null?"":g.Name,Foreground=Brushes.White,Background=B("#101C31"),CaretBrush=Brushes.White,Padding=new Thickness(8),FontSize=15,Margin=new Thickness(0,12,0,4),MaxLength=40};box.Children.Add(name);
 var hint=Label("输入分组名称，按 Enter 保存",12,"#B8CBE6");box.Children.Add(hint);
 var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};box.Children.Add(buttons);
 Action accept=()=>{string value=name.Text.Trim();
 if(value.Length==0||value.Any(char.IsControl)){hint.Text="请输入有效的分组名称";return;}
 if(fixedTabs.Concat(groups.Where(x=>x!=g).Select(x=>x.Name)).Contains(value,StringComparer.OrdinalIgnoreCase)){hint.Text="这个名字已经用过了，请换一个";return;}
 win.DialogResult=true;};
 buttons.Children.Add(ButtonBox("取消",()=>win.Close()));buttons.Children.Add(ButtonBox("保存",accept));
 win.Loaded+=delegate{name.Focus();name.SelectAll();};
 win.KeyDown+=(o,e)=>{if(e.Key==Key.Enter)accept();else if(e.Key==Key.Escape)win.Close();};
 if(win.ShowDialog()==true)SetGroup(g,name.Text.Trim());
 }finally{busy=false;Activate();FocusSearch();}
 }
 void SetGroup(Group g,string value){
 if(g==null){g=new Group();groups.Add(g);}else{if(homeKey=="G"+g.Name)SaveHome("G"+value);int at=order.IndexOf(g.Name);if(at>=0)order[at]=value;}g.Name=value;
 category=groups.IndexOf(g)+5;PersistGroups();BuildTabs();SaveOrder();query.Clear();SelectTab(category);
 }
 void DeleteGroup(Group g){
 busy=true;
 try{if(MessageBox.Show(this,"删除分组「"+g.Name+"」？项目仍保留在“全部”中，原文件不受影响。","删除分组",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
 if(homeKey=="G"+g.Name)SaveHome("F0");groups.Remove(g);category=0;PersistGroups();BuildTabs();SaveOrder();SelectTab(0);}
 finally{busy=false;}
 }
 List<string> order=new List<string>();
 Border dragged;
 bool sorting;
 double pointerStart,offsetStart;
 int insertion;
 DispatcherTimer pan=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(20)};
 string TabName(Border b){return ((TextBlock)b.Child).Text;}
 void SaveOrder(){
 try{Directory.CreateDirectory(dir);var path=Path.Combine(dir,"tabs.txt");
 File.WriteAllLines(path+".tmp",order);
 if(File.Exists(path))File.Replace(path+".tmp",path,null);else File.Move(path+".tmp",path);}
 catch(Exception ex){Error(ex);}
 }
 void LoadOrder(){
 var path=Path.Combine(dir,"tabs.txt");
 try{if(File.Exists(path))order=File.ReadAllLines(path).Distinct().ToList();}catch(IOException){}
 }
 void SortTabs(){
 var names=tabs.Select(TabName).ToList();
 order=order.Where(names.Contains).Concat(names).Distinct().ToList();
 foreach(string name in order)strip.Children.Add(tabs[names.IndexOf(name)]);
 }
 void Shift(Border tab,double target,bool animate){
 var tr=tab.RenderTransform as TranslateTransform;
 if(tr==null){tr=new TranslateTransform();tab.RenderTransform=tr;}
 double old=tr.X;
 tr.BeginAnimation(TranslateTransform.XProperty,null);
 tr.X=target;
 if(animate&&Math.Abs(old-target)>.1)tr.BeginAnimation(TranslateTransform.XProperty,new System.Windows.Media.Animation.DoubleAnimation(old,target,TimeSpan.FromMilliseconds(155)){EasingFunction=new System.Windows.Media.Animation.CubicEase(),FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop});
 }
 void StartTab(Border tab,double x){
 dragged=tab;sorting=false;pointerStart=x;offsetStart=tabView.HorizontalOffset;insertion=strip.Children.IndexOf(tab);
 }
 void DragTab(double x){
 if(dragged==null)return;
 if(!sorting){
 if(Math.Abs(x-pointerStart)<5)return;
 sorting=true;Panel.SetZIndex(dragged,10);dragged.Cursor=Cursors.SizeWE;
 dragged.Effect=new DropShadowEffect{ShadowDepth=2,BlurRadius=8,Opacity=.55};
 pan.Start();}
 dragged.Background=B("#477CEB");
 int original=strip.Children.IndexOf(dragged);
 double originX=0;
 for(int i=0;i<original;i++)originX+=((Border)strip.Children[i]).DesiredSize.Width;
 double w=dragged.DesiredSize.Width;
 double pos=Limit(originX+x-pointerStart+tabView.HorizontalOffset-offsetStart,0,strip.ActualWidth-w);
 Shift(dragged,pos-originX,false);
 double cursor=0;int dest=0;
 foreach(Border t in strip.Children){
 if(t==dragged)continue;
 double width=t.DesiredSize.Width;if(pos>cursor+width*.5)dest++;cursor+=width;}
 if(dest==insertion)return;
 insertion=dest;
 for(int i=0;i<strip.Children.Count;i++){
 var t=(Border)strip.Children[i];if(t==dragged)continue;
 Shift(t,i>original&&i<=dest?-w:i<original&&i>=dest?w:0,true);}
 }
 void EndTab(bool commit){
 if(dragged==null)return;
 var current=dragged;dragged=null;pan.Stop();
 bool moved=sorting;sorting=false;
 if(current.IsMouseCaptured)current.ReleaseMouseCapture();
 if(!moved)return;
 current.Cursor=Cursors.Hand;current.Effect=null;
 current.Background=B(tabs[category]==current?"#396CE0":"Transparent");
 Panel.SetZIndex(current,0);
 int old=strip.Children.IndexOf(current);
 if(commit&&old!=insertion){
 var before=strip.Children.Cast<Border>().ToDictionary(t=>t,t=>t.TranslatePoint(new Point(),strip).X);
 strip.Children.Remove(current);strip.Children.Insert(insertion,current);
 double left=0;
 foreach(Border t in strip.Children){
 Shift(t,before[t]-left-t.Margin.Left,false);left+=t.DesiredSize.Width;}
 order=strip.Children.Cast<Border>().Select(TabName).ToList();SaveOrder();
 }
 foreach(Border t in strip.Children)Shift(t,0,true);
 }
 void WireTab(Border tab,int idx){
 tab.RenderTransform=new TranslateTransform();
 tab.PreviewMouseLeftButtonDown+=(o,e)=>{if(tab.CaptureMouse()){StartTab(tab,e.GetPosition(tabView).X);e.Handled=true;}};
 tab.MouseMove+=(o,e)=>{if(dragged==tab)DragTab(e.GetPosition(tabView).X);};
 tab.PreviewMouseLeftButtonUp+=(o,e)=>{if(dragged!=tab)return;e.Handled=true;bool click=!sorting;EndTab(true);if(click)SelectTab(idx);};
 tab.LostMouseCapture+=delegate{if(dragged==tab)EndTab(false);};
 }
 void BuildTabs(){
 EndTab(false);strip.Children.Clear();tabs.Clear();
 foreach(string text in fixedTabs.Concat(groups.Select(x=>x.Name))){
 int idx=tabs.Count;var tab=ButtonBox(text,()=>SelectTab(idx));tab.CornerRadius=new CornerRadius(15);
 tab.MouseLeave+=delegate{if(dragged!=tab)tab.Background=B(category==idx?"#396CE0":"Transparent");};
 if(idx==4)tab.ToolTip="自动同步个人桌面和公共桌面 · F5 刷新";if(idx>=5){
 Group g=groups[idx-5];tab.ToolTip=g.Name+"  ·  右键管理分组";
 var label=(TextBlock)tab.Child;label.MaxWidth=130;label.TextTrimming=TextTrimming.CharacterEllipsis;
 var menu=new ContextMenu();var rename=new MenuItem{Header="重命名"};rename.Click+=delegate{EditGroup(g);};menu.Items.Add(rename);
 var delete=new MenuItem{Header="删除分组"};delete.Click+=delegate{DeleteGroup(g);};menu.Items.Add(delete);tab.ContextMenu=menu;
 tab.Drop+=(o,e)=>{var paths=e.Data.GetData(DataFormats.FileDrop) as string[];if(paths!=null){SelectTab(idx);Add(paths);e.Handled=true;}};
 }
 WireTab(tab,idx);tabs.Add(tab);}SortTabs();
 }
 void GroupMenu(ContextMenu menu,string p){
 var sub=new MenuItem{Header="管理分组"};
 foreach(var group in groups){
 var g=group;var mi=new MenuItem{Header=new TextBlock{Text=g.Name},IsCheckable=true,IsChecked=g.Paths.Contains(p)};
 mi.Click+=delegate{if(mi.IsChecked){if(hidden.Remove(p))WriteHidden();g.Paths.Add(p);}else g.Paths.Remove(p);PersistGroups();RenderItems();};sub.Items.Add(mi);}
 menu.Items.Add(sub);
 if(category>=5){var remove=new MenuItem{Header="从当前分组移除"};var current=groups[category-5];remove.Click+=delegate{current.Paths.Remove(p);PersistGroups();RenderItems();};menu.Items.Add(remove);}
 }
 int category;
 List<Border> tabs=new List<Border>();
 List<string> results=new List<string>();
 ScrollViewer scroll=new ScrollViewer();
 Dictionary<string,int> kinds=new Dictionary<string,int>();
 int Kind(string p){
 int k;if(kinds.TryGetValue(p,out k))return k;
 return kinds[p]=Directory.Exists(p)?2:new[]{".exe",".lnk",".url",".appref-ms",".bat",".cmd"}.Contains(Path.GetExtension(p).ToLowerInvariant())?1:3;}
 readonly string docsPath=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
 readonly string photosPath=Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
 readonly string desktopPath=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
 string Display(string p){
 if(p==desktopPath)return "桌面";
 if(p==docsPath)return "文档";
 if(p==photosPath)return "图片";
 if(p==Path.Combine(Environment.SystemDirectory,"notepad.exe"))return "记事本";
 if(p==Path.Combine(Environment.SystemDirectory,"calc.exe"))return "计算器";
 string n=Path.GetFileName(p);return n==""?p:Kind(p)==1?Path.GetFileNameWithoutExtension(n):n;}
 void FocusSearch(){Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{if(opened&&body.IsVisible){query.Focus();Keyboard.Focus(query);}}));}
 // Immutable directory snapshots are shared by the indexer and query workers.
 sealed class FolderNames{
 public string DirectoryPath;
 public string[] Names; public string SearchText;
 }
 volatile FolderNames[] index=new FolderNames[0];
 volatile int indexedFolders;
 volatile bool scanning;
 volatile int generation;
 volatile bool stopped;
 DispatcherTimer indexTimer=new DispatcherTimer{Interval=TimeSpan.FromMinutes(15)};
 DispatcherTimer searchDelay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(65)};
 void StartIndex(){
 if(scanning||stopped)return;
 scanning=true;
 var worker=new System.Threading.Thread(new System.Threading.ThreadStart(Scan));
 worker.IsBackground=true;worker.Priority=System.Threading.ThreadPriority.BelowNormal;worker.Start();
 }
 void Scan(){
 try{
 var pending=new Queue<string>();
 var seen=new HashSet<string>(ci);
 var data=new List<FolderNames>();bool first=index.Length==0;
 var clock=Stopwatch.StartNew();
 foreach(var p in new[]{desktopPath,docsPath,Environment.GetFolderPath(Environment.SpecialFolder.Programs),Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),photosPath})
 if(!string.IsNullOrWhiteSpace(p))pending.Enqueue(p);
 foreach(var drive in DriveInfo.GetDrives()){
 try{if(drive.DriveType==DriveType.Fixed&&drive.IsReady)pending.Enqueue(drive.Name);}catch(IOException){}}
 while(pending.Count!=0&&!stopped){
 string path=pending.Dequeue();
 if(!seen.Add(path))continue;
 try{
 var names=new List<string>();
 foreach(var entry in new DirectoryInfo(path).EnumerateFileSystemInfos()){
 if(stopped)return;
 var flags=entry.Attributes;
 if((flags&(FileAttributes.Hidden|FileAttributes.System))!=0)continue;
 names.Add(entry.Name);
 if((flags&FileAttributes.Directory)!=0&&(flags&FileAttributes.ReparsePoint)==0)pending.Enqueue(entry.FullName);
 }
 if(names.Count>0)data.Add(new FolderNames{DirectoryPath=path,Names=names.ToArray(),SearchText=string.Join("\n",names).ToUpperInvariant()});
 }catch(UnauthorizedAccessException){}catch(IOException){}catch(System.Security.SecurityException){}catch(ArgumentException){}
 if(first&&clock.ElapsedMilliseconds>1500){index=data.ToArray();indexedFolders=index.Length;clock.Restart();RefreshQuery();}
 }
 if(!stopped)index=data.ToArray();
 }catch(Exception ex){Debug.WriteLine(ex.Message);}
 finally{scanning=false;RefreshQuery();}
 }
 void RefreshQuery(){
 if(stopped||Dispatcher.HasShutdownStarted)return;
 Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
 if(opened&&query.Text.Trim().Length>0&&selected.Count==0&&scroll.VerticalOffset<1)RenderItems();
 }));
 }
 void QueueQuery(){generation++;searchDelay.Stop();searchDelay.Start();}
 void SearchDisk(){
 searchDelay.Stop();string keyword=query.Text.Trim().Replace('/','\\');
 if(keyword.Length==0)return;
 var snapshot=index;int ticket=generation;
 System.Threading.ThreadPool.QueueUserWorkItem(delegate{
 var exact=new List<string>();var starts=new List<string>();var contains=new List<string>();
 string upper=keyword.ToUpperInvariant();bool byPath=keyword.Contains("\\");
 foreach(var folder in snapshot){
 if(stopped||ticket!=generation)return;
 if(!byPath&&folder.SearchText.IndexOf(upper,StringComparison.Ordinal)<0)continue;
 foreach(string name in folder.Names){
 string key=byPath?Path.Combine(folder.DirectoryPath,name):name;
 int hit=key.IndexOf(keyword,StringComparison.OrdinalIgnoreCase);
 if(hit<0)continue;
 var bucket=hit!=0?contains:key.Length==keyword.Length?exact:starts;
 if(bucket.Count<100)bucket.Add(Path.Combine(folder.DirectoryPath,name));
 }
 }
 var matches=exact.Concat(starts).Concat(contains).Where(p=>File.Exists(p)||Directory.Exists(p)).Take(61).ToArray();
 if(stopped||ticket!=generation)return;
 Dispatcher.BeginInvoke(new Action(()=>{
 if(ticket!=generation||selected.Count>0)return;
 var extra=matches.Except(results,ci).Take(60).ToList();
 if(extra.Count>0){
 if(results.Count==0)tiles.Children.Clear();
 foreach(var p in extra){results.Add(p);AppendTile(p,keyword);}
 }
 count.Text=results.Count+" 项"+(scanning?" · 已扫 "+indexedFolders+" 目录":matches.Length>60?" · 前 60 个磁盘结果":"");
 if(results.Count==0&&tiles.Children.Count>0)((TextBlock)tiles.Children[0]).Text=scanning?"正在建立本机索引，可继续输入…":"未找到匹配项，换个关键词试试";
 }));
 });
 }
 void RenderItems(){generation++;searchDelay.Stop();selected.Clear();anchor=-1;
 string q=query.Text.Trim();
 for(int j=0;j<tabs.Count;j++){tabs[j].Background=B(category==j?"#396CE0":"Transparent");}
 results=(q.Length==0&&category==4?live.OrderBy(p=>Path.GetFileName(p),ci).AsEnumerable():Catalog()).Where(p=>(q.Length!=0||category==4||category==0||(category>=5?groups[category-5].Paths.Contains(p):Kind(p)==category))&&(q.Length==0||(Display(p)+" "+p).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0)).OrderByDescending(p=>q.Length>0&&Display(p).StartsWith(q,StringComparison.OrdinalIgnoreCase)).ToList();
 scroll.ScrollToTop();tiles.Children.Clear();count.Text=results.Count+" 项";
 foreach(var path in results)AppendTile(path,q);if(q.Length>0){QueueQuery();count.Text="全局搜索中…";} if(results.Count==0){var hint=Label(q.Length>0?"正在搜索本机…":category>=5&&q==""?"拖入文件或快捷方式，或在“全部”中右键项目 → 管理分组":items.Count>0?"没有匹配项，试试其他关键词或分类":"把应用快捷方式、文件或文件夹拖到这里",15,"#D8E8FF");hint.Margin=new Thickness(18,48,0,0);tiles.Children.Add(hint);}}
 void AppendTile(string path,string q){
 string p=path;var tile=Box(16,"#10FFFFFF");tile.Height=86;tile.Margin=new Thickness(4);var normal=B(q!=""&&p==results[0]?"#54498AFF":"#10FFFFFF");tile.Background=normal;tile.Cursor=Cursors.Hand;tile.ToolTip=new TextBlock{Text=Display(p)+Environment.NewLine+p,TextWrapping=TextWrapping.Wrap,MaxWidth=460};ToolTipService.SetInitialShowDelay(tile,300);
 var stack=new StackPanel{Margin=new Thickness(5,7,5,0)};
 stack.Children.Add(new Image{Source=IconFor(p),Width=36,Height=36,Margin=new Thickness(0,0,0,4)});
 string name=Display(p); var t=Label(name,12,"White");t.TextWrapping=TextWrapping.Wrap;t.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;t.LineHeight=17;t.MaxHeight=34;t.TextAlignment=TextAlignment.Center;t.TextTrimming=TextTrimming.CharacterEllipsis;stack.Children.Add(t);tile.Child=stack;
 tile.Tag=normal;tile.MouseEnter+=delegate{if(!selected.Contains(p))tile.Background=B("#22FFFFFF");};tile.MouseLeave+=delegate{tile.Background=selected.Contains(p)?B("#BC396CE0"):normal;};
 tile.MouseLeftButtonUp+=(o,e)=>{e.Handled=true;if((Keyboard.Modifiers&(ModifierKeys.Control|ModifierKeys.Shift))!=0)SelectItem(p,(Keyboard.Modifiers&ModifierKeys.Shift)!=0);else Run(p,false);};
 tile.PreviewMouseRightButtonDown+=delegate{
 var m=new ContextMenu();Action<string,Action> entry=(s,a)=>{var mi=new MenuItem{Header=s};mi.Click+=delegate{a();};m.Items.Add(mi);};
 entry("打开",()=>Run(p,false));entry("打开所在位置",()=>Run(p,true));if(!items.Contains(p,ci)&&!live.Contains(p)){entry("加入抽屉",()=>{category=0;Add(new[]{p});});if(category>=5)entry("加入当前分组",()=>Add(new[]{p}));}else{entry("移到最前",()=>Save(new[]{p}.Concat(items.Where(x=>x!=p)).ToList()));if(groups.Count>0)GroupMenu(m,p);if(hidden.Contains(p))entry("恢复到全部",()=>Add(new[]{p}));else entry(live.Contains(p)?"从全部隐藏":"从抽屉移除",()=>RemoveItem(p));}
 BatchMenu(tile,p,m);};tiles.Children.Add(tile);}
 Border handle;
 DockPanel body;
 StackPanel settings;
 int edge=0,length=156,alpha=90;
 double fraction=.5;
 bool moving,locked;
 Point origin;
 DateTime down;
 string prefs=Path.Combine(dir,"appearance.txt");
 const string runKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
 const string runName="DeskDrawerCN";
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,System.Text.StringBuilder s,int n);
 [StructLayout(LayoutKind.Sequential)]struct Bounds{public int Left,Top,Right,Bottom;}
 [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out Bounds rect);
 [DllImport("user32.dll")]static extern bool IsZoomed(IntPtr h);
 [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
 bool CoversScreen(IntPtr h){
 if(h==IntPtr.Zero||h==new WindowInteropHelper(this).Handle||IsIconic(h))return false;
 var s=new System.Text.StringBuilder(128);GetClassName(h,s,128);
 switch(s.ToString()){case "Progman":case "WorkerW":case "Shell_TrayWnd":case "Shell_SecondaryTrayWnd":return false;}
 var screen=F.Screen.PrimaryScreen.Bounds;
 Bounds b;if(!GetWindowRect(h,out b))return false;
 if(IsZoomed(h)&&F.Screen.FromHandle(h).Primary)return true;
 return b.Left<=screen.Left+1&&b.Top<=screen.Top+1&&b.Right>=screen.Right-1&&b.Bottom>=screen.Bottom-1;
 }
 int style;
 string[] styles={"冰晶","极简白","曜石","极光","晚霞","星点"};
 Border Skin(int i,double width){if(i==6&&userBar!=null){var custom=Box(4,"Transparent");custom.Width=width;custom.Height=8;custom.Background=userBar;return custom;}
 double thick=i==1?4:i==5?10:8;
 var line=Box(6,"Transparent");line.Width=width;line.Height=thick;
 var glow=new DropShadowEffect{BlurRadius=5,ShadowDepth=1,Opacity=.72};
 line.Effect=glow;
 if(i==0||i==2){
 line.BorderThickness=new Thickness(1);line.BorderBrush=B(i==0?"#DBFFFFFF":"#8899ACCA");
 line.Background=new LinearGradientBrush(i==0?Color.FromArgb(224,246,251,255):Color.FromRgb(69,76,96),i==0?Color.FromArgb(165,146,174,205):Color.FromRgb(12,15,23),90);
 }else if(i==1)line.Background=Brushes.White;
 else if(i==5){
 var grid=new Grid();line.Child=grid;
 for(int j=-2;j<=2;j++){
 var dot=Box(5,j==0?"#FFFFFF":"#A8DDFF");dot.Height=dot.Width=10-2*Math.Abs(j);dot.RenderTransform=new TranslateTransform(j*(width-12)/4,0);grid.Children.Add(dot);}
 }else{
 var g=new LinearGradientBrush();g.StartPoint=new Point(0,.5);g.EndPoint=new Point(1,.5);
 string[] colors=i==3?new[]{"#50FBD3","#53B1FF","#BD82FF"}:new[]{"#FFE88B","#FF876F","#FC60BB"};
 for(int j=0;j<3;j++)g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(colors[j]),j*.5));
 line.Background=g;glow.Color=g.GradientStops[1].Color;glow.ShadowDepth=0;glow.BlurRadius=10;glow.Opacity=.95;}
 return line;
 }
 void StylePicker(){
 var row=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,12,0,0)};
 row.Children.Add(Label("横条外观　",14,"White"));settings.Children.Add(row);
 for(int j=0;j<styles.Length;j++){
 int index=j;var card=Box(10,j==style?"#465DBAFF":"#3909172B");card.Cursor=Cursors.Hand;
 card.BorderThickness=new Thickness(1);card.BorderBrush=B(j==style?"#83E2FF":"#22FFFFFF");card.Margin=new Thickness(6,0,0,0);card.Width=94;
 var stack=new StackPanel();var sample=Skin(j,62);var slot=new Grid{Height=24};slot.Children.Add(sample);stack.Children.Add(slot);
 var name=Label(styles[j],12,"White");name.HorizontalAlignment=HorizontalAlignment.Center;name.Margin=new Thickness(0,0,0,4);stack.Children.Add(name);
 card.Child=stack;card.MouseLeftButtonUp+=(o,e)=>{e.Handled=true;style=index;SavePrefs();Place();Settings();};row.Children.Add(card);}
 } void Watch(){
 if(opened||busy||held||exiting)return;
 var active=GetForegroundWindow();if(active==IntPtr.Zero)return;if(!CoversScreen(active)){if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;if(!IsVisible)Show();}
 else if(IsVisible)Hide();
 }
 double Limit(double x,double a,double b){return Math.Max(a,Math.Min(b,x));}
 void ReadPrefs(){
 try{var a=File.ReadAllLines(prefs).Select(int.Parse).ToArray();
 if(a.Length>=5){if(a.Length>=8){theme=(int)Limit(a[6],0,6);opacity=(int)Limit(a[7],50,100);}if(a.Length>5)style=(int)Limit(a[5],0,6);edge=(int)Limit(a[0],0,3);fraction=Limit(a[1]/10000.0,0,1);length=(int)Limit(a[2],80,320);alpha=(int)Limit(a[3],30,100);locked=a[4]==1;}}
 catch(IOException){}catch(FormatException){}catch(OverflowException){}
 }
 void SavePrefs(){
 try{Directory.CreateDirectory(dir);File.WriteAllLines(prefs,new[]{edge,(int)Math.Round(fraction*10000),length,alpha,locked?1:0,style,theme,opacity}.Select(x=>x.ToString()));}catch(Exception ex){Error(ex);}
 }
 void Place(){
 Rect r=SystemParameters.WorkArea;bool side=edge>=2;
 double size=length+32;
 double cx=r.Left+Limit(r.Width*fraction,size/2,r.Width-size/2);
 double cy=r.Top+Limit(r.Height*fraction,size/2,r.Height-size/2);
 handle.Visibility=opened?Visibility.Collapsed:Visibility.Visible;
 panel.Visibility=opened?Visibility.Visible:Visibility.Collapsed;
 bar=Skin(style,length);if(side)bar.LayoutTransform=new RotateTransform(90);bar.Opacity=alpha/100.0;handle.Child=bar;
 Width=opened?Math.Min(880,r.Width):side?24:size;
 Height=opened?Math.Min(464,r.Height):side?size:24;
 double gap=opened?0:3;
 Left=side?(edge==2?r.Left+gap:r.Right-gap-Width):Limit(cx-Width/2,r.Left,r.Right-Width);
 Top=side?Limit(cy-Height/2,r.Top,r.Bottom-Height):(edge==0?r.Bottom-gap-Height:r.Top+gap);
 }
 void Toggle(bool show){
 if(!show){
 if(!opened)return;
 opened=false;EndTab(false);
 Hide();
 Place();
 Watch();
 int home=HomeIndex();bool filtered=category!=home;category=home;
 if(query.Text.Length>0)query.Clear();
 else if(filtered)RenderItems();
 else {if(selected.Count>0){selected.Clear();anchor=-1;Highlight();}scroll.ScrollToTop();}
 return;
 }
 opened=true;
 settings.Visibility=Visibility.Collapsed;body.Visibility=Visibility.Visible;
 Place(); if(WindowState!=WindowState.Normal)WindowState=WindowState.Normal;
 Show();Activate();FocusSearch();Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{if(opened&&body.IsVisible&&category<tabs.Count)tabs[category].BringIntoView();}));
 var move=new TranslateTransform();panel.RenderTransform=move;
 move.BeginAnimation(edge<2?TranslateTransform.YProperty:TranslateTransform.XProperty,new System.Windows.Media.Animation.DoubleAnimation(edge==0||edge==3?22:-22,0,TimeSpan.FromMilliseconds(160)){EasingFunction=new System.Windows.Media.Animation.QuadraticEase()});

 }
 Point CursorPoint(){
 var p=F.Cursor.Position;var m=PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;return m.Transform(new Point(p.X,p.Y));}
 void MoveBar(){
 if(!held||locked)return;
 Point p=CursorPoint();Vector v=p-origin;
 if(v.Length<5&&!moving)return;
 if(!moving&&(down.AddMilliseconds(350)<DateTime.UtcNow||v.Length>125||(edge<2?Math.Abs(v.X)>Math.Abs(v.Y):Math.Abs(v.Y)>Math.Abs(v.X))))moving=true;
 if(!moving)return;
 var r=SystemParameters.WorkArea;
 double[] dist={r.Bottom-p.Y,p.Y-r.Top,p.X-r.Left,r.Right-p.X};
 edge=Array.IndexOf(dist,dist.Min());
 fraction=Limit(edge<2?(p.X-r.Left)/r.Width:(p.Y-r.Top)/r.Height,0,1);Place();
 }
 int theme=0,opacity=96;
 string[] themes={"极光海岸","落日群山","月下松林","星云","石墨黑","经典蓝"};
 Brush[] paints=new Brush[6];
 Color Tint(string hex){return (Color)ColorConverter.ConvertFromString(hex);}
 Brush Scene(int n){
 if(paints[n]!=null)return paints[n];
 string[] sky={"#0B193E","#301D46","#071D30","#110E2B","#30343D","#203958"};
 string[] horizon={"#176076","#CD674F","#337D78","#422161","#101116","#1A1731"};
 var group=new DrawingGroup();var rect=new Rect(0,0,850,420);
 using(var g=group.Open()){
 g.PushClip(new RectangleGeometry(rect));
 g.DrawRectangle(new LinearGradientBrush(Tint(sky[n]),Tint(horizon[n]),n>=4?35:90),null,rect);
 Action<double,double,double,double,string> glow=(x,y,w,h,c)=>{
 var col=Tint(c);var fade=Color.FromArgb(0,col.R,col.G,col.B);
 g.DrawEllipse(new RadialGradientBrush(col,fade),null,new Point(x,y),w,h);};
 Action<string,Brush> shape=(path,fill)=>g.DrawGeometry(fill,null,Geometry.Parse(path));
 var rand=new Random(26);
 if(n==0||n==3){
 glow(660,100,380,255,n==0?"#A95458F6":"#C19038E1");
 glow(172,288,380,240,n==0?"#9822F8CE":"#9B2458DC");
 if(n==0){
 shape("M-10,260 C180,35 340,375 610,100 Q738,-14 865,50 L865,-80 L-10,-80 Z",new LinearGradientBrush(Tint("#0010CAC7"),Tint("#7933F1DD"),78));
 shape("M-10,295 C160,80 420,410 720,90 L900,-80 L900,420 L-10,420 Z",new LinearGradientBrush(Tint("#6565AAFF"),Tint("#00030026"),65));
 }else glow(510,214,330,110,"#70DE66B4");}
 if(n<4)for(int k=0;k<(n==3?310:75);k++){
 double r=.35+rand.NextDouble()*1.15;
 g.DrawEllipse(B(k%5==0?"#ACFFFFFF":"#59FFFFFF"),null,new Point(rand.Next(850),rand.Next(n==3?420:190)),r,r);}
 if(n==1||n==2){
 glow(670,211,200,195,n==1?"#E3FFA053":"#9E80FFDB");
 g.DrawEllipse(B(n==1?"#FFDB98":"#CBF8EE"),null,new Point(670,211),43,43);
 if(n==2)g.DrawEllipse(B("#397579"),null,new Point(689,197),38,38);}
 if(n<3){
 shape("M0,271 L115,229 169,243 257,191 357,250 409,232 531,289 618,242 707,273 809,204 850,227 V420 H0Z",B(new[]{"#6330346F","#98593259","#AA194858"}[n]));
 shape("M0,268 Q120,281 249,338 Q350,315 513,259 L639,309 745,264 850,288 V420 H0Z",B(new[]{"#A0153360","#9D402248","#BC103B43"}[n]));
 shape("M0,307 Q289,425 528,348 Q728,273 850,320 V420 H0Z",B(new[]{"#152345","#231832","#09242D"}[n]));
 if(n==2)for(int k=0;k<130;k++){
 double x=rand.Next(850),h=rand.Next(14,85);
 g.PushTransform(new TranslateTransform(x,377-57*Math.Cos(x/132)));g.PushTransform(new ScaleTransform(h/65,h/65));
 shape("M0,-65 L-9,-36 -5,-38 -13,-20 -8,-22 -17,0 17,0 8,-22 13,-20 5,-38 9,-36Z",B("#09242D"));g.Pop();g.Pop();}
 }
 if(n<4)g.DrawRectangle(new LinearGradientBrush(Tint("#65111A32"),Tint("#93060B1F"),90),null,rect);
 g.Pop();}
 var brush=new DrawingBrush(group){Stretch=Stretch.Fill};brush.Freeze();return paints[n]=brush;
 }
 Brush userPanel,userBar;
 string PicturePath(bool isBar){return Path.Combine(dir,isBar?"handle.png":"panel.png");}
 System.Windows.Media.Imaging.BitmapSource ReadPicture(string path,bool isBar){
 if(new FileInfo(path).Length>20*1024*1024)throw new InvalidDataException("图片不能超过 20 MB。");
 using(var stream=File.OpenRead(path)){
 var meta=System.Windows.Media.Imaging.BitmapDecoder.Create(stream,System.Windows.Media.Imaging.BitmapCreateOptions.DelayCreation,System.Windows.Media.Imaging.BitmapCacheOption.None);
 var f=meta.Frames[0];int w=f.PixelWidth,h=f.PixelHeight;
 if(w<1||h<1||(long)w*h>32000000)throw new InvalidDataException("图片像素数不能超过 3200 万。");
 stream.Position=0;
 var img=new System.Windows.Media.Imaging.BitmapImage();
 img.BeginInit();img.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;img.StreamSource=stream;
 int max=isBar?1280:1920;if(w>max||h>max){if(w>=h)img.DecodePixelWidth=max;else img.DecodePixelHeight=max;}
 img.EndInit();img.Freeze();return img;}}
 Brush PictureBrush(System.Windows.Media.Imaging.BitmapSource img,bool isBar){
 var brush=new ImageBrush(img){Stretch=isBar?Stretch.Fill:Stretch.UniformToFill};
 if(isBar){brush.Freeze();return brush;}
 var drawing=new DrawingGroup();var area=new Rect(0,0,850,440);
 using(var dc=drawing.Open()){dc.DrawRectangle(B("#14213A"),null,area);dc.DrawRectangle(brush,null,area);dc.DrawRectangle(B("#72071122"),null,area);}
 var result=new DrawingBrush(drawing){Stretch=Stretch.UniformToFill};result.Freeze();return result;}
 void LoadPictures(){
 foreach(bool small in new[]{true,false}){
 try{string p=PicturePath(small);if(!File.Exists(p))continue;
 var b=PictureBrush(ReadPicture(p,small),small);if(small)userBar=b;else userPanel=b;}
 catch(Exception){continue;}}
 if(theme==6&&userPanel==null)theme=0;if(style==6&&userBar==null)style=0;}
 void PickPicture(bool small){
 busy=true;
 try{
 var d=new Microsoft.Win32.OpenFileDialog{Title=small?"选择横条图片":"选择背景图片",Filter="PNG / JPEG / BMP|*.png;*.jpg;*.jpeg;*.bmp"};
 if(d.ShowDialog(this)!=true)return;
 var img=ReadPicture(d.FileName,small);
 Directory.CreateDirectory(dir);string path=PicturePath(small);
 var enc=new System.Windows.Media.Imaging.PngBitmapEncoder();enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(img));
 using(var output=File.Create(path+".tmp"))enc.Save(output);
 if(File.Exists(path))File.Replace(path+".tmp",path,null);else File.Move(path+".tmp",path);
 if(small)userBar=PictureBrush(img,true);else userPanel=PictureBrush(img,false);
 ChoosePicture(small,true);
 }catch(Exception ex){Error(ex);}finally{busy=false;Activate();}}
 void ChoosePicture(bool small,bool enable){
 if(small)style=enable?6:0;else theme=enable?6:0;
 SavePrefs();ApplyScene();Place();PicturePage();}
 void PicturePage(){
 settings.Children.Clear();
 var top=new DockPanel();settings.Children.Add(top);
 var back=ButtonBox("返回设置",Settings);DockPanel.SetDock(back,Dock.Right);top.Children.Add(back);
 var done=ButtonBox("查看抽屉",()=>Toggle(true));DockPanel.SetDock(done,Dock.Right);top.Children.Add(done);
 top.Children.Add(Label("自定义图片",20,"White"));
 var note=Label("PNG、JPG / JPEG、BMP  ·  每张不超过 20 MB 和 3200 万像素  ·  图片仅保存在本机",13,"#D8E8FF");note.Margin=new Thickness(0,12,0,12);settings.Children.Add(note);
 foreach(bool small in new[]{false,true}){
 bool isBar=small;var b=small?userBar:userPanel;bool active=small?style==6:theme==6;
 var row=Box(16,"#890C172C");row.Padding=new Thickness(15);row.Margin=new Thickness(0,0,0,10);settings.Children.Add(row);
 var line=new DockPanel();row.Child=line;
 var preview=Box(10,"#253657");preview.Width=190;preview.Height=98;preview.Margin=new Thickness(0,0,20,0);line.Children.Add(preview);
 if(small){var sample=Skin(b==null?style:6,156);preview.Child=sample;}
 else preview.Background=b??Scene(theme);
 var info=new StackPanel();line.Children.Add(info);
 info.Children.Add(Label((small?"横条外观":"面板背景")+(active?"   ·   已使用自定义图片":""),16,"White"));
 var tip=Label(small?"建议 624 × 32 像素，透明 PNG 最佳。按长度拉伸，竖放时自动旋转。":"建议 1700 × 880 像素。居中裁切并加深底色，请将主体放在中间。",13,"#CADBF0");tip.Margin=new Thickness(0,7,0,10);info.Children.Add(tip);
 var actions=new StackPanel{Orientation=Orientation.Horizontal};info.Children.Add(actions);
 actions.Children.Add(ButtonBox(b==null?"选择图片":"更换图片",()=>PickPicture(isBar)));
 if(b!=null)actions.Children.Add(ButtonBox(active?"恢复默认":"使用此图",()=>ChoosePicture(isBar,!active)));
 }}
 void ApplyScene(){var b=(theme==6?userPanel:Scene(theme)).Clone();b.Opacity=opacity/100.0;panel.Background=b;}
 void BackgroundPage(){
 settings.Children.Clear();
 var row=new DockPanel();settings.Children.Add(row);
 var back=ButtonBox("返回设置",Settings);DockPanel.SetDock(back,Dock.Right);row.Children.Add(back);
 row.Children.Add(Label("面板背景",21,"White"));
 var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Rows=2,Height=246,Margin=new Thickness(-5,10,-5,8)};settings.Children.Add(grid);
 for(int i=0;i<themes.Length;i++){
 int idx=i;var card=Box(14,"Transparent");card.Margin=new Thickness(5);card.Cursor=Cursors.Hand;
 card.BorderThickness=new Thickness(2);card.BorderBrush=B(i==theme?"#89F7FF":"#44FFFFFF");card.Background=Scene(i);
 var tag=Box(8,"#BF0A1328");tag.HorizontalAlignment=HorizontalAlignment.Left;tag.VerticalAlignment=VerticalAlignment.Bottom;tag.Margin=new Thickness(9);tag.Padding=new Thickness(10,4,10,4);
 tag.Child=Label((i==theme?"✓  ":"")+themes[i],13,"White");card.Child=tag;grid.Children.Add(card);
 card.MouseLeftButtonUp+=(o,e)=>{e.Handled=true;theme=idx;ApplyScene();SavePrefs();BackgroundPage();};}
 var line=new DockPanel();settings.Children.Add(line);line.Children.Add(Label("背景不透明度　",14,"White"));
 var value=Label(opacity+"%",14,"White");value.Width=55;value.TextAlignment=TextAlignment.Right;DockPanel.SetDock(value,Dock.Right);line.Children.Add(value);
 var slider=new Slider{Minimum=50,Maximum=100,Value=opacity,IsSnapToTickEnabled=true,TickFrequency=1};
 slider.ValueChanged+=delegate{opacity=(int)slider.Value;value.Text=opacity+"%";ApplyScene();};
 slider.LostMouseCapture+=delegate{SavePrefs();};slider.KeyUp+=delegate{SavePrefs();};line.Children.Add(slider);
 var done=ButtonBox("查看抽屉",()=>Toggle(true));done.HorizontalAlignment=HorizontalAlignment.Right;done.Margin=new Thickness(0,10,0,0);settings.Children.Add(done);
 }
 void ExitDrawer(){exiting=true;timer.Stop();Close();}
 string homeKey="F0";
 string HomeKey(int index){return index<fixedTabs.Length?"F"+index:"G"+groups[index-fixedTabs.Length].Name;}
 int HomeIndex(){return Enumerable.Range(0,tabs.Count).FirstOrDefault(i=>HomeKey(i)==homeKey);}
 void SaveHome(string key){
 try{Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,"home.txt"),key);homeKey=key;}
 catch(Exception ex){Error(ex);}
 }
 void LoadHome(){
 var path=Path.Combine(dir,"home.txt");
 try{homeKey=File.Exists(path)?File.ReadAllText(path):"F0";}catch(IOException){homeKey="F0";}
 homeKey=HomeKey(HomeIndex());
 }
 void HomeRow(CheckBox auto){
 var row=new DockPanel{LastChildFill=false};
 settings.Children.Add(row);
 var options=new ComboBox{Width=208,Height=30,FontSize=14,Padding=new Thickness(9,4,8,4),MaxDropDownHeight=260,VerticalContentAlignment=VerticalAlignment.Center};
 System.Windows.Automation.AutomationProperties.SetName(options,"打开时显示");
 foreach(Border b in strip.Children){
 int idx=tabs.IndexOf(b);
 var option=new ComboBoxItem{Content=TabName(b),Tag=idx};
 options.Items.Add(option);if(idx==HomeIndex())options.SelectedItem=option;}
 options.SelectionChanged+=delegate{
 var item=options.SelectedItem as ComboBoxItem;if(item==null)return;
 int idx=(int)item.Tag;SaveHome(HomeKey(idx));
 category=HomeIndex();if(query.Text.Length>0)query.Clear();else RenderItems();
 };
 DockPanel.SetDock(options,Dock.Right);row.Children.Add(options);
 var label=Label("打开时显示　",14,"White");DockPanel.SetDock(label,Dock.Right);row.Children.Add(label);row.Children.Add(auto);
 } const string ReleasePage="https://github.com/scallionwonton/Windows-Desktop-Drawer/releases/latest";
 const string LatestApi="https://api.github.com/repos/scallionwonton/Windows-Desktop-Drawer/releases/latest";
 readonly Version currentVersion=new Version(0,0,2);
 Version availableVersion;
 bool checking;
 Border updateButton;
 string updateStatus="检查更新";
 static Version ParseTag(string json){
 var match=System.Text.RegularExpressions.Regex.Match(json, @"""tag_name""\s*:\s*""[vV]?(\d+\.\d+\.\d+)""");
 Version v;
 return match.Success&&Version.TryParse(match.Groups[1].Value,out v)?v:null;
 }
 void UpdateLabel(){
 if(updateButton!=null)((TextBlock)updateButton.Child).Text=checking?"正在检查…":availableVersion!=null?"更新至 "+availableVersion:updateStatus;
 }
 void CheckUpdate(bool manual){
 if(checking)return;
 if(availableVersion!=null){
 if(manual)Process.Start(new ProcessStartInfo(ReleasePage){UseShellExecute=true});
 return;}
 checking=true;UpdateLabel();
 System.Threading.ThreadPool.QueueUserWorkItem(delegate{
 Version latest=null;
 try{
 var request=(System.Net.HttpWebRequest)System.Net.WebRequest.Create(LatestApi);
 request.UserAgent="Windows-Desktop-Drawer/0.0.2";
 request.Accept="application/vnd.github+json";request.Timeout=8000;request.ReadWriteTimeout=8000;
 request.AllowAutoRedirect=false;
 using(var response=request.GetResponse())
 using(var reader=new StreamReader(response.GetResponseStream()))latest=ParseTag(reader.ReadToEnd());
 }catch(System.Net.WebException){}catch(IOException){}catch(System.Net.ProtocolViolationException){}
 if(Dispatcher.HasShutdownStarted)return;
 Dispatcher.BeginInvoke(new Action(()=>{
 if(exiting)return;
 checking=false;
 if(latest!=null&&latest>currentVersion){
 availableVersion=latest;
 tray.ShowBalloonTip(5000,"发现新版本 "+latest,"在设置中点击更新，前往 GitHub 下载离线安装包。",F.ToolTipIcon.Info);
 }else if(manual)updateStatus=latest==null?"检查失败 · 重试":"已是最新版";
 UpdateLabel();
 }));
 });
 }
 void Settings(){
 if(!opened)Toggle(true);
 body.Visibility=Visibility.Collapsed;settings.Visibility=Visibility.Visible;settings.Children.Clear();
 var row=new DockPanel();settings.Children.Add(row);
 var quit=ButtonBox("退出程序",ExitDrawer);((TextBlock)quit.Child).Foreground=B("#FFB6B6");DockPanel.SetDock(quit,Dock.Right);row.Children.Add(quit);
 var back=ButtonBox("返回抽屉",()=>Toggle(true));DockPanel.SetDock(back,Dock.Right);row.Children.Add(back);
 var bg=ButtonBox("面板背景",BackgroundPage);DockPanel.SetDock(bg,Dock.Right);row.Children.Add(bg);var custom=ButtonBox("自定义图片",PicturePage);DockPanel.SetDock(custom,Dock.Right);row.Children.Add(custom);updateButton=ButtonBox("检查更新",()=>CheckUpdate(true));DockPanel.SetDock(updateButton,Dock.Right);row.Children.Add(updateButton);UpdateLabel();row.Children.Add(Label("抽屉设置   ·   0.0.2",21,"White"));
 var auto=new CheckBox{Content="开机自启　·　登录 Windows 后收起运行",Foreground=Brushes.White,FontSize=14,Margin=new Thickness(0,14,0,12)};
 using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(runKey))auto.IsChecked=key!=null&&key.GetValue(runName)!=null;
 auto.Click+=delegate{try{using(var key=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(runKey)){
 if(auto.IsChecked==true)key.SetValue(runName,"\""+F.Application.ExecutablePath+"\" --silent");else key.DeleteValue(runName,false);}}
 catch(Exception ex){auto.IsChecked=!auto.IsChecked;Error(ex);}};
 HomeRow(auto);
 var pos=new StackPanel{Orientation=Orientation.Horizontal};settings.Children.Add(pos);
 pos.Children.Add(Label("停靠位置　",14,"White"));
 string[] names={"底部","顶部","左侧","右侧"};
 for(int i=0;i<4;i++){int n=i;var b=ButtonBox((edge==i?"✓  ":"")+names[i],()=>{edge=n;fraction=.5;SavePrefs();Place();Settings();});pos.Children.Add(b);}
 StylePicker(); Action<string,int,int,int,Action<int>> slider=(caption,min,max,value,change)=>{
 var line=new DockPanel{Margin=new Thickness(0,13,0,0)};settings.Children.Add(line);
 var txt=Label(caption,14,"White");txt.Width=96;line.Children.Add(txt);
 var val=Label(value.ToString(),14,"#ACEAFF");val.Width=50;val.TextAlignment=TextAlignment.Right;DockPanel.SetDock(val,Dock.Right);line.Children.Add(val);
 var sl=new Slider{Minimum=min,Maximum=max,Value=value,TickFrequency=1,IsSnapToTickEnabled=true};
 sl.ValueChanged+=delegate{int x=(int)sl.Value;val.Text=x.ToString();change(x);};sl.LostMouseCapture+=delegate{SavePrefs();};sl.KeyUp+=delegate{SavePrefs();};line.Children.Add(sl);};
 slider("沿边位置 %",0,100,(int)Math.Round(fraction*100),x=>fraction=x/100.0);
 slider("横条长度",80,320,length,x=>length=x);
 slider("不透明度 %",30,100,alpha,x=>alpha=x);
 var pin=new CheckBox{Content="锁定横条位置",IsChecked=locked,Foreground=Brushes.White,FontSize=14,Margin=new Thickness(0,14,0,10)};
 pin.Click+=delegate{locked=pin.IsChecked==true;SavePrefs();};settings.Children.Add(pin);
 settings.Children.Add(Label("主屏前台窗口最大化或全屏时自动隐藏。沿边拖动调位置，长按拖动换边。",13,"#BBD4F3"));
 }
 void StyleScroll(){
 var style=(Style)System.Windows.Markup.XamlReader.Parse(@"
 <Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>
 <Setter Property='Width' Value='14'/>
 <Setter Property='Template'><Setter.Value>
 <ControlTemplate TargetType='ScrollBar'>
 <Grid Background='Transparent' Margin='0,4'>
 <Grid.Resources>
 <Style TargetType='RepeatButton'>
 <Setter Property='Focusable' Value='False'/>
 <Setter Property='Template'><Setter.Value>
 <ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate>
 </Setter.Value></Setter></Style>
 </Grid.Resources>
 <Border Width='4' CornerRadius='2' Background='#12FFFFFF'/>
 <Track x:Name='PART_Track' Orientation='Vertical' IsDirectionReversed='True'>
 <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand'/></Track.DecreaseRepeatButton>
 <Track.Thumb><Thumb MinHeight='24'>
 <Thumb.Template><ControlTemplate TargetType='Thumb'>
 <Grid Background='Transparent'><Border x:Name='Pill' Width='5' CornerRadius='4' Background='#88D8E8F7'/></Grid>
 <ControlTemplate.Triggers>
 <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Pill' Property='Width' Value='7'/><Setter TargetName='Pill' Property='Background' Value='#D6ECFBFF'/></Trigger>
 <Trigger Property='IsDragging' Value='True'><Setter TargetName='Pill' Property='Width' Value='7'/><Setter TargetName='Pill' Property='Background' Value='#99E4FF'/></Trigger>
 </ControlTemplate.Triggers></ControlTemplate></Thumb.Template>
 </Thumb></Track.Thumb>
 <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand'/></Track.IncreaseRepeatButton>
 </Track></Grid></ControlTemplate></Setter.Value></Setter></Style>");
 scroll.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)]=style;
 } Drawer(){
 Title="桌面抽屉";WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;Background=Brushes.Transparent;Topmost=true;ShowInTaskbar=false;ShowActivated=false;
 FontFamily=new FontFamily("Microsoft YaHei UI");
 var root=new Grid{ClipToBounds=true};Content=root;
 panel=Box(28,"#F01B2130");panel.Background=new LinearGradientBrush(Color.FromArgb(248,32,57,88),Color.FromArgb(246,26,23,49),35);
 panel.BorderBrush=B("#55FFFFFF");panel.BorderThickness=new Thickness(1);panel.Margin=new Thickness(15,12,15,12);
 panel.Effect=new DropShadowEffect{BlurRadius=14,ShadowDepth=2,Opacity=.32};root.Children.Add(panel);
 body=new DockPanel{Margin=new Thickness(22,16,16,10)};var pages=new Grid();panel.Child=pages;pages.Children.Add(body);settings=new StackPanel{Visibility=Visibility.Collapsed,Margin=new Thickness(30,22,30,12)};pages.Children.Add(settings);
 var head=new DockPanel{Margin=new Thickness(6,0,8,12)};DockPanel.SetDock(head,Dock.Top);body.Children.Add(head);
 foreach(var b in new[]{ButtonBox("收起",()=>Toggle(false)),ButtonBox("设置",Settings),ButtonBox("＋ 文件夹",()=>Pick(true)),ButtonBox("＋ 应用 / 文件",()=>Pick(false))}){DockPanel.SetDock(b,Dock.Right);head.Children.Add(b);}
 var logo=System.Windows.Media.Imaging.BitmapFrame.Create(typeof(Drawer).Assembly.GetManifestResourceStream("logo.png"));
 Icon=logo;
 
 var field=Box(15,"#55060F24");field.BorderBrush=B("#558FCBFF");field.BorderThickness=new Thickness(1);field.Height=46;head.Children.Add(field);
 var line=new DockPanel{Margin=new Thickness(14,0,10,0)};field.Child=line;
 var lens=Label("\uE721",17,"#97DFFF");lens.FontFamily=new FontFamily("Segoe MDL2 Assets");lens.Margin=new Thickness(0,0,10,0);line.Children.Add(lens);
 var clear=ButtonBox("×",()=>{query.Clear();FocusSearch();});clear.VerticalAlignment=VerticalAlignment.Center;clear.Padding=new Thickness(7,2,7,2);DockPanel.SetDock(clear,Dock.Right);line.Children.Add(clear);
 var input=new Grid();line.Children.Add(input);var placeholder=Label("全局搜索应用、文件夹和文件",15,"#ADC0DA");placeholder.Margin=new Thickness(2,0,0,0);placeholder.IsHitTestVisible=false;input.Children.Add(placeholder);input.Children.Add(query);
 System.Windows.Automation.AutomationProperties.SetName(query,"全局搜索");
 var filters=new DockPanel{Margin=new Thickness(0,0,12,10),LastChildFill=false};DockPanel.SetDock(filters,Dock.Top);body.Children.Add(filters);
 count=Label("",13,"#C0D4FA");DockPanel.SetDock(count,Dock.Right);
 var plus=ButtonBox("＋",()=>EditGroup(null));plus.ToolTip="新建分组";plus.CornerRadius=new CornerRadius(16);DockPanel.SetDock(plus,Dock.Right);filters.Children.Add(plus);
 pan.Tick+=delegate{if(!sorting)return;double x=Mouse.GetPosition(tabView).X;double step=x<24?-12:x>tabView.ViewportWidth-24?12:0;if(step!=0){tabView.ScrollToHorizontalOffset(tabView.HorizontalOffset+step);DragTab(x);}};tabView.Content=strip;filters.LastChildFill=true;
 var prev=ButtonBox("‹",()=>tabView.ScrollToHorizontalOffset(tabView.HorizontalOffset-180));
 var next=ButtonBox("›",()=>tabView.ScrollToHorizontalOffset(tabView.HorizontalOffset+180));
 prev.Visibility=next.Visibility=Visibility.Collapsed;DockPanel.SetDock(next,Dock.Right);filters.Children.Add(next);filters.Children.Add(prev);filters.Children.Add(tabView);
 strip.HorizontalAlignment=HorizontalAlignment.Left;
 Action syncArrows=()=>{
 if(filters.ActualWidth<=0)return;
 double required=strip.Children.Cast<UIElement>().Sum(child=>child.DesiredSize.Width);
 var state=required>filters.ActualWidth-plus.DesiredSize.Width+0.01?Visibility.Visible:Visibility.Collapsed;
 if(prev.Visibility!=state){prev.Visibility=next.Visibility=state;}
 };
 filters.SizeChanged+=delegate{syncArrows();};
 strip.SizeChanged+=delegate{syncArrows();};
 plus.SizeChanged+=delegate{syncArrows();}; tabView.PreviewMouseWheel+=(o,e)=>{tabView.ScrollToHorizontalOffset(tabView.HorizontalOffset-e.Delta);e.Handled=true;}; query.TextChanged+=delegate{placeholder.Visibility=query.Text.Length==0?Visibility.Visible:Visibility.Hidden;clear.Visibility=query.Text.Length==0?Visibility.Collapsed:Visibility.Visible;RenderItems();};clear.Visibility=Visibility.Collapsed;
 query.KeyDown+=(o,e)=>{if(e.Key==Key.Enter&&results.Count>0){e.Handled=true;Run(results[0],false);}};
 var foot=new DockPanel{Margin=new Thickness(8,9,10,5)};DockPanel.SetDock(foot,Dock.Bottom);body.Children.Add(foot);
 foot.Children.Add(count);
 foot.Children.Add(Label("拖入或 Ctrl+V 添加   ·   Ctrl 多选后右键归组",12,"#B2C6E2"));
 var keys=Label("Enter  打开首项      /      Esc  清空或收起",12,"#B2C6E2");keys.HorizontalAlignment=HorizontalAlignment.Center;foot.Children.Add(keys); StyleScroll();scroll.Content=tiles;scroll.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;scroll.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;body.Children.Add(scroll); panel.MouseLeftButtonUp+=(o,e)=>{if(e.OriginalSource==panel||e.OriginalSource==tiles)Toggle(false);};
 handle=Box(10,"#01000000");handle.Cursor=Cursors.Hand;root.Children.Add(handle);
 handle.ToolTip="点击或向内轻拉展开 · 长按拖动换边 · 右键设置";
 handle.MouseRightButtonUp+=delegate{Settings();};
 handle.MouseLeftButtonDown+=delegate{held=true;moving=false;origin=CursorPoint();down=DateTime.UtcNow;handle.CaptureMouse();};
 handle.MouseMove+=delegate{MoveBar();};
 handle.MouseLeftButtonUp+=delegate{if(!held)return;MoveBar();held=false;handle.ReleaseMouseCapture();if(moving)SavePrefs();else Toggle(true);};
 handle.LostMouseCapture+=delegate{if(held&&moving)SavePrefs();held=false;};
 timer.Interval=TimeSpan.FromMilliseconds(160);timer.Tick+=delegate{Watch();};timer.Start(); AllowDrop=true;DragOver+=(o,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop)){e.Effects=DragDropEffects.Link;if(!opened)Toggle(true);}else e.Effects=DragDropEffects.None;e.Handled=true;};
 Drop+=(o,e)=>{var paths=e.Data.GetData(DataFormats.FileDrop) as string[];if(paths!=null)Add(paths);e.Handled=true;};
 PreviewKeyDown+=PasteItems;Deactivated+=delegate{if(!exiting&&opened&&!busy&&!held)Toggle(false);};KeyDown+=(o,e)=>{if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control&&body.IsVisible){query.Focus();query.SelectAll();e.Handled=true;}else if(e.Key==Key.F5){StartIndex();cache.Clear();kinds.Clear();refreshIcons=true;RefreshDesktop(false);}else if(e.Key==Key.Escape){if(dragged!=null)EndTab(false);else if(settings.IsVisible)Toggle(true);else if(selected.Count>0){selected.Clear();anchor=-1;Highlight();}else if(query.Text.Length>0)query.Clear();else Toggle(false);}};
 Closing+=(o,e)=>{if(!exiting){e.Cancel=true;Toggle(false);}};
 var menu=new F.ContextMenuStrip();menu.Items.Add("打开抽屉",null,delegate{Toggle(true);});menu.Items.Add("设置",null,delegate{Settings();});menu.Items.Add("退出",null,delegate{ExitDrawer();});
 tray.Icon=new System.Drawing.Icon(typeof(Drawer).Assembly.GetManifestResourceStream("Drawer.ico"),F.SystemInformation.SmallIconSize);tray.Text=Title;tray.ContextMenuStrip=menu;tray.MouseClick+=(o,e)=>{if(e.Button==F.MouseButtons.Left)Toggle(true);};tray.Visible=true;
 Closed+=delegate{stopped=true;StopDesktop();tray.Dispose();};
 SystemParameters.StaticPropertyChanged+=(o,e)=>{if(e.PropertyName=="WorkArea")Place();};
 ReadPrefs();LoadPictures();ApplyScene();Place();if(File.Exists(file))items=File.ReadAllLines(file).Where(x=>x.Length>0).ToList();
 else items=new List<string>{Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),Path.Combine(Environment.SystemDirectory,"notepad.exe"),Path.Combine(Environment.SystemDirectory,"calc.exe")};
 LoadGroups();while(groups.Any(g=>ci.Equals(g.Name,fixedTabs[4])))fixedTabs[4]+="同步";StartDesktop();LoadOrder();BuildTabs();LoadHome();category=HomeIndex();RenderItems();
 }
 class OwnerWindow:F.IWin32Window{public IntPtr Handle{get{return new WindowInteropHelper(Application.Current.MainWindow).Handle;}}}
 [STAThread]static void Main(){
 bool fresh;using(var mutex=new System.Threading.Mutex(true,"DeskDrawerCN_v1",out fresh)){
 if(!fresh){if(!Environment.GetCommandLineArgs().Contains("--silent")){System.Threading.EventWaitHandle existing;if(System.Threading.EventWaitHandle.TryOpenExisting("DeskDrawerShowCN",out existing))using(existing)existing.Set();}return;}
 using(var signal=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,"DeskDrawerShowCN")){
 var app=new Application();var w=new Drawer();
 var poll=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(220)};poll.Tick+=delegate{if(signal.WaitOne(0))w.Toggle(true);};poll.Start();
 app.MainWindow=w;w.searchDelay.Tick+=delegate{w.SearchDisk();};w.indexTimer.Tick+=delegate{w.StartIndex();};w.indexTimer.Start();w.StartIndex();w.CheckUpdate(false);if(!Environment.GetCommandLineArgs().Contains("--silent"))w.Toggle(true);else w.Watch();app.Run();}}}
}






