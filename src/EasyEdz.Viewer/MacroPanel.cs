using EasyEdz.Core;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EasyEdz.Viewer;
public partial class MainWindow
{
    sealed record Choice(string Title,string Path,bool Model,ImageSource? Image,string Status)
    {
        // WPF automation asks for an item name on the UI thread. Never stringify the decoder.
        public override string ToString() => Title;
    }
    CancellationTokenSource? macroRequest;
    static ImageSource? Draw(MacroVariantView v) {
        if(v.Png!=null) { using var s=new MemoryStream(v.Png); var b=BitmapFrame.Create(s,BitmapCreateOptions.None,BitmapCacheOption.OnLoad); b.Freeze();return b; }
        if(v.Type=="10" || v.Strokes.Count+v.Labels.Count==0)return null;
        var g=new DrawingGroup(); var points=v.Strokes.SelectMany(x=>x).Concat(v.Labels.Select(x=>x.Position)).ToArray(); double left=points.Min(p=>p.X),top=points.Max(p=>p.Y),size=Math.Max(.01,Math.Max(points.Max(p=>p.X)-left,top-points.Min(p=>p.Y))); Point P(MacroPoint p)=>new((p.X-left)*500/size,(top-p.Y)*500/size);
        using(var dc=g.Open()){var pen=new Pen(Brushes.DarkSlateGray,2);foreach(var stroke in v.Strokes){var geo=new StreamGeometry();using(var ctx=geo.Open()){ctx.BeginFigure(P(stroke[0]),false,false);for(int i=1;i<stroke.Length;i++)ctx.LineTo(P(stroke[i]),true,false);}geo.Freeze();dc.DrawGeometry(null,pen,geo);}foreach(var l in v.Labels)dc.DrawText(new FormattedText(l.Text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Microsoft YaHei UI"),15,Brushes.DarkSlateGray,1),P(l.Position));}
        var img=new DrawingImage(g);img.Freeze();return img;
    }
    async void LoadMacros(Part? part) {
        macroRequest?.Cancel(); GraphicChoices.ItemsSource=ModelChoices.ItemsSource=null; GraphicImage.Source=ModelImage.Source=null; GraphicMacros.Text=ThreeDMacros.Text=part==null?"未选中部件":"正在读取宏…";
        var pkg=package;if(part==null||pkg==null)return; using var req=new CancellationTokenSource(); macroRequest=req;
        try { var items=await Task.Run(()=>{
            var list=new List<Choice>(); var refs=part.Fields.Where(f=>f.Name is "P_ARTICLE_MACRO" or "P_ARTICLE_MACRONAME" or "P_ARTICLE_GRAPHICSMACRO" or "P_ARTICLE_GROUPSYMBOLMACRO" or "P_ARTICLE_3DMACRO").Where(f=>!string.IsNullOrWhiteSpace(f.Value)).ToArray(); var matched=new HashSet<Field>();
            foreach(var r in part.Resources.Where(r=>r.Path.StartsWith("items/macro/",StringComparison.OrdinalIgnoreCase)).DistinctBy(r=>r.Path)) {
                req.Token.ThrowIfCancellationRequested();var name=r.Path[12..]; var fields=refs.Where(f=> ("/"+f.Value.Replace('\\','/')).EndsWith("/"+name,StringComparison.OrdinalIgnoreCase)).ToArray();matched.UnionWith(fields); string kind=fields.Any(f=>f.Name=="P_ARTICLE_GROUPSYMBOLMACRO")?"原理图宏引用":fields.Length>0?"图形宏引用":"包内宏";
                try { using var stream=pkg.Open(r)??throw new IOException("宏文件缺失"); var views=MacroPreview.Read(stream,req.Token); if(views.Count==0)throw new InvalidDataException("没有可识别的变体");foreach(var v in views){var img=Draw(v);bool model=v.Type=="10";list.Add(new($"{(model?"3D":kind)} · {Path.GetFileName(name)} · {v.Id}",r.Path,model,img,img==null?"此变体没有支持的预览数据":model?"宏内嵌静态预览":"二维宏预览"));} }
                catch(Exception ex) when(ex is not OperationCanceledException) { list.Add(new(Path.GetFileName(name),r.Path,fields.Any(f=>f.Name=="P_ARTICLE_3DMACRO"),null,ex.Message)); }
            }
            foreach(var f in refs.Except(matched))list.Add(new(f.Value,f.Value,f.Name=="P_ARTICLE_3DMACRO",null,"未匹配到包内宏文件"));return list;
        },req.Token); if(req.IsCancellationRequested||package!=pkg||!IsLoaded)return;
        GraphicMacros.Text="无二维宏";ThreeDMacros.Text="无三维宏";GraphicChoices.ItemsSource=items.Where(i=>!i.Model).ToArray();ModelChoices.ItemsSource=items.Where(i=>i.Model).ToArray();GraphicChoices.SelectedIndex=GraphicChoices.Items.Count>0?0:-1;ModelChoices.SelectedIndex=ModelChoices.Items.Count>0?0:-1;
        } catch(OperationCanceledException){} catch(Exception ex){if(!req.IsCancellationRequested)GraphicMacros.Text=ThreeDMacros.Text="预览失败："+ex.Message;} finally {if(macroRequest==req)macroRequest=null;}
    }
    void MacroChanged(object sender,SelectionChangedEventArgs e){if(sender is ComboBox {SelectedItem:Choice c}){var img=c.Model?ModelImage:GraphicImage;img.Source=c.Image;img.ToolTip=c.Path;(c.Model?ThreeDMacros:GraphicMacros).Text=c.Status;}}
}
