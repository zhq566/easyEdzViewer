using EasyEdz.Core;
using SharpCompress.Writers;

void Check(bool value, string name) { if (!value) throw new Exception(name); Console.WriteLine("PASS " + name); }
if(args is ["--language-check"]) {
    foreach(var (raw,expected) in new[]{("en_US@socket;zh_TW@插座繁體;zh_CN@插座;","插座"),("zh_CN@;en_US@socket;","socket"),("de_DE@Dose;??_??@通用;","通用"),("en_US@first;de_DE@zweite;","first"),("zh_CN@端子; 2.5 mm²;","端子; 2.5 mm²"),("abc@example.com; A/B","abc@example.com; A/B")}) {
        var langPart=new Part("A","","","",[new("部件","P_ARTICLE_DESCR1",raw),new("部件","P_ARTICLE_MANUFACTURER",raw)],[],[]);
        Check(langPart.CommonFields().Where(f=>f.Name is "部件描述" or "制造商").All(f=>f.Value==expected) && langPart.Fields.All(f=>f.Value==raw),"display language: "+expected);
    } return;
}
if(args is ["--macro-check",var sample]) {
    using var macroPackage=EdzPackage.Load(sample);
    MacroVariantView Read(Part p,string file){var r=p.Resources.Single(r=>r.Path.EndsWith("/"+file));using var s=macroPackage.Open(r)!;return MacroPreview.Read(s).Single();}
    var ch=macroPackage.Parts.First(p=>p.Fields.Any(f=>f.Name=="P_ARTICLE_MACRO" && f.Value.EndsWith("AC30 2P 10A.ema")));
    var se=macroPackage.Parts.First(p=>p.Fields.Any(f=>f.Name=="P_ARTICLE_GROUPSYMBOLMACRO" && f.Value.EndsWith("EA9XN210.ema")));
    var graphic=Read(ch,"AC30 2P 10A.ema");var schematic=Read(se,"EA9XN210.ema");var model=Read(se,"EA9XN210_3D.ema");
    Check(graphic.Id=="0" && graphic.Strokes.Count==38,"CHINT layout: 26 lines, 8 arcs and 4 rectangles");
    Check(schematic.Id=="1" && schematic.Strokes.Count==12 && schematic.Labels.Count==3,"Schneider schematic reference: 12 strokes and 3 labels");
    Check(model.Type=="10" && model.Png?.Length==4915 && System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(model.Png.AsSpan(16))==320 && System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(model.Png.AsSpan(20))==200,"same part: embedded 320 x 200 3D PNG");return;
}
if(args.Length==2 && args[0]=="--macro-probe") {
    using var pkgProbe=EdzPackage.Load(args[1]); var dir=Directory.CreateTempSubdirectory("edz-probe-"); Console.WriteLine(dir.FullName);
    foreach(var r in pkgProbe.Parts.SelectMany(p=>p.Resources).Distinct().Where(r=>r.Path.StartsWith("items/macro/"))) {
        using var source=pkgProbe.Open(r)!; if(source.Length>64*1024*1024) continue;
        using var output=File.Create(Path.Combine(dir.FullName,Guid.NewGuid()+".ema"));source.CopyTo(output);Console.WriteLine($"{r.Path} -> {output.Name} ({source.Length})");
    } return;
}
if(args.Length==2 && args[0]=="--inspect") {
    var inspected=EdzPackage.Load(args[1]); Console.WriteLine("Parts: "+inspected.Parts.Count);
    foreach(var f in inspected.Parts.SelectMany(p=>p.Fields).GroupBy(f=>f.Name).Select(g=>g.First()).Where(f=>System.Text.RegularExpressions.Regex.IsMatch(f.Name,"MACRO|CONNECTION|PATTERN|PICTURE|CREATE|LASTCHANGE|WIDTH|HEIGHT|DEPTH|PRODUCT|MANUFACTURER|DESCR|TYPENR"))) Console.WriteLine(f.Group+" "+f.Name+" = "+f.Value);
    foreach(var r in inspected.Parts.SelectMany(p=>p.Resources).Distinct().Take(20)) Console.WriteLine(r.Path+" exists="+r.Exists);
    return;
}
if (args is ["--large-entry"]) {
    var work = Directory.CreateTempSubdirectory("edz-large-test-");
    try {
        var src = Path.Combine(work.FullName,"source.edz"); var dst = Path.Combine(work.FullName,"export.edz");
        using (var file=File.Create(src))
        using (var writer=SharpCompress.Writers.WriterFactory.OpenWriter(file,SharpCompress.Common.ArchiveType.SevenZip,new SharpCompress.Writers.SevenZip.SevenZipWriterOptions())) {
            using var m=new MemoryStream("<root><packages><package type='part' key='A'><items><item name='part' type='partxml' locator='a.xml'/><item type='doc' locator='data.bin'/></items></package></packages></root>"u8.ToArray()); writer.Write("manifest.xml",m);
            using var x=new MemoryStream("<root><part P_ARTICLE_PARTNR='A'/></root>"u8.ToArray()); writer.Write("items/partxml/a.xml",x);
            var bytes=new byte[32*1024*1024+1]; bytes[^1]=123;
            using var b=new MemoryStream(bytes); writer.Write("items/doc/data.bin",b);
        }
        var cacheDir=Path.Combine(Path.GetTempPath(),"EasyEdzViewer","Packages");
        HashSet<string> CacheFiles() => Directory.Exists(cacheDir) ? Directory.GetFiles(cacheDir,"*.cache").ToHashSet() : [];
        var before=CacheFiles();
        using (var original=EdzPackage.Load(src)) {
            Check(CacheFiles().Except(before).Count()==1,"large attachment spilled to disk");
            original.Export(original.Parts,dst);
            using var exported=EdzPackage.Load(dst); using var stream=exported.Open(exported.Parts.Single().Resources.Single())!;
            stream.Seek(-1,SeekOrigin.End); Check(stream.Length==32*1024*1024+1 && stream.ReadByte()==123,"large attachment read/export/reopen");
        }
        Check(CacheFiles().SetEquals(before),"cache removed on dispose");
    } finally { work.Delete(true); }
    return;
}
var path = args.Length > 0 ? args[0] : Path.Combine("example","电缆v2.0_电气CAD吧.edz");
var pkg = EdzPackage.Load(path);
Check(pkg.Parts.Count == 59, "59 parts");
var p = pkg.Search("rvv-300/500v 2x1.5").Single();
Check(p.Number == "GY.RVV-300/500V 2x1.5" && p.Order == "", "exact model / separate identifiers");
Check(pkg.Search("RVV-300/500V").Count() == 9 && !pkg.Search("not-in-sample").Any(), "partial / missing");
Check(pkg.Parts.SelectMany(x => x.Resources).All(r => r.Exists && r.IsPicture), "resolved pictures");
using var image = pkg.Open(p.Resources.Single());
Check(image?.ReadByte() == 255 && image.ReadByte() == 216, "JPEG signature");
var synthetic = new[]{p with {Order="0012-X"}, p with {Order="0012"}, p};
Check(EdzPackage.Search(synthetic,"0012").Select(x=>x.Order).SequenceEqual(new[]{"0012","0012-X"}), "leading zeros / ranking");
Check(EdzPackage.Search(synthetic," ").Count()==3 && EdzPackage.Search(synthetic,p.Model).Count()==3,"empty / duplicate models");
try { EdzPackage.Load(path,new CancellationToken(true)); throw new Exception("ignored cancellation"); } catch(OperationCanceledException) { Console.WriteLine("PASS cancellation"); }
var folder = Directory.CreateTempSubdirectory("edz-export-test-");
try {
    var selected = pkg.Search("RVV-300/500V 2x").ToArray();
    var group = Path.Combine(folder.FullName,"combined.edz"); pkg.Export(selected,group);
    var combined = EdzPackage.Load(group);
    Check(combined.Parts.Count==3 && combined.Parts.All(x=>x.Resources.Single().Exists),"combined independent EDZ");
    using(var archive=SharpCompress.Archives.SevenZip.SevenZipArchive.OpenArchive(group)) Check(archive.Entries.Count()==6,"manifest + 3 parts + shared manufacturer + shared picture");
    foreach(var (part,index) in selected.Select((v,i)=>(v,i))) { var one=Path.Combine(folder.FullName,index+".edz"); pkg.Export([part],one); var single=EdzPackage.Load(one); Check(single.Parts.Single().Fields.SequenceEqual(part.Fields) && single.Parts.Single().Resources.Single().Exists,"standalone EDZ "+index); }
} finally { folder.Delete(true); }
