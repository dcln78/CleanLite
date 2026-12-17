using System.Diagnostics;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Input;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using System.Windows.Data;

namespace CleanLite;
public class Options {
    public bool Dark {get;set;}
    public bool Solid {get;set;}
    public bool Acrylic {get;set;}
    public double Blur {get;set;}=27;
    public List<string> Excluded {get;set;}=[];
}
public partial class MainWindow:Window
{
    #if VERIFY
    static readonly string Data=Path.Combine(Environment.CurrentDirectory,"verification-"+Guid.NewGuid().ToString("N"));
    #else
    static readonly string Data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CleanLite");
    #endif
    static readonly string Config=Path.Combine(Data,"options.json");
    static readonly string Log=Path.Combine(Data,"history.txt");
    static readonly string SystemRoot=Path.GetPathRoot(Environment.SystemDirectory)!;
    Options opt=new();
    string selected="全部结果",scope=SystemRoot;
    bool deepMode,busy,cleaning,down=true;
    long limit=100L<<20;
    Scan? job;
    CancellationTokenSource? cancel;
    List<Item> all=[];
    ObservableCollection<Item> visible=[];
    TextBlock? fileCount;
    Action? onDismiss;
    static readonly Visibility V=Visibility.Visible,H=Visibility.Collapsed;
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint hwnd,int attr,ref int value,int length);
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(nint hwnd,ref Thickness32 margins);
    [StructLayout(LayoutKind.Sequential)]struct Thickness32 {public int Left,Right,Top,Bottom;}
    static SolidColorBrush Paint(string value){
        var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));brush.Freeze();return brush;
    }
    [STAThread] public static void Main(){
        #if VERIFY
        Validate(); return;
        #else
        var app=new Application();
        app.DispatcherUnhandledException+=(_,e)=>{
            MessageBox.Show("操作中止。"+e.Exception.Message,"CleanLite",MessageBoxButton.OK,MessageBoxImage.Warning);
            e.Handled=true;
        };
        var win=new MainWindow();
        win.ContentRendered+=win.Start;
        app.Run(win);
        #endif
    }
    async void Start(object? sender,EventArgs e){
        ContentRendered-=Start;
        await RunScan(false,SystemRoot);
    }
    public MainWindow(){
        InitializeComponent();
        try{var o=JsonSerializer.Deserialize<Options>(File.ReadAllText(Config));if(o?.Excluded!=null)opt=o;}catch{}
        Width=Math.Min(Width,SystemParameters.WorkArea.Width-12);
        Height=Math.Min(Height,SystemParameters.WorkArea.Height-12);
        SourceInitialized+=(_,_)=>ApplyTheme();
        ResultSurface.SizeChanged+=(_,_)=>ResultSurface.Clip=new RectangleGeometry(new Rect(ResultSurface.RenderSize),20,20);
        PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape && Overlay.Visibility==V){
                var open=FindOpenPicker(DialogBody);
                if(open!=null)open.IsDropDownOpen=false;else if(AboutPage.IsVisible)SetAbout(false);else Dismiss();
                e.Handled=true;
            }
            if(Overlay.Visibility==V)return;
            if(Keyboard.Modifiers==ModifierKeys.Control && e.Key==Key.F){Search.Focus();e.Handled=true;}
            if(e.Key==Key.F5&&!busy){QuickClick(this,e);e.Handled=true;}
        };
        Closing+=(_,e)=>{if(cleaning){e.Cancel=true;Status.Text="请先停止清理并等待当前文件处理完毕。";return;}cancel?.Cancel();job?.Gate.Set();};
        ApplyTheme();RefreshRows();ShowDisk();SetBusy(false);
    }
    static ComboBox? FindOpenPicker(Panel root){
        foreach(UIElement element in root.Children){
            if(element is ComboBox {IsDropDownOpen:true} picker)return picker;
            if(element is Panel panel && FindOpenPicker(panel) is ComboBox child)return child;
        }
        return null;
    }
    bool Save(){
        // Commit only a fully written settings file, preserving the old one if saving fails.
        string temp=Config+"."+Guid.NewGuid().ToString("N")+".tmp";
        bool created=false;
        try{
            Directory.CreateDirectory(Data);
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                created=true;
                JsonSerializer.Serialize(stream,opt);
                stream.Flush(true);
            }
            File.Move(temp,Config,true);
            return true;
        }catch(Exception e){
            if(created)try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
            Status.Text="无法保存设置，已撤销更改 · "+e.Message;
            return false;
        }
    }
    const double MaxBlur=56;
    void UpdateBlur(){
        double radius=Math.Clamp(opt.Blur,0,MaxBlur);
        Wallpaper.Margin=new Thickness(-Math.Ceiling(radius));
        if(Wallpaper.Visibility!=V || radius<=0)Wallpaper.Effect=null;
        else if(Wallpaper.Effect is BlurEffect {IsFrozen:false} blur)blur.Radius=radius;
        else Wallpaper.Effect=new BlurEffect{Radius=radius,RenderingBias=RenderingBias.Performance};
    }
    void ApplyTheme(){
        bool dark=opt.Dark,solid=opt.Solid;
        void Set(string name,string a,string b)=>Resources[name]=Paint(dark?b:a);
        Set("Ink","#11203B","#F4F7FF");Set("Sub","#3F5371","#BDCEE5");
        Set("Edge","#BBFFFFFF","#45FFFFFF");Set("Line","#22566788","#28D8E8FF");
        Set("Glass",solid?"#EFF4FC":"#78FFFFFF",solid?"#202D42":"#930E1935");
        Set("Sheet",solid?"#FFFFFF":"#E5FAFCFF",solid?"#182439":"#D6121C30");
        Set("Chip","#7AFFFFFF","#2AFFFFFF");Set("Blue","#075AC7","#99D1FF");Set("Dialog","#E9F5F9FF","#F017233B");
        Set("Field","#DFFFFFFF","#2A3951");Set("FieldEdge","#BFADC1DE","#617F9ABB");
        Set("BlurRail","#39527299","#435673");
        Set("Pop","#FCF7FAFF","#FC24334B");
        Set("SelectionFill","#DBEAFE","#414777B5");Set("HoverFill","#CCE3FF","#595687C8");
        Set("LowFill","#D6F6ED","#21463F");Set("LowInk","#006049","#83ECCC");
        Set("ReviewFill","#FFEBCF","#513B27");Set("ReviewInk","#864205","#FFD098");
        Set("ViewFill","#E2E8F3","#32425F");Set("ViewInk","#40516C","#D2DEF4");
        Theme.Content=dark?"\uE706":"\uE708";
        bool acrylic=false;
        nint hwnd=new WindowInteropHelper(this).Handle;
        if(hwnd!=0 && OperatingSystem.IsWindowsVersionAtLeast(10,0,22000)){
            int corners=2;
            DwmSetWindowAttribute(hwnd,33,ref corners,4);
        }
        if(hwnd!=0 && OperatingSystem.IsWindowsVersionAtLeast(10,0,22621)){
            bool use=opt.Acrylic&&!solid;
            int type=use?3:1,dm=dark?1:0;
            DwmSetWindowAttribute(hwnd,20,ref dm,4);
            var margins=new Thickness32{Left=use?-1:0};
            DwmExtendFrameIntoClientArea(hwnd,ref margins);
            acrylic=DwmSetWindowAttribute(hwnd,38,ref type,4)==0&&use;
        }
        // WindowChrome owns the outer curve. Paint through it, including the blur kernel.
        var backing=acrylic?Brushes.Transparent:Paint(dark?"#20385E":"#A0C7FF");
        Base.Background=backing;
        if(hwnd!=0 && HwndSource.FromHwnd(hwnd)?.CompositionTarget is {} target)target.BackgroundColor=backing.Color;
        Wallpaper.Visibility=acrylic||solid?H:V;
        UpdateBlur();
        Wallpaper.CacheMode??=new BitmapCache();
        Shade.Background=solid?Paint(dark?"#0D1729":"#D6E3F6"):Paint(dark?"#81081432":acrylic?"#9BEBF2FF":"#11FFFFFF");
        BuildNav();
    }
    void SwitchTheme(object sender,RoutedEventArgs e){opt.Dark=!opt.Dark;if(!Save())opt.Dark=!opt.Dark;ApplyTheme();}
    void Minimize(object sender,RoutedEventArgs e)=>WindowState=WindowState.Minimized;
    void Maximize(object sender,RoutedEventArgs e)=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
    void Quit(object sender,RoutedEventArgs e)=>Close();
    void ShowDisk(){
        var d=new DriveInfo(Path.GetPathRoot(scope)!);
        long free=d.AvailableFreeSpace,total=d.TotalSize,used=total-free;
        var fraction=used/(double)Math.Max(total,1);
        Pct.Text=fraction.ToString("P0").Replace(" ","");
        double a=2*Math.PI*Math.Min(.99999,fraction);
        var path=new PathFigure {StartPoint=new Point(39,5)};
        path.Segments.Add(new ArcSegment(new Point(39+34*Math.Sin(a),39-34*Math.Cos(a)),new Size(34,34),0,fraction>.5,SweepDirection.Clockwise,true));
        Arc.Data=new PathGeometry([path]);
        Available.Text=Display.Bytes(free);
        Volume.Text=(d.Name==SystemRoot?"系统盘":"本地磁盘")+" ("+d.Name.TrimEnd('\\')+")";
        Stats.Text=$"已用 {Display.Bytes(used)}   /   共 {Display.Bytes(total)}";
        Caption.Text=deepMode?"深度扫描   ›   "+scope:"快速扫描";
    }
    void SetBusy(bool value){
        busy=value;Quick.IsEnabled=Deep.IsEnabled=!busy;
        Pause.IsEnabled=true;Cancel.Visibility=busy?V:H;Pause.Visibility=busy&&!cleaning?V:H;
        Cancel.Content=cleaning?"停止清理":"取消扫描";Pause.Content="暂停";
        Manual.Visibility=Auto.Visibility=busy||deepMode?H:V;
        Rows.IsEnabled=Search.IsEnabled=Nav.IsEnabled=!busy||deepMode;
        Summary.Text=busy?(cleaning?"正在移入回收站":"正在扫描…"):"";
        if(!busy)UpdateTotals();
    }
    void Stop(object sender,RoutedEventArgs e){cancel?.Cancel();job?.Gate.Set();Pause.IsEnabled=false;Status.Text="正在停止…";}
    void TogglePause(object sender,RoutedEventArgs e){
        if(job==null)return;
        if(job.Gate.IsSet){job.Gate.Reset();Pause.Content="继续";Summary.Text="已暂停";}
        else{job.Gate.Set();Pause.Content="暂停";Summary.Text="正在扫描…";}
    }
    async void QuickClick(object sender,RoutedEventArgs e)=>await RunScan(false,SystemRoot);
    async Task RunScan(bool deep,string root){
        if(busy)return;
        deepMode=deep;scope=root;selected=deep?"大文件":"全部结果";
        all=[];Search.Clear();RefreshRows();SetBusy(true);
        Status.Text="只读扫描中…";
        Empty.Text=deep?"正在查找 "+Display.Bytes(limit)+" 及以上的文件…":"正在读取文件大小与修改时间";
        cancel=new();var ct=cancel.Token;
        var scanner=job=new Scan(opt.Excluded);
        IProgress<string> reporter=new Progress<string>(s=>{
            if(busy&&job==scanner&&!ct.IsCancellationRequested&&scanner.Gate.IsSet)Status.Text=s;
        });
        scanner.Progress=reporter.Report;
        var timer=Stopwatch.StartNew();
        // Per-scan queue: a slow dispatcher cannot leak results into the next scan.
        var pending=new ConcurrentQueue<Item>();
        var pump=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(120)};
        pump.Tick+=(_,_)=>{if(scanner.Gate.IsSet&&!ct.IsCancellationRequested)DrainFiles(pending);};
        try{
            ShowDisk();
            if(deep){
                pump.Start();
                var directories=await Task.Run(()=>scanner.Deep(root,limit,ct,pending.Enqueue),ct);
                pump.Stop();
                while(!pending.IsEmpty){
                    ct.ThrowIfCancellationRequested();
                    if(!scanner.Gate.IsSet)await Task.Run(()=>scanner.Gate.Wait(ct),ct);
                    DrainFiles(pending);
                    if(!pending.IsEmpty)await Dispatcher.Yield(DispatcherPriority.Background);
                }
                ct.ThrowIfCancellationRequested();
                all.AddRange(directories);
            }else{
                all=await Task.Run(()=>scanner.Quick(ct),ct);
                ct.ThrowIfCancellationRequested();
            }
            Status.Text=$"{(scanner.Limited?"结果已达上限 · ":"")}{timer.Elapsed.TotalSeconds:0.0} 秒  ·  扫描 {scanner.Count:N0} 个文件  ·  跳过 {scanner.Skipped:N0} 项";
        }catch(OperationCanceledException){
            if(!deep)all=[];
            Status.Text=deep?$"已取消 · 保留已显示的 {all.Count:N0} 个大文件，结果不完整":"已取消，未执行清理";
        }catch(Exception ex){Status.Text="扫描失败 · "+ex.Message;}
        finally{
            pump.Stop();job=null;
            SetBusy(false);
            if(deep){BuildNav();UpdateListCaption();}else RefreshRows();
        }
    }
    static bool Matches(Item item,string query)=>item.Name.Contains(query,StringComparison.OrdinalIgnoreCase)
        ||item.Path.Contains(query,StringComparison.OrdinalIgnoreCase);

    // Insert in size order without rebinding the ListBox or forcing a scroll to row 0.
    void DrainFiles(ConcurrentQueue<Item> queue){
        if(queue.IsEmpty)return;
        string q=Search.Text.Trim();
        for(int i=0;i<128 && queue.TryDequeue(out var item);i++){
            all.Add(item);
            if(!Include(item)||!Matches(item,q))continue;
            int lo=0,hi=visible.Count;
            while(lo<hi){
                int mid=lo+(hi-lo)/2;
                if(down?visible[mid].Size>=item.Size:visible[mid].Size<=item.Size)lo=mid+1;
                else hi=mid;
            }
            visible.Insert(lo,item);
        }
        if(fileCount!=null)fileCount.Text=all.Count.ToString();
        UpdateListCaption();
    }
    void UpdateListCaption(){
        Count.Text=$"{visible.Count} 项  ·  {Display.Bytes(visible.Sum(x=>x.Size))}";
        TitleText.Text=selected;
        Empty.Text=visible.Count>0?"":Search.Text.Trim().Length>0?
            (busy?"暂未找到匹配项，扫描仍在继续":"没有找到匹配项，请换个名称或路径"):
            busy&&deepMode?"正在查找 "+Display.Bytes(limit)+" 及以上的文件…":"这里暂时没有扫描结果";
    }
    bool Include(Item item)=>selected=="全部结果"||item.Label==selected||item.Category==selected;
    void BuildNav(){
        fileCount=null;Nav.Children.Clear();
        void Link(string name,string glyph,int count){
            bool active=name==selected;
            var content=new DockPanel();
            content.Children.Add(new TextBlock{Text=glyph,FontSize=16,FontFamily=new FontFamily("Segoe MDL2 Assets"),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,10,0)});
            var n=new TextBlock{Text=count.ToString(),FontSize=12,VerticalAlignment=VerticalAlignment.Center};if(deepMode&&name=="大文件")fileCount=n;DockPanel.SetDock(n,Dock.Right);content.Children.Add(n);
            content.Children.Add(new TextBlock{Text=name,FontWeight=active?FontWeights.SemiBold:FontWeights.Normal});
            var b=new Button{Content=content,Margin=new Thickness(0,2,0,2),Padding=new Thickness(11,9,11,9),HorizontalContentAlignment=HorizontalAlignment.Stretch};
            if(!active)b.Background=b.BorderBrush=Brushes.Transparent;else b.SetResourceReference(ForegroundProperty,"Blue");
            b.Click+=(_,_)=>{selected=name;Search.Clear();RefreshRows();};
            Nav.Children.Add(b);
        }
        if(!deepMode){
            Link("全部结果","\uE80A",all.Count);
            foreach(var (name,icon) in new[]{("低风险","\uEA18"),("需确认","\uE946"),("仅查看","\uE72E")})
                Link(name,icon,all.Count(x=>x.Label==name));
            Nav.Children.Add(new TextBlock{Text="文件分类",Style=(Style)Resources["Small"],Margin=new Thickness(12,16,0,6)});
        }
        foreach(var group in all.GroupBy(x=>x.Category).OrderBy(g=>g.Key))
            Link(group.Key,group.First().Icon,group.Count());
        if(deepMode&&!all.Any(x=>x.Category=="大文件"))Link("大文件","\uE8A5",0);
    }
    void RefreshRows(bool clear=true){
        if(clear)foreach(var x in all)x.Picked=false;
        var q=Search.Text.Trim();
        var filtered=all.Where(x=>Include(x)&&Matches(x,q));
        visible=new(down?filtered.OrderByDescending(x=>x.Size):filtered.OrderBy(x=>x.Size));
        Rows.ItemsSource=visible;
        if(visible.Count>0)Rows.ScrollIntoView(visible[0]);
        Hint.Visibility=q.Length>0?H:V;
        UpdateListCaption();BuildNav();UpdateTotals();
    }
    void SearchChanged(object sender,TextChangedEventArgs e){if(Rows!=null)RefreshRows();}
    void SortBySize(object sender,RoutedEventArgs e){down=!down;Sort.Content=down?"大小 ↓":"大小 ↑";RefreshRows(false);}
    void SelectionClick(object sender,RoutedEventArgs e)=>UpdateTotals();
    void UpdateTotals(){
        if(busy)return;
        var chosen=visible.Where(x=>x.Enabled&&x.Picked).ToList();
        var safe=visible.Where(x=>x.Rule.Level==Risk.Safe&&x.Enabled).ToList();
        Manual.IsEnabled=chosen.Count>0;Auto.IsEnabled=safe.Count>0;
        Summary.Text=deepMode?"点击路径，在资源管理器中查看":chosen.Count>0?$"已选 {chosen.Count} 项，共 {Display.Bytes(chosen.Sum(x=>x.Size))}":
            safe.Count>0?$"低风险 {safe.Count} 项  ·  共 {Display.Bytes(safe.Sum(x=>x.Size))}":
            visible.Any(x=>x.Enabled)?"请勾选要清理的项目":visible.Count>0?"这些项目仅供查看":"未选择项目";
    }

    void Locate(string p){
        try{
            Scan.CheckPath(p);
            var start=new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe")){UseShellExecute=false};
            if(File.Exists(p))start.Arguments="/select,\""+p+"\"";
            else if(Directory.Exists(p))start.ArgumentList.Add(p);
            else throw new IOException("目标已不存在，请重新扫描");
            Process.Start(start);
        }catch(Exception ex){Status.Text=ex.Message;MessageBox.Show(this,ex.Message,"无法打开位置");}
    }
    void Open(object sender,RoutedEventArgs e){if((sender as FrameworkElement)?.DataContext is Item x)Locate(x.Path);}
    void CopyPath(object sender,RoutedEventArgs e){if((sender as FrameworkElement)?.DataContext is Item x)Clipboard.SetText(x.Path);}
    void RowMenuOpened(object sender,RoutedEventArgs e){
        foreach(var option in ((ContextMenu)sender).Items.OfType<MenuItem>())
            if(Equals(option.Header,"忽略此路径"))option.IsEnabled=!busy;
    }
    void Exclude(object sender,RoutedEventArgs e){
        if(sender is not FrameworkElement{DataContext:Item x}||busy)return;
        if(!all.Contains(x))return;
        opt.Excluded.Add(x.Path);
        if(!Save()){opt.Excluded.RemoveAt(opt.Excluded.Count-1);return;}
        all.RemoveAll(z=>Scan.Below(z.Path,x.Path));
        // Deep results contain both files and their top-level directory totals.
        if(deepMode && x.Category=="大文件"){
            int index=all.FindIndex(d=>d.Category=="目录占用" && Scan.Below(x.Path,d.Path));
            if(index>=0){
                var parent=all[index];
                if(parent.Size<=x.Size)all.RemoveAt(index);
                else all[index]=new Item(parent.Rule,parent.Size-x.Size);
            }
        }
        if(deepMode && selected=="目录占用" && !all.Any(Include))selected="大文件";
        RefreshRows();Status.Text="已忽略该路径，可在设置中恢复。";
    }
    void Bin(object sender,RoutedEventArgs e)=>Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"shell:RecycleBinFolder"));
    void History(object sender,RoutedEventArgs e){
        if(File.Exists(Log))Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"notepad.exe")){ArgumentList={Log}});
        else Status.Text="暂无记录。完成清理后，可在这里查看处理结果。";
    }

    void ShowDialogPanel(string title){
        DialogSurface.Width=650;DialogTitle.Text=title;DialogCount.Text="";DialogBody.Children.Clear();DialogButtons.Children.Clear();
        Overlay.Visibility=V;AppContent.IsEnabled=false;AppContent.Effect=opt.Solid?null:new BlurEffect{Radius=6};CloseDialog.Focus();
        ButtonFor("取消",Dismiss);
    }
    void Dismiss(){
        if(AboutPage.Visibility==V)SetAbout(false);
        AboutLink.Visibility=H;
        Overlay.Visibility=H;AppContent.IsEnabled=true;AppContent.Effect=null;DialogBody.Children.Clear();DialogButtons.Children.Clear();
        var after=onDismiss;onDismiss=null;after?.Invoke();
    }
    void CloseModal(object sender,RoutedEventArgs e)=>Dismiss();
    Button ButtonFor(string caption,Action callback,bool primary=false){
        var b=new Button{Content=caption,Margin=new Thickness(10,0,0,0)};
        if(primary)b.Style=(Style)Resources["Go"];
        b.Click+=(_,_)=>callback();DialogButtons.Children.Add(b);return b;
    }
    T Add<T>(T entry) where T:FrameworkElement{
        DockPanel.SetDock(entry,Dock.Top);entry.Margin=new Thickness(0,5,0,7);DialogBody.Children.Add(entry);return entry;
    }
    TextBlock Say(string t)=>Add(new TextBlock{Text=t,TextWrapping=TextWrapping.Wrap,FontSize=13,Foreground=(Brush)Resources["Sub"]});
    void ChooseDeep(object sender,RoutedEventArgs e){
        if(busy)return;
        ShowDialogPanel("深度扫描");
        const int labelWidth=86, fieldWidth=156, actionWidth=124;
        DialogSurface.Width=labelWidth+fieldWidth+actionWidth+50;
        Say("查看文件夹占用和大文件。扫描不会删除文件。");
        var fields=Add(new Grid());
        fields.Margin=new Thickness(0,12,0,10);
        foreach(var width in new[]{labelWidth,fieldWidth,actionWidth})
            fields.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(width)});
        foreach(var height in new[]{GridLength.Auto,GridLength.Auto,new GridLength(14),GridLength.Auto})
            fields.RowDefinitions.Add(new RowDefinition{Height=height});
        T Place<T>(T child,int row,int column) where T:FrameworkElement{
            Grid.SetRow(child,row);Grid.SetColumn(child,column);
            fields.Children.Add(child);return child;
        }
        ComboBox Picker(string icon,string title,int row){
            Place(new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center},row,0);
            var picker=Place(new ComboBox{Style=(Style)Resources["GlassPicker"],Tag=icon},row,1);
            System.Windows.Automation.AutomationProperties.SetName(picker,title);
            return picker;
        }
        var volumes=Picker("\uEDA2","扫描位置",0);
        var folder=Place(new Button{Content="选择文件夹…",Padding=new Thickness(8,7,8,7),Margin=new Thickness(12,0,0,0)},0,2);
        var folderPath=Place(new TextBox{
            IsReadOnly=true,TextWrapping=TextWrapping.Wrap,MaxHeight=72,Margin=new Thickness(0,8,0,0),
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,FontSize=13,
            Foreground=(Brush)Resources["Sub"],Visibility=H
        },1,1);
        Grid.SetColumnSpan(folderPath,2);
        var sizes=Picker("\uE8A5","文件大小",3);
        Place(new TextBlock{Text="及以上",Margin=new Thickness(12,0,0,0),VerticalAlignment=VerticalAlignment.Center,
            Foreground=(Brush)Resources["Sub"],FontSize=13},3,2);
        var tip=Say("无法访问该位置，请重新选择本地磁盘或文件夹。");
        tip.Visibility=H;
        System.Windows.Automation.AutomationProperties.SetName(folderPath,"所选文件夹的完整路径");
        volumes.SelectionChanged+=(_,_)=>{
            tip.Visibility=H;
            var path=volumes.SelectedItem as string;
            folderPath.Text=path??"";
            folderPath.Visibility=path!=null && path!=Path.GetPathRoot(path)?V:H;
            folderPath.ScrollToHome();
        };
        foreach(var d in DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed&&d.IsReady))
            volumes.Items.Add(d.Name);
        volumes.SelectedItem=SystemRoot;
        if(volumes.SelectedIndex<0 && volumes.Items.Count>0)volumes.SelectedIndex=0;
        folder.Click+=(_,_)=>{
            var picker=new OpenFolderDialog{Title="选择要扫描的文件夹"};
            if(picker.ShowDialog(this)!=true)return;
            if(!volumes.Items.Contains(picker.FolderName))volumes.Items.Add(picker.FolderName);
            volumes.SelectedItem=picker.FolderName;
        };
        sizes.ItemsSource=new[]{"100 MB","500 MB","1 GB"};
        sizes.SelectedIndex=limit==(1024L<<20)?2:limit==(500L<<20)?1:0;
        ButtonFor("开始扫描",async ()=>{
            if(volumes.SelectedItem is not string path||!Directory.Exists(path)||path.StartsWith(@"\\")||new DriveInfo(Path.GetPathRoot(path)!).DriveType!=DriveType.Fixed){
                tip.Visibility=V;return;
            }
            limit=new long[]{100,500,1024}[sizes.SelectedIndex]<<20;Dismiss();await RunScan(true,path);
        },true);
    }
    void ToggleAbout(object sender,RoutedEventArgs e)=>SetAbout(AboutPage.Visibility!=V);
    void SetAbout(bool open){
        if(open && LicenseText.Text.Length==0){
            var assembly=typeof(MainWindow).Assembly;
            using var input=assembly.GetManifestResourceStream("CleanLite.NOTICE.txt")
                ?? throw new InvalidOperationException("未找到随程序提供的许可文件。");
            using var reader=new StreamReader(input);
            var notice=reader.ReadToEnd().ReplaceLineEndings("\n").TrimEnd();
            LicenseText.Text=string.Join("\n\n",notice.Split("\n\n").Select((paragraph,index)=>
                index==0?paragraph:paragraph.Replace('\n',' ')));
            VersionLabel.Text="轻净  ·  版本 "+assembly.GetName().Version?.ToString(3);
        }
        DialogBody.Visibility=open?H:V;
        DialogButtons.Visibility=open?Visibility.Hidden:V;
        AboutPage.Visibility=open?V:H;
        DialogTitle.Text=open?"关于 CleanLite":"外观与扫描";
        AboutLabel.Text=open?"返回设置":"关于 CleanLite";
        AboutIcon.Text=open?"\uE72B":"\uE946";
        System.Windows.Automation.AutomationProperties.SetName(AboutLink,AboutLabel.Text);
        if(open)LicenseText.ScrollToHome();
        AboutLink.Focus();
    }
    void Settings(object sender,RoutedEventArgs e){
        if(busy){Status.Text="当前任务结束后可修改设置。";return;}
        var backup=JsonSerializer.Deserialize<Options>(JsonSerializer.Serialize(opt))!;
        ShowDialogPanel("外观与扫描");
        DialogSurface.Width=520;
        AboutLink.Visibility=V;
        var row=Add(new DockPanel());
        row.Margin=new Thickness(0,0,0,10);
        var label=new TextBlock{Text="背景模糊",FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
        row.Children.Add(label);
        var value=new TextBlock{Foreground=(Brush)Resources["Blue"],FontWeight=FontWeights.SemiBold,
            FontSize=13,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        var badge=new Border{Width=66,Height=28,CornerRadius=new CornerRadius(14),VerticalAlignment=VerticalAlignment.Center,
            Background=(Brush)Resources["SelectionFill"],Child=value};
        DockPanel.SetDock(badge,Dock.Right);row.Children.Add(badge);
        var slider=new Slider{Minimum=0,Maximum=MaxBlur,Value=opt.Blur,SmallChange=MaxBlur/100,LargeChange=MaxBlur/10,
            Style=(Style)Resources["GlassSlider"],Margin=new Thickness(20,0,16,0)};
        System.Windows.Automation.AutomationProperties.SetName(slider,label.Text);
        row.Children.Add(slider);
        var solid=Add(new CheckBox{Content="减少透明度",IsChecked=opt.Solid});
        var acrylic=Add(new CheckBox{Content="使用系统亚克力效果，由 Windows 调节模糊程度",IsChecked=opt.Acrylic,IsEnabled=OperatingSystem.IsWindowsVersionAtLeast(10,0,22621)});
        System.Windows.Controls.ToolTipService.SetShowOnDisabled(slider,true);
        void ReflectMode(){
            slider.IsEnabled=!opt.Solid&&Wallpaper.Visibility==V;
            value.Text=opt.Solid?"已关闭":slider.IsEnabled?(slider.Value/MaxBlur).ToString("0%"):"系统";
            slider.ToolTip=opt.Solid?"关闭「减少透明度」后可调节":slider.IsEnabled?"点击或拖动滑块，方向键微调":"由 Windows 调节模糊程度";
        }
        void UpdateMode(object sender,RoutedEventArgs e){
            opt.Solid=solid.IsChecked==true;opt.Acrylic=acrylic.IsChecked==true;
            ApplyTheme();ReflectMode();
        }
        slider.ValueChanged+=(_,_)=>{
            opt.Blur=slider.Value;
            UpdateBlur();
            if(slider.IsEnabled)value.Text=(slider.Value/MaxBlur).ToString("0%");
        };
        solid.Click+=UpdateMode;acrylic.Click+=UpdateMode;ReflectMode();
        Say("右键点击扫描结果可忽略该路径。自动清理只预选超过 7 天的低风险文件。");
        var reset=Add(new CheckBox{Content=$"恢复已忽略的路径（{opt.Excluded.Count}）",IsEnabled=opt.Excluded.Count>0});
        onDismiss=()=>{opt=backup;ApplyTheme();};
        ButtonFor("保存",async ()=>{
            bool rescan=reset.IsChecked==true;if(rescan)opt.Excluded.Clear();
            if(!Save()){Dismiss();return;}
            onDismiss=null;
            Dismiss();if(rescan)await RunScan(deepMode,scope);
        },true);
    }
    void Details(object sender,RoutedEventArgs e){
        if(sender is not FrameworkElement{DataContext:Item x})return;
        if(x.Enabled){Preview([x],false);return;}
        ShowDialogPanel(x.Name.Length>30?"项目说明":x.Name);
        Say(x.Path);Say(x.Info);DialogCount.Text=x.Amount;
        ButtonFor("打开位置",()=>Locate(x.Path),true);
    }
    void ManualClick(object sender,RoutedEventArgs e)=>Preview(visible.Where(x=>x.Picked&&x.Enabled),false);
    void AutoClick(object sender,RoutedEventArgs e)=>Preview(visible.Where(x=>x.Enabled&&x.Rule.Level==Risk.Safe),true);
    void Preview(IEnumerable<Item> items,bool auto){
        if(busy||deepMode||Overlay.IsVisible)return;
        var list=items.Where(x=>x.Enabled&&(!auto||x.Rule.Level==Risk.Safe)).SelectMany(x=>x.Files.Select(f=>new Selection(x,f))).DistinctBy(x=>x.Path,StringComparer.OrdinalIgnoreCase).OrderByDescending(x=>x.File.Size).ToArray();
        if(list.Length==0)return;
        ShowDialogPanel((auto?"自动":"手动")+"清理 · 确认清单");
        Say(auto?"已选中当前列表中的低风险文件。取消勾选即可保留。":"请核对文件和路径。确认后，只有勾选的文件会移入回收站。");
        var master=Add(new CheckBox{Content="全选文件",IsChecked=true,IsThreeState=false});
        Say("已更改或正在使用的文件会跳过。清空回收站后才会释放空间。");
        var lb=Add(new ListBox{ItemsSource=list,MaxHeight=410,ItemTemplate=(DataTemplate)FindResource("FileRow")});
        var confirm=ButtonFor("确认移入回收站",()=>{
            var approved=list.Where(x=>x.Picked).ToArray();
            if(approved.Length==0)return;
            Dismiss();_=ProcessFiles(approved);
        },true);
        void Recount(){
            int n=0;long total=0;
            foreach(var row in list)if(row.Picked){n++;total+=row.File.Size;}
            DialogCount.Text=$"{n:N0} 个文件  ·  {Display.Bytes(total)}";
            master.IsChecked=n==list.Length?true:n==0?false:null;confirm.IsEnabled=n>0;
        }
        master.Click+=(_,_)=>{foreach(var row in list)row.Picked=master.IsChecked==true;lb.Items.Refresh();Recount();};
        lb.AddHandler(Button.ClickEvent,new RoutedEventHandler((_,e)=>{
            if(e.OriginalSource is CheckBox c && c.DataContext is Selection s){s.Picked=c.IsChecked==true;Recount();}
            if(e.OriginalSource is Button{DataContext:Selection choice})Locate(choice.Path);
        }));
        Recount();
    }
    async Task ProcessFiles(Selection[] approved){
        if(busy||approved.Length==0)return;
        cleaning=true;cancel=new();SetBusy(true);Status.Text="正在重新核验文件…";
        string message;
        try{
            var reporter=new Progress<string>(s=>{if(cleaning)Status.Text=s;});
            var done=await Recycle.Run(approved,cancel.Token,s=>((IProgress<string>)reporter).Report(s),Log);
            message=$"{(cancel.IsCancellationRequested?"已停止":"处理完成")}\n\n已移入回收站 {done.Count} 个文件，共 {Display.Bytes(done.Size)}。\n跳过或未确认 {done.Failed} 个，未处理 {approved.Length-done.Count-done.Failed} 个。\n{done.Message}\n详情见清理记录。回收站仍占用磁盘空间。";
        }catch(Exception ex){message="已停止，请查看清理记录。"+ex.Message;}
        finally{cleaning=false;SetBusy(false);}
        MessageBox.Show(this,message,"CleanLite");await RunScan(false,SystemRoot);
    }
}
