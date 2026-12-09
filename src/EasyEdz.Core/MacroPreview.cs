using System.Buffers.Binary;
using System.Globalization;
using System.Xml;

namespace EasyEdz.Core;

public readonly record struct MacroPoint(double X,double Y);
public sealed record MacroLabel(MacroPoint Position,string Text);
public sealed class MacroVariantView(string type,string id)
{
    public string Type { get; }=type;
    public string Id { get; }=id;
    public List<MacroPoint[]> Strokes { get; }=[];
    public List<MacroLabel> Labels { get; }=[];
    public byte[]? Png { get; internal set; }
}

public static class MacroPreview
{
    public static IReadOnlyList<MacroVariantView> Read(Stream source,CancellationToken token=default)
    {
        if(source.CanSeek && source.Length>64L*1024*1024) throw new InvalidDataException("宏超过预览大小限制");
        using var r=XmlReader.Create(source,new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit, XmlResolver=null,MaxCharactersInDocument=64L*1024*1024 });
        var variants=new Dictionary<(string,string),MacroVariantView>();
        MacroVariantView View() { var key=(r.GetAttribute("MacroFuncType")??"",r.GetAttribute("VariantId")??""); if(!variants.TryGetValue(key,out var view)) { if(variants.Count>=128) throw new InvalidDataException("变体过多"); variants[key]=view=new(key.Item1,key.Item2); } return view; }
        r.MoveToContent(); if(r.LocalName!="EplanPxfRoot") throw new InvalidDataException("不是支持的 PXF 宏");
        MacroVariantView? active=null; int page=-1, count=0;
        while(r.Read()) {
            token.ThrowIfCancellationRequested();
            if(r.NodeType==XmlNodeType.EndElement) { if(r.Depth==page) page=-1; if(r.Depth==1) active=null; continue; }
            if(r.NodeType!=XmlNodeType.Element) continue;
            if(r.Depth==1 && r.Name=="VariantPreview") { var v=View(); if(v.Png==null) { using var subtree=r.ReadSubtree(); subtree.MoveToContent(); v.Png=Decode(subtree.ReadElementContentAsString()); } continue; }
            if(r.Depth==1 && r.Name=="MacroVariant") { active=View(); page=-1; continue; }
            if(active==null || active.Type=="10") continue;
            if(r.Depth==2 && r.Name=="O4" && !r.IsEmptyElement) {page=r.Depth; continue;}
            if(page<0 || r.Name is not ("O31" or "O32" or "O89" or "O30")) continue;
            if(++count>20000) throw new InvalidDataException("图元过多");
            bool Num(string? s,out double n)=>double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out n)&&double.IsFinite(n)&&Math.Abs(n)<1e9;
            bool Point(string key,out MacroPoint p) {p=default; var a=r.GetAttribute(key)?.Split('/'); if(a?.Length!=2||!Num(a[0],out var x)||!Num(a[1],out var y))return false; p=new(x,y);return true;}
            if(r.Name=="O31" && Point("A531",out var a)&&Point("A532",out var b)) active.Strokes.Add([a,b]);
            if(r.Name=="O89" && Point("A1651",out a)&&Point("A1652",out b)) active.Strokes.Add([a,new(b.X,a.Y),b,new(a.X,b.Y),a]);
            if(r.Name=="O32" && Point("A555",out var c)&&Point("A556",out var axis)&&Num(r.GetAttribute("A557"),out var ratio)&&Num(r.GetAttribute("A553"),out var start)&&Num(r.GetAttribute("A554"),out var end)) {
                double sweep=(end-start)%Math.Tau; if(sweep<=1e-12)sweep+=Math.Tau; int steps=Math.Max(2,(int)Math.Ceiling(sweep*10)); var pts=new MacroPoint[steps+1];
                for(int i=0;i<=steps;i++){double t=start+sweep*i/steps; pts[i]=new(c.X+axis.X*Math.Cos(t)-ratio*axis.Y*Math.Sin(t),c.Y+axis.Y*Math.Cos(t)+ratio*axis.X*Math.Sin(t));} active.Strokes.Add(pts);
            }
            if(r.Name=="O30" && Point("A501",out var at) && r.GetAttribute("A511") is string text) {text=text.Split(';')[0];int prefix=text.IndexOf('@'); text=text[(prefix+1)..]; if(text.Length is >0 and <=256)active.Labels.Add(new(at,text));}
        }
        return variants.Values.ToArray();
    }
    static byte[]? Decode(string value) {
        if(value.Length>4_000_000)return null; const string sig=",137,80,78,71,13,10,26,10,"; int i=value.IndexOf(sig,StringComparison.Ordinal); if(i<1)return null;
        int before=value.LastIndexOf(',',i-1); if(before<0||!int.TryParse(value.AsSpan(before+1,i-before-1),out int n)||n<45||n>1_000_000)return null;
        var bytes=new byte[n]; var rest=value.AsSpan(i+1); for(int k=0;k<n;k++) {int j=rest.IndexOfAny(',', '}'); if(j<1||!byte.TryParse(rest[..j],NumberStyles.None,CultureInfo.InvariantCulture,out bytes[k]))return null;rest=rest[(j+1)..];}
        if(!bytes.AsSpan(12,4).SequenceEqual("IHDR"u8)||!bytes.AsSpan(n-8,4).SequenceEqual("IEND"u8))return null;
        uint w=BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16)),h=BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20)); return w is >0 and <=4096 && h is >0 and <=4096 && (ulong)w*h<=8_000_000?bytes:null;
    }
}
