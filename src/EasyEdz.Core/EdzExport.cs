using SharpCompress.Archives.SevenZip;
using SharpCompress.Common;
using SharpCompress.Writers;
using SharpCompress.Writers.SevenZip;

namespace EasyEdz.Core;

public sealed partial class EdzPackage
{
    public void Export(IEnumerable<Part> selected, string target, CancellationToken token = default)
    {
        target = Path.GetFullPath(target);
        if (StringComparer.OrdinalIgnoreCase.Equals(SourcePath, target) || File.Exists(target)) throw new IOException("目标已存在，请选择新的文件名。");
        var numbers = selected.Select(p => p.Number).ToHashSet(StringComparer.Ordinal);
        var unique = Parts.Where(p => numbers.Contains(p.Number)).GroupBy(p => p.Number).Where(g => g.Count() == 1).Select(g => g.Key);
        if (numbers.Count == 0 || numbers.Contains("") || !numbers.SetEquals(unique)) throw new InvalidDataException("请选择具有唯一部件编号的记录。");
        var doc = contents.Xml("manifest.xml");
        var entries = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in doc.Root!.Element("packages")!.Elements("package").ToArray())
        {
            var key = (string?)node.Attribute("key") ?? "";
            if ((string?)node.Attribute("type") != "part" || !numbers.Contains(key)) { node.Remove(); continue; }
            if (!found.Add(key)) throw new InvalidDataException("清单键重复：" + key);
            foreach (var item in node.Element("items")!.Elements("item"))
            {
                var path = PackageContents.Key($"items/{item.Attribute("type")?.Value}/{item.Attribute("locator")?.Value}");
                using var check = contents.Open(path) ?? throw new InvalidDataException("无法导出，缺少依赖：" + path);
                entries.Add(path);
            }
        }
        if (!found.SetEquals(numbers)) throw new InvalidDataException("所选记录与原清单键不一致，不能安全拆包。");
        var temp = Path.Combine(Path.GetDirectoryName(target)!, Guid.NewGuid()+".partial");
        try
        {
            using var manifest = new MemoryStream(); doc.Save(manifest); manifest.Position=0;
            using (var output = new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
            using (var writer = WriterFactory.OpenWriter(output, ArchiveType.SevenZip, new SevenZipWriterOptions()))
            {
                writer.Write("manifest.xml", manifest);
                foreach (var key in entries) { token.ThrowIfCancellationRequested(); using var stream = contents.Open(key)!; writer.Write(key, stream); }
            }
            var remaining = new HashSet<string>(entries, StringComparer.OrdinalIgnoreCase) { "manifest.xml" };
            var actual = new byte[65536]; var expected = new byte[actual.Length];
            using (var input = File.OpenRead(temp))
            using (var archive = SevenZipArchive.OpenArchive(input))
            foreach (var entry in archive.Entries)
            {
                token.ThrowIfCancellationRequested();
                var key = PackageContents.Key(entry.Key ?? "");
                if (entry.IsDirectory || !remaining.Remove(key)) throw new InvalidDataException("导出包包含意外条目：" + key);
                using var dependency = key == "manifest.xml" ? null : contents.Open(key);
                var original = dependency ?? manifest; original.Position = 0;
                if (entry.Size != original.Length) throw new InvalidDataException("导出条目长度不一致：" + key);
                using var decoded = entry.OpenEntryStream();
                int n;
                while ((n = original.Read(expected)) > 0)
                {
                    token.ThrowIfCancellationRequested(); decoded.ReadExactly(actual, 0, n);
                    if (!expected.AsSpan(0,n).SequenceEqual(actual.AsSpan(0,n))) throw new InvalidDataException("导出内容不一致：" + key);
                }
                if (decoded.ReadByte() != -1) throw new InvalidDataException("导出条目包含额外数据：" + key);
            }
            if (remaining.Count != 0) throw new InvalidDataException("导出包缺少预期条目。");
            token.ThrowIfCancellationRequested(); File.Move(temp,target);
        }
        finally { if(File.Exists(temp)) File.Delete(temp); }
    }
}
