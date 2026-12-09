using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Text.RegularExpressions;
using EasyEdz.Core;
using Microsoft.Win32;

namespace EasyEdz.Viewer;
public sealed class CatalogRow(Part part) { public Part Part {get;}=part; public bool Marked {get;set;} }
public partial class MainWindow
{
    Dictionary<Part,CatalogRow> catalog = new();
    void ResetCatalog() {
        catalog=package!.Parts.ToDictionary(p=>p,p=>new CatalogRow(p));
        Categories.Items.Clear(); var root=new TreeViewItem {Header=$"全部部件 ({catalog.Count})",Tag=Array.Empty<string>(),IsExpanded=true}; Categories.Items.Add(root);
        void Branch(TreeViewItem parent,IEnumerable<Part> parts,string[] prefix) { if(prefix.Length==3)return; string[] labels=["产品大组","产品组","子组"]; foreach(var g in parts.GroupBy(p=>p.Category[prefix.Length]).OrderBy(g=>g.Key)) { string[] next=[..prefix,g.Key]; var child=new TreeViewItem {Header=$"{CategoryNames.Display(prefix.Length,g.Key)} · {g.Count()} 项",ToolTip=labels[prefix.Length]+"，EPLAN 编号："+g.Key,Tag=next,IsExpanded=true}; parent.Items.Add(child); Branch(child,g,next); } }
        Branch(root,package.Parts,[]); root.IsSelected=true; Maker.ItemsSource=new[]{"全部制造商"}.Concat(package.Parts.Select(p=>p.Manufacturer).Distinct().Order()).ToArray(); Maker.SelectedIndex=0;
    }
    void MakerChanged(object sender,SelectionChangedEventArgs e)=>Filter();
    void CategoryChanged(object sender,RoutedPropertyChangedEventArgs<object> e)=>Filter();
    void CountMarks()=>CheckedCount.Text=$"已勾选 {catalog.Values.Count(r=>r.Marked)}";
    void MarkClicked(object sender,RoutedEventArgs e) { if(sender is CheckBox { DataContext:CatalogRow r } box) r.Marked=box.IsChecked==true; CountMarks(); }
    void CheckVisible(object sender,RoutedEventArgs e) { foreach(var r in Results.Items.OfType<CatalogRow>())r.Marked=true; Results.Items.Refresh(); CountMarks(); }
    void ClearChecked(object sender,RoutedEventArgs e) { foreach(var r in catalog.Values) r.Marked=false; Results.Items.Refresh(); CountMarks(); }
    async void ExportCombined(object sender,RoutedEventArgs e)=>await ExportMarked(false);
    async void ExportSingles(object sender,RoutedEventArgs e)=>await ExportMarked(true);
    async Task ExportMarked(bool split) {
        var source=package; var parts=catalog.Values.Where(r=>r.Marked).Select(r=>r.Part).ToArray(); if(source==null || parts.Length==0){Status.Text="请先勾选待导出的部件。";return;}
        string target;
        if(split) { var d=new OpenFolderDialog {Title=$"选择 {parts.Length} 个独立 EDZ 的目标目录"}; if(d.ShowDialog(this)!=true)return; target=d.FolderName; }
        else { var d=new SaveFileDialog {Title=$"合并导出 {parts.Length} 个部件",Filter="EDZ 部件包|*.edz",DefaultExt=".edz",FileName="选中部件.edz"}; if(d.ShowDialog(this)!=true)return; target=d.FileName; }
        loading?.Cancel(); IsEnabled=false; Status.Text="正在写入并复核 EDZ…"; int done=0;
        try { await Task.Run(()=>{ if(!split){source.Export(parts,target);done=1;return;} foreach(var p in parts) { var stem=new string(p.Number.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c).Take(100).ToArray()).Trim().TrimEnd('.'); if(stem.Length==0 || Regex.IsMatch(stem,@"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)",RegexOptions.IgnoreCase)) stem="部件_"+stem; var dest=Path.Combine(target,stem+".edz"); for(int i=2;File.Exists(dest)||Directory.Exists(dest);i++)dest=Path.Combine(target,$"{stem} ({i}).edz"); source.Export([p],dest);done++; } }); Status.Text=$"已导出并复核 {done} 个 EDZ：{target}"; }
        catch(Exception ex){Status.Text=$"导出停止，已完成 {done} 个文件：{ex.Message}";} finally{IsEnabled=true;}
    }
}
