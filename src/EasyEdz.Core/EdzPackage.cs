using System.Xml.Linq;

namespace EasyEdz.Core;

public sealed record Resource(string Path, bool IsPicture, bool Exists);
public sealed record Field(string Group, string Name, string Value);
public sealed record LoadProgress(string Stage, double Fraction, string Detail);
public sealed partial record Part(string Number, string Model, string Order, string Description, IReadOnlyList<Field> Fields, IReadOnlyList<Resource> Resources, IReadOnlyList<string> Links);

public sealed partial class EdzPackage : IDisposable
{
    public void Dispose() => contents.Dispose();
    readonly PackageContents contents;
    public IReadOnlyList<Part> Parts { get; }
    private EdzPackage(PackageContents contents, List<Part> parts, string sourcePath) => (this.contents, Parts, SourcePath) = (contents, parts.AsReadOnly(), Path.GetFullPath(sourcePath));
    public string SourcePath { get; }
    public Stream? Open(Resource resource) => contents.Open(resource.Path);
    public static EdzPackage Load(string path, CancellationToken token = default, IProgress<LoadProgress>? progress = null)
    {
        var data = PackageContents.Read(path, token, progress);
        try { return Parse(path,token,data,progress); }
        catch { data.Dispose(); throw; }
    }
    static EdzPackage Parse(string path,CancellationToken token,PackageContents data,IProgress<LoadProgress>? progress)
    {
        var manifest = data.Xml("manifest.xml");
        var packages = manifest.Root?.Element("packages") ?? throw new InvalidDataException("未找到部件清单。");
        var partPackages = packages.Elements("package").Where(p => (string?)p.Attribute("type") == "part").ToArray();
        var parts = new List<Part>();
        int parsed = 0;
        progress?.Report(new LoadProgress("正在解析部件", 0, $"共 {partPackages.Length} 个部件文件"));
        foreach (var package in partPackages)
        {
            token.ThrowIfCancellationRequested();
            var items = package.Element("items")?.Elements("item").ToArray() ?? [];
            static string PathOf(XElement i) => PackageContents.Key($"items/{i.Attribute("type")?.Value}/{i.Attribute("locator")?.Value}");
            var file = items.FirstOrDefault(i => (string?)i.Attribute("name") == "part" && (string?)i.Attribute("type") == "partxml") ?? throw new InvalidDataException("部件清单缺少 XML 引用。");
            var resources = items.Where(i => (string?)i.Attribute("type") != "partxml").Select(i => { var key = PathOf(i); return new Resource(key, (string?)i.Attribute("type") == "picture", data.Contains(key)); }).ToArray();
            var root = data.Xml(PathOf(file)).Root;
            var records = root?.Elements("part").ToArray();
            if (records is not { Length: > 0 }) throw new InvalidDataException("部件 XML 没有部件记录。");
            foreach (var p in records)
            {
                string Get(string key) => (string?)p.Attribute(key) ?? "";
                var fields = p.Attributes().Select(a => new Field("部件", a.Name.LocalName, a.Value)).ToList();
                void Collect(XElement parent,string prefix) {
                    var counts=new Dictionary<XName,int>();
                    foreach(var child in parent.Elements()) {
                        token.ThrowIfCancellationRequested(); counts.TryGetValue(child.Name,out var index); counts[child.Name]=++index;
                        var label=child.Name.LocalName=="variant" ? "变型 "+((string?)child.Attribute("P_ARTICLE_VARIANT")??index.ToString()) : $"{child.Name.LocalName}[{index}]";
                        var group=prefix.Length==0?label:prefix+" / "+label;
                        fields.AddRange(child.Attributes().Select(a=>new Field(group,a.Name.LocalName,a.Value)));
                        if(!child.HasElements && !string.IsNullOrWhiteSpace(child.Value)) fields.Add(new Field(group,"文本",child.Value));
                        Collect(child,group);
                    }
                }
                Collect(p,"");
                var links = p.Attributes().Where(a => a.Name.LocalName.StartsWith("P_ARTICLE_EXTERNAL_DOCUMENT_", StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(a.Value)).Select(a => a.Value).ToArray();
                parts.Add(new(Get("P_ARTICLE_PARTNR"), Get("P_ARTICLE_TYPENR"), Get("P_ARTICLE_ORDERNR"), Get("P_ARTICLE_DESCR1"), fields, resources, links) { LengthUnit = (string?)root?.Attribute("length-unit") ?? "" });
            }
            parsed++;
            progress?.Report(new LoadProgress("正在解析部件", partPackages.Length == 0 ? 1 : (double)parsed / partPackages.Length, $"{parsed} / {partPackages.Length} 个部件文件"));
        }
        return new(data, parts, path);
    }
    public IEnumerable<Part> Search(string query) => Search(Parts, query);
    public static IEnumerable<Part> Search(IEnumerable<Part> parts, string query)
    {
        var q = query.Trim();
        if (q.Length == 0) return parts;
        const StringComparison cmp = StringComparison.OrdinalIgnoreCase;
        return parts.Select(p => (part:p, rank:new[]{p.Number,p.Model,p.Order}.Min(s => s.Equals(q,cmp) ? 0 : s.Contains(q,cmp) ? 1 : 2))).Where(x => x.rank < 2).OrderBy(x => x.rank).Select(x => x.part);
    }
}
