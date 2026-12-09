using EasyEdz.Core;
using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace EasyEdz.Viewer;
public partial class MainWindow : Window
{
    EdzPackage? package;
    CancellationTokenSource? loading;
    public MainWindow() { InitializeComponent(); Closing += (_,e) => { if (!IsEnabled) e.Cancel=true; }; Closed += (_,_) => { loading?.Cancel(); package?.Dispose(); }; var args=Environment.GetCommandLineArgs(); if(args.Length==2) Loaded += async (_,_) => await LoadPackage(args[1]); }
    async void Browse(object sender,RoutedEventArgs e) { var d=new OpenFileDialog {Filter="EPLAN 数据包 (*.edz)|*.edz"}; if(d.ShowDialog(this)==true) await LoadPackage(d.FileName); }
    async void Dropped(object sender,DragEventArgs e) { if(e.Data.GetData(DataFormats.FileDrop) is string[] {Length:1} f && Path.GetExtension(f[0]).Equals(".edz",StringComparison.OrdinalIgnoreCase)) await LoadPackage(f[0]); else Status.Text="请一次拖入一个 EDZ 文件。"; }
    async Task LoadPackage(string path)
    {
        loading?.Cancel(); using var request=new CancellationTokenSource(); loading=request;
        LoadPanel.Visibility=Visibility.Visible; LoadBar.Value=0; LoadStage.Text=Path.GetFileName(path)+" · 正在读取…"; Status.Text="正在读取部件包…";
        var progress=new Progress<LoadProgress>(p=>{ LoadBar.Value=p.Fraction*100; LoadStage.Text=Path.GetFileName(path)+" · "+p.Stage+"（"+p.Detail+"）"; });
        try { var next=await Task.Run(()=>EdzPackage.Load(path,request.Token,progress)); if(request.IsCancellationRequested) { next.Dispose(); return; } var old=package; package=next; old?.Dispose(); PackageName.Text=Path.GetFileName(path); ResetCatalog(); Query.Clear(); Filter(); Query.Focus(); }
        catch(OperationCanceledException) { if(loading==request) Status.Text="已取消读取。"; }
        catch(Exception ex) { if(loading==request) Status.Text="打开失败，未替换当前包："+ex.Message; }
        finally { if(loading==request) { loading=null; LoadPanel.Visibility=Visibility.Collapsed; } }
    }
    void CancelLoad(object sender,RoutedEventArgs e) { loading?.Cancel(); Status.Text="正在取消读取…"; }
    void FilterChanged(object sender,TextChangedEventArgs e) => Filter();
    void Filter() { if(package==null) return; var prefix=(Categories.SelectedItem as TreeViewItem)?.Tag as string[] ?? []; var hits=package.Search(Query.Text).Where(p=>p.Category.Take(prefix.Length).SequenceEqual(prefix) && (Maker.SelectedIndex<=0 || p.Manufacturer==(string?)Maker.SelectedItem)); var rows=hits.Select(p=>catalog[p]).ToList(); Results.ItemsSource=rows; Results.SelectedIndex=rows.Count>0?0:-1; Status.Text=$"匹配 {rows.Count} / {package.Parts.Count} 条部件"; CountMarks(); }
    void WindowKey(object sender,KeyEventArgs e) { if(Keyboard.Modifiers==ModifierKeys.Control && e.Key==Key.F) { Query.Focus(); Query.SelectAll(); e.Handled=true; } else if(Query.IsKeyboardFocusWithin && e.Key==Key.Down && Results.Items.Count>0) { Results.Focus(); Results.SelectedIndex=0; Results.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)); e.Handled=true; } }
    void Selected(object sender,SelectionChangedEventArgs e)
    {
        var p=(Results.SelectedItem as CatalogRow)?.Part; Heading.Text=p?.Number??"未选中部件";
        Specs.Text=p==null?"":"订货编号："+(p.Order.Length==0?"未提供":p.Order);
        CopyNumber.IsEnabled=!string.IsNullOrEmpty(p?.Number); CopyOrder.IsEnabled=!string.IsNullOrEmpty(p?.Order); Properties.ItemsSource=p?.CommonFields().ToArray();
        RawFields.ItemsSource=p?.Fields;
        LoadMacros(p);
        Preview.Source=null; ImageStatus.Text="无图片"; Pictures.ItemsSource=p?.Resources.Where(r=>r.IsPicture).ToArray(); Pictures.SelectedIndex=Pictures.Items.Count>0?0:-1;
        Attachments.ItemsSource=p?.Resources.Where(r=>!r.IsPicture).ToArray(); AttachmentLabel.Text=Attachments.Items.Count==0?"无内嵌附件":$"内嵌附件：{Attachments.Items.Count}"; External.Text=p==null||p.Links.Count==0?"无":string.Join("\n",p.Links);
    }
    void Copy(object sender,RoutedEventArgs e) { if(Results.SelectedItem is CatalogRow row) try { Clipboard.SetText(sender==CopyNumber?row.Part.Number:row.Part.Order); Status.Text="已复制"; } catch(Exception ex) { Status.Text="无法访问剪贴板："+ex.Message; } }
    void PictureChanged(object sender,SelectionChangedEventArgs e)
    {
        Preview.Source=null; if(Pictures.SelectedItem is not Resource r) return;
        try { using var stream=package?.Open(r); if(stream==null) { ImageStatus.Text="图片引用失效"; return; } var b=new BitmapImage(); b.BeginInit(); b.CacheOption=BitmapCacheOption.OnLoad; b.DecodePixelWidth=1200; b.StreamSource=stream; b.EndInit(); b.Freeze(); Preview.Source=b; ImageStatus.Text="双击图片放大"; } catch(Exception ex) { ImageStatus.Text="图片无法显示："+ex.Message; }
    }
    void Zoom(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2 || Preview.Source == null || Pictures.SelectedItem is not Resource picture) return;
        e.Handled = true;
        try
        {
            using var source = package?.Open(picture) ?? throw new IOException("图片引用失效");
            var decoder = BitmapDecoder.Create(source, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            BitmapEncoder encoder = decoder is JpegBitmapDecoder ? new JpegBitmapEncoder { QualityLevel = 95 } : new PngBitmapEncoder();
            var extension = encoder is JpegBitmapEncoder ? ".jpg" : ".png";
            var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "EasyEdzViewer", "Pictures"));
            foreach (var old in dir.EnumerateFiles("preview-*").Where(f => f.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-7)))
                try { old.Delete(); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            var path = Path.Combine(dir.FullName, $"preview-{Guid.NewGuid():N}{extension}");
            encoder.Frames.Add(BitmapFrame.Create(decoder.Frames[0]));
            using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write)) encoder.Save(output);
            using var viewer = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true, Verb = "open" });
        }
        catch (Exception ex)
        {
            Status.Text = "无法使用系统看图软件，已切换到内置预览：" + ex.Message;
            new Window { Owner = this, Title = Heading.Text, Width = 900, Height = 650, Content = new Image { Source = Preview.Source } }.ShowDialog();
        }
    }
    void SaveAttachment(object sender,RoutedEventArgs e) { if(Attachments.SelectedItem is not Resource r) { Status.Text="请先选择附件。"; return; } try { using var s=package?.Open(r); if(s==null) {Status.Text="附件引用失效";return;} var d=new SaveFileDialog {FileName=Path.GetFileName(r.Path),OverwritePrompt=true}; if(d.ShowDialog(this)!=true)return; using var output=File.Create(d.FileName); s.CopyTo(output); Status.Text="附件已另存"; } catch(Exception ex) {Status.Text="另存失败："+ex.Message;} }
}
