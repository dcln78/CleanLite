#if VERIFY
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace CleanLite;

public partial class MainWindow {
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetWindowRgn(IntPtr hwnd, IntPtr region);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int left,int top,int right,int bottom);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool PtInRegion(IntPtr region,int x,int y);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    async Task VerifyRegression(Action<bool,string> test,Func<string,Task> render){
        string root=Path.GetFullPath(Path.Combine("..","scan-sample-"+Guid.NewGuid().ToString("N")));
        string folder=Path.Combine(root,"top"),inner=Path.Combine(folder,"nested");
        Directory.CreateDirectory(inner);
        string keep=Path.Combine(folder,"a.tmp"),skip=Path.Combine(inner,"b.tmp");
        File.WriteAllBytes(keep,new byte[120]);File.WriteAllBytes(skip,new byte[350]);
        foreach(var path in new[]{keep,skip})File.SetLastWriteTimeUtc(path,DateTime.UtcNow.AddDays(-9));
        var rule=new Rule("sample",folder,"软件缓存",Risk.Safe,"");
        var ct=CancellationToken.None;
        test(new Scan().Quick(ct,[rule]).Single().Files.Count==2,"two baseline files");
        foreach(string excluded in new[]{skip,inner+@"\"}){
            var scanner=new Scan([excluded.ToUpperInvariant()]);
            var hits=new List<Item>();
            var totals=scanner.Deep(root,100,ct,hits.Add);
            test(totals.Single().Size==120 && hits.Single().Path==keep && scanner.Count==1,"filtered deep file and directory totals");
            var remaining=new Scan([excluded]).Quick(ct,[rule]).Single();
            test(remaining.Size==120 && remaining.Files.Single().Path==keep,"quick keeps sibling and adjusts bytes");
        }
        test(new Scan([folder]).Quick(ct,[rule with{Root=skip,Kind="exact"}]).Count==0,"exclude parent of exact rule");
        test(new Scan([inner]).Deep(inner,100,ct,_=>throw new Exception("excluded root")).Count==0,"ignore scan root");
        limit=100;
        await RunScan(true,root);
        var entry=all.Single(x=>x.Path==skip);
        void Ignore()=>Exclude(new MenuItem{DataContext=entry},null!);
        test(Save(),"save baseline");
        string initial=File.ReadAllText(Config);
        using(var handle=File.Open(Config,FileMode.Open,FileAccess.Read,FileShare.None))Ignore();
        test(Status.Text.Contains("无法保存") && opt.Excluded.Count==0 && all.Contains(entry) &&
             File.ReadAllText(Config)==initial,"locked config preserves prior file, paths and results");
        Ignore();
        test(opt.Excluded.SequenceEqual([skip]) && !all.Contains(entry) && all.Single(x=>x.Path==folder).Size==120,
            "ignore immediately updates parent");
        var saved=System.Text.Json.JsonSerializer.Deserialize<Options>(File.ReadAllText(Config))!;
        test(saved.Excluded.SequenceEqual([skip]),"ignore persisted");
        await RunScan(true,root);
        test(all.Count==2 && all.All(x=>x.Size==120),"rescan matches immediate totals");
        opt.Excluded.Clear();limit=100L<<20;test(Save(),"reset test exclusions");
        deepMode=false;selected="全部结果";scope=SystemRoot;ShowDisk();SetBusy(false);
        var samples=Enumerable.Range(1,30).Select(n=>new FileCandidate(
            @"C:\Demo\Cache\sample-"+n.ToString("00")+".bin",@"C:\Demo\Cache","demo",
            (31-n)*1024,new DateTime(2026,1,1).ToFileTimeUtc(),0,0,0)).ToList();
        var demo=new Item(new Rule("测试缓存",@"C:\Demo\Cache","软件缓存",Risk.Safe,"仅供界面验证的虚构文件。"),samples.Sum(x=>x.Size),samples);
        all=[demo];RefreshRows();
        T? Find<T>(DependencyObject parent) where T:DependencyObject{
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
                var child=VisualTreeHelper.GetChild(parent,i);
                if(child is T match)return match;
                if(Find<T>(child) is T nested)return nested;
            }
            return null;
        }
        void Toggle(CheckBox box,bool value){
            box.SetCurrentValue(CheckBox.IsCheckedProperty,value);
            box.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));UpdateLayout();
        }
        foreach(bool auto in new[]{false,true}){
            Width=1220;Height=820;opt.Dark=auto;ApplyTheme();await Task.Delay(150);
            Preview([demo],auto);await Task.Delay(180);UpdateLayout();
            var master=DialogBody.Children.OfType<CheckBox>().Single();
            var list=DialogBody.Children.OfType<ListBox>().Single();
            var items=(Selection[])list.ItemsSource;
            var tick=(TextBlock)master.Template.FindName("Tick",master);
            var mixed=(Border)master.Template.FindName("Mixed",master);
            test(tick.IsVisible && !mixed.IsVisible,"all checked");
            Toggle(Find<CheckBox>(list)!,false);
            test(master.IsChecked==null && mixed.IsVisible && !tick.IsVisible && items.Count(s=>s.Picked)==29,"partial selection dash");
            Height=570;Width=910;await Task.Delay(250);
            var viewer=Find<ScrollViewer>(list)!;viewer.ScrollToEnd();await Task.Delay(200);UpdateLayout();
            var last=(ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(items.Length-1);
            double bottom=last.TranslatePoint(new Point(0,last.ActualHeight),viewer).Y;
            test(bottom<=viewer.ActualHeight+1 && bottom>=last.ActualHeight-1 &&
                 viewer.TranslatePoint(new Point(0,viewer.ActualHeight),DialogButtons).Y<=0,"last row fully visible at minimum size");
            await render(auto?"resized-auto":"resized-manual");
            Toggle(Find<CheckBox>(last)!,false);
            test(!items.Last().Picked && items.Count(s=>s.Picked)==28,"last file can be deselected");
            Toggle(master,false);
            test(!tick.IsVisible && !mixed.IsVisible && !DialogButtons.Children[1].IsEnabled,"no files, confirmation disabled");
            Toggle(master,true);
            test(tick.IsVisible && !mixed.IsVisible && items.All(s=>s.Picked),"reselect all");
            Dismiss();
        }
    }
    static void Validate(){
        using var log=new StreamWriter("verify.log",false){AutoFlush=true};
        var app=new Application();
        app.DispatcherUnhandledException+=(_,e)=>{log.WriteLine(e.Exception);e.Handled=true;app.Shutdown(1);};
        try{
            var w=new MainWindow(){ShowInTaskbar=false,Left=-10000,Top=-10000,WindowStartupLocation=WindowStartupLocation.Manual};
            w.Loaded+=async (_,_)=>{
                try{
                    async Task Render(string name){
                        w.UpdateLayout();await Task.Delay(200);w.UpdateLayout();
                        var bitmap=new RenderTargetBitmap((int)w.Base.ActualWidth,(int)w.Base.ActualHeight,96,96,PixelFormats.Pbgra32);
                        bitmap.Render(w.Base);var encoder=new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(bitmap));using var stream=File.Create(name+".png");encoder.Save(stream);
                    }
                    void Test(bool v,string msg){if(!v)throw new Exception(msg);log.WriteLine("PASS "+msg);}
                    await w.VerifyRegression(Test,Render);
                    foreach(bool dark in new[]{false,true}){
                        w.Width=910;w.Height=570;
                        w.opt.Dark=dark;w.ApplyTheme();
                        w.Settings(w,null!);
                        var row=w.DialogBody.Children.OfType<DockPanel>().Single();
                        var slider=row.Children.OfType<Slider>().Single();
                        var value=(TextBlock)row.Children.OfType<Border>().Single().Child;
                        double saved=w.opt.Blur;
                        slider.Value=0;
                        Test(value.Text=="0%" && w.Wallpaper.Effect==null,"minimum blur");
                        slider.Value=56;
                        Test(value.Text=="100%" && w.Wallpaper.Effect is System.Windows.Media.Effects.BlurEffect {Radius:56},"maximum blur");
                        var solid=w.DialogBody.Children.OfType<CheckBox>().First();
                        solid.IsChecked=true;solid.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Test(!slider.IsEnabled && value.Text=="已关闭","solid disables slider");
                        solid.IsChecked=false;solid.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Test(slider.IsEnabled && value.Text=="100%","restores blur");
                        slider.Value=31;
                        await Render(dark?"settings-dark":"settings-light");
                        Test(slider.ActualWidth is >250 and <350 && value.Text=="55%","compact blur and live percent");
                        var track=(System.Windows.Controls.Primitives.Track)slider.Template.FindName("PART_Track",slider);
                        Test(Math.Abs(track.Value-31)<0.001 && track.Thumb.ActualWidth==22,"thumb follows value");
                        Slider.IncreaseSmall.Execute(null,slider);
                        Test(value.Text=="56%" && w.opt.Blur>31,"keyboard one percent step");
                        track.Thumb.RaiseEvent(new System.Windows.Controls.Primitives.DragDeltaEventArgs(35,0){
                            RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragDeltaEvent});
                        Test(slider.Value>37 && slider.Value<40 && w.opt.Blur==slider.Value,"thumb drag changes blur");
                        slider.Value=31;
                        var acrylic=w.DialogBody.Children.OfType<CheckBox>().Skip(1).First();
                        if(acrylic.IsEnabled){
                            acrylic.IsChecked=true;acrylic.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            Test(w.Wallpaper.IsVisible?slider.IsEnabled:!slider.IsEnabled && value.Text=="系统","system mode or local fallback");
                            acrylic.IsChecked=false;acrylic.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        }
                        Test(w.AboutLink.IsVisible && w.AboutLink.ActualWidth<150 &&
                             w.AboutLink.ActualWidth>0 && !w.AboutPage.IsVisible,"compact link "+w.AboutLink.ActualWidth);
                        w.AboutLink.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await Render(dark?"about-dark":"about-light");
                        Test(w.LicenseText.IsVisible && w.LicenseText.Text.Contains("Copyright (c) 2026 lxw112190") &&
                             w.LicenseText.Text.Contains("THE SOFTWARE IS PROVIDED") && w.VersionLabel.Text.Contains("1.2.5"),"embedded notice");
                        if(dark)w.AboutLink.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        else w.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                            PresentationSource.FromVisual(w),Environment.TickCount,System.Windows.Input.Key.Escape)
                            {RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent});
                        Test(w.DialogButtons.IsVisible && slider.IsVisible && slider.Value==31,"unsaved settings intact");
                        w.Dismiss();
                        Test(w.opt.Blur==saved,"cancel restores saved blur");
                        w.ChooseDeep(w,null!);
                        Test(!w.AboutLink.IsVisible && w.DialogButtons.IsVisible,"settings link not shown in scan dialog");
                        w.Dismiss();
                    }
                    if(Environment.GetEnvironmentVariable("CLEANLITE_VERIFY_SETTINGS")=="1"){w.Close();return;}
                    async Task CheckPickers(bool dark){
                        w.opt.Dark=dark;w.ApplyTheme();
                        var theme=dark?"dark":"light";
                        w.ChooseDeep(w,null!);
                        await Render("picker-"+theme);
                        var grid=w.DialogBody.Children.OfType<Grid>().Single();
                        var controls=grid.Children.OfType<ComboBox>().ToArray();
                        var drive=controls.First();var size=controls.Last();
                        var full=grid.Children.OfType<TextBox>().Single();
                        Test(drive.ActualWidth==size.ActualWidth && size.ActualWidth is >=150 and <=160 &&
                             Grid.GetRow(drive)<Grid.GetRow(size) && Grid.GetColumn(drive)==Grid.GetColumn(size),"compact pickers "+drive.ActualWidth+" / "+size.ActualWidth);
                        Test(!full.IsVisible,"drive root not repeated");
                        foreach(var pair in new[]{(drive,"drive"),(size,"size")}){
                            var cb=pair.Item1;cb.Focus();cb.IsDropDownOpen=true;
                            await Task.Delay(250);
                            var popup=(System.Windows.Controls.Primitives.Popup)cb.Template.FindName("PART_Popup",cb);
                            Test(popup.IsOpen && FindOpenPicker(w.DialogBody)==cb,theme+" "+pair.Item2+" expanded");
                            var child=(FrameworkElement)popup.Child;
                            child.UpdateLayout();
                            int width=(int)child.ActualWidth,height=(int)child.ActualHeight;
                            Test(width>=cb.ActualWidth && width<=cb.ActualWidth+20 && height>80,"popup metrics "+width+"x"+height);
                            var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
                            bitmap.Render(child);var encoder=new PngBitmapEncoder();
                            encoder.Frames.Add(BitmapFrame.Create(bitmap));using var stream=File.Create(theme+"-"+pair.Item2+".png");encoder.Save(stream);
                            cb.SelectedIndex=1;
                            w.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                                PresentationSource.FromVisual(w),Environment.TickCount,System.Windows.Input.Key.Escape)
                                {RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent});
                            Test(!cb.IsDropDownOpen,"Escape dismissed only the list");
                            Test(w.Overlay.IsVisible && cb.SelectedIndex==1,"selection inside dialog");
                        }
                        drive.Items.Add(@"D:\Demo\Projects\CleanLite\用于验证超长路径的文件夹\项目资料\开发工作区\文档目录");
                        drive.SelectedIndex=drive.Items.Count-1;
                        await Render("long-"+theme);
                        Test(full.IsVisible && full.Text==drive.SelectedItem.ToString() && full.ActualHeight<=72,"custom path shown");
                        drive.SelectedIndex=0;
                        Test(!full.IsVisible,"switching back hides custom path");
                        w.Dismiss();
                    }
                    w.opt.Acrylic=false;w.opt.Solid=false;
                    await CheckPickers(false);await CheckPickers(true);
                    foreach(var dark in new[]{true,false}){
                        w.Width=dark?910:1220;w.Height=dark?570:820;
                        w.opt.Dark=dark;w.opt.Blur=56;w.ApplyTheme();
                        await Render(dark?"frame-dark":"frame-light");
                        Test(w.Base.Clip==null,"no inner window mask");
                        var region=CreateRectRgn(0,0,1,1);
                        try{
                            int kind=GetWindowRgn(new System.Windows.Interop.WindowInteropHelper(w).Handle,region);
                            Test(kind==3 && !PtInRegion(region,1,1) && PtInRegion(region,120,150),"rounded native region");
                        } finally{DeleteObject(region);}
                        var image=new RenderTargetBitmap((int)w.Base.ActualWidth,(int)w.Base.ActualHeight,96,96,PixelFormats.Pbgra32);
                        image.Render(w.Base);
                        foreach(int x in new[]{0,image.PixelWidth-18})
                        foreach(int y in new[]{0,image.PixelHeight-18}){
                            var pixels=new byte[18*18*4];
                            image.CopyPixels(new Int32Rect(x,y,18,18),pixels,18*4,0);
                            Test(Enumerable.Range(0,18*18).All(i=>pixels[4*i+3]==255 && pixels[4*i]>24),"background fills corner "+x+","+y);
                        }
                    }
                    if(Environment.GetEnvironmentVariable("CLEANLITE_VERIFY_PICKERS")=="1"){w.Close();return;}
                    w.Width=1220;w.Height=820;
                    await w.RunScan(false,SystemRoot);
                    log.WriteLine(w.Status.Text+"  "+w.Count.Text);foreach(var entry in w.all) log.WriteLine(entry.Name+"  "+entry.Amount+"  "+entry.Label);
                    Test(w.all.Count>0,"real quick scan");
                    Test(w.all.All(x=>!x.Picked)&&!w.Manual.IsEnabled,"nothing preselected");
                    w.opt.Dark=false;w.ApplyTheme();await Render("native");
                    Test(w.all.SelectMany(g=>g.Files).All(f=>File.Exists(f.Path)), "preview paths exist");
                    w.AutoClick(w,null!);
                    Test(w.Overlay.IsVisible,"auto dialog");
                    var lb=w.DialogBody.Children.OfType<ListBox>().Single();
                    var proposed=(Selection[])lb.ItemsSource;
                    Test(proposed.Length>0 && proposed.All(x=>x.Group.Rule.Level==Risk.Safe),"safe entries only");
                    var master=w.DialogBody.Children.OfType<CheckBox>().Single();
                    master.IsChecked=false;master.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Test(!w.DialogButtons.Children[1].IsEnabled,"disabled on empty");
                    master.IsChecked=true;master.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Render("native-confirm");
                    w.Dismiss();
                    var single=w.visible.First(x=>x.Enabled);single.Picked=true;w.UpdateTotals();
                    w.ManualClick(w,null!);
                    Test(w.Overlay.IsVisible && ((Selection[])w.DialogBody.Children.OfType<ListBox>().Single().ItemsSource).All(x=>x.Group==single),"manual subset");
                    w.Dismiss();
                    w.Search.Text=single.Path;Test(w.visible.Count>0&&!w.Manual.IsEnabled,"search resets selection");
                    w.Search.Clear();w.opt.Dark=true;w.ApplyTheme();w.Width=1220;w.Height=820;
                    await Render("native-dark");w.Width=910;w.Height=570;await Render("narrow");w.ChooseDeep(w,null!);await Render("narrow-picker");w.Dismiss();
                    w.Settings(w,null!);await Render("native-settings");w.Dismiss();
                    // See rows, not just progress text, while the worker is still scanning.
                    w.Width=1220;w.Height=820;
                    var clock=System.Diagnostics.Stopwatch.StartNew();
                    var live=w.RunScan(true,SystemRoot);
                    async Task WaitFor(int count) {
                        while(!live.IsCompleted && w.all.Count<count && clock.ElapsedMilliseconds<55000)await Task.Delay(40);
                    }
                    await WaitFor(1);
                    log.WriteLine($"First result {clock.ElapsedMilliseconds} ms. {w.Status.Text}  {w.Count.Text}");
                    Test(w.busy && !live.IsCompleted && w.Rows.Items.Count>0 && w.Rows.IsEnabled,"live results before completion");
                    Test(w.Count.Text.StartsWith(w.visible.Count+" 项") && w.fileCount?.Text==w.all.Count.ToString(),"live counts");
                    int firstCount=w.all.Count;
                    w.TogglePause(w,null!);await Task.Delay(380);
                    Test(w.all.Count==firstCount && w.Summary.Text=="已暂停","pause holds visible items");
                    w.Search.Text=w.visible.First().Name;
                    string term=w.Search.Text;
                    w.SortBySize(w,null!);
                    w.TogglePause(w,null!);
                    await WaitFor(firstCount+1);
                    Test(w.all.Count>firstCount && w.visible.All(x=>Matches(x,term)) && w.visible.Count==w.all.Count(x=>Matches(x,term)),"search kept across batches");
                    w.Search.Clear();w.SortBySize(w,null!);
                    await WaitFor(13);
                    Test(w.busy && w.visible.Count>=13,"multiple live batches");
                    log.WriteLine($"First 13+ entries at {clock.ElapsedMilliseconds} ms including pause");await Render("during-scan");
                    var viewer=(ScrollViewer)w.Rows.Template.FindName("PART_ScrollViewer",w.Rows);
                    viewer.ScrollToVerticalOffset(185);await Task.Delay(150);
                    int current=w.all.Count;var source=w.Rows.ItemsSource;
                    await WaitFor(current+1);
                    Test(viewer.VerticalOffset>0 && w.Rows.ItemsSource==source,"list not reset while scrolling");
                    Test(w.visible.Select(x=>x.Size).SequenceEqual(w.visible.Select(x=>x.Size).OrderDescending()),"descending sort maintained");
                    Test(w.Count.Text.EndsWith(Display.Bytes(w.visible.Sum(x=>x.Size))) && w.visible.Count==w.Rows.Items.Count,"live bytes and rows");
                    w.TogglePause(w,null!);int retained=w.all.Count;w.Stop(w,null!);await live;
                    await Task.Delay(200);
                    Test(w.all.Count==retained && w.Status.Text.Contains("已取消") && w.Rows.ItemsSource==source,"cancel retains read-only rows and discards late hits");
                    await w.RunScan(true,SystemRoot);
                    Test(w.all.All(x=>Scan.Below(x.Path,w.scope)) && w.all.DistinctBy(x=>x.Path).Count()==w.all.Count,"no stale or duplicate hits");
                    Test(w.all.Any(x=>x.Category=="目录占用") && w.visible.Count==w.all.Count(x=>x.Category=="大文件"),"final large-file and directory counts");
                    Test(w.deepMode && w.all.Count>0 && w.all.All(x=>!x.Enabled),"deep scan read only");
                    log.WriteLine(w.Status.Text+" "+w.all.Count);await Render("native-deep");
                    w.Close();
                }catch(Exception e){log.WriteLine(e);app.Shutdown(2);}
            };
            app.Run(w);
        }catch(Exception e){log.WriteLine(e);}
    }
}
#endif
