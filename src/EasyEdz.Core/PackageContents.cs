using SharpCompress.Archives.SevenZip;
using System.Xml;
using System.Xml.Linq;

namespace EasyEdz.Core;

internal sealed class PackageContents : IDisposable
{
    const long MiB = 1L << 20, MemoryBudget = 128 * MiB, MaxEntry = 8L << 30, MaxTotal = 64L << 30;
    readonly Dictionary<string, (byte[]? Data, long Offset, long Size)> files = new(StringComparer.OrdinalIgnoreCase);
    FileStream? spool;
    public void Dispose() => spool?.Dispose();

    internal static string Key(string name)
    {
        name = name.Replace('\\', '/');
        if (name.Contains(':') || name.Any(char.IsControl) || name.Split('/').Any(p => p is "" or "." or ".."))
            throw new InvalidDataException("包中包含无效的资源路径。");
        return name;
    }

    internal static PackageContents Read(string path, CancellationToken token, IProgress<LoadProgress>? progress = null)
    {
        token.ThrowIfCancellationRequested();
        using var input = File.OpenRead(path);
        if (input.Length > MaxTotal) throw new InvalidDataException("压缩包超过 64 GiB 限制。");
        using var archive = SevenZipArchive.OpenArchive(input);
        var entries = archive.Entries.Where(e => !e.IsDirectory).ToArray();
        if (entries.Length > 100000) throw new InvalidDataException("包内条目超过 100000 个。");
        long declared = 0;
        foreach (var entry in entries)
        {
            if (entry.Size < 0 || entry.Size > MaxEntry) throw new InvalidDataException("单项超过 8 GiB 限制。");
            declared += entry.Size;
            if (declared > MaxTotal) throw new InvalidDataException("解压总量超过 64 GiB 限制。");
        }
        var result = new PackageContents();
        try
        {
            long total = 0, resident = 0, processed = 0; int index = 0;
            var buffer = new byte[65536];
            progress?.Report(new LoadProgress("正在解压", 0, $"共 {entries.Length} 个条目"));
            foreach (var entry in entries)
            {
                token.ThrowIfCancellationRequested();
                var key = Key(entry.Key ?? ""); var size = entry.Size;
                if (result.files.ContainsKey(key)) throw new InvalidDataException("包内资源路径重复：" + key);
                using var source = entry.OpenEntryStream();
                byte[]? data = null; long offset = 0;
                if (size <= 32 * MiB && size <= MemoryBudget - resident) { data = new byte[(int)size]; resident += size; }
                else
                {
                    var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "EasyEdzViewer", "Packages"));
                    var drive = new DriveInfo(Path.GetPathRoot(dir.FullName)!);
                    if (drive.AvailableFreeSpace < size + 512 * MiB) throw new IOException("临时磁盘空间不足（需预留 512 MiB）。");
                    result.spool ??= new FileStream(Path.Combine(dir.FullName, Guid.NewGuid()+".cache"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read | FileShare.Delete, 65536, FileOptions.DeleteOnClose);
                    offset = result.spool.Position;
                }
                for (long pos = 0; pos < size;)
                {
                    token.ThrowIfCancellationRequested();
                    int n = source.Read(data ?? buffer, data == null ? 0 : (int)pos, (int)Math.Min(buffer.Length,size-pos));
                    if (n == 0) throw new InvalidDataException("资源长度不足：" + key);
                    if (data == null) result.spool!.Write(buffer,0,n);
                    pos += n;
                }
                if (source.ReadByte() != -1) throw new InvalidDataException("资源长度超出声明：" + key);
                result.files.Add(key,(data,offset,size)); total += size;
                processed += size; index++;
                progress?.Report(new LoadProgress("正在解压", declared == 0 ? 1 : (double)processed / declared, $"{index} / {entries.Length} 个条目"));
            }
            result.spool?.Flush(); return result;
        }
        catch { result.Dispose(); throw; }
    }

    internal bool Contains(string key) => files.ContainsKey(Key(key));
    internal Stream? Open(string key) => !files.TryGetValue(Key(key),out var f) ? null : f.Data != null ? new MemoryStream(f.Data,false) : new Slice(spool!,f.Offset,f.Size);
    sealed class Slice(FileStream file,long start,long size) : Stream
    {
        long pos;
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => size;
        public override long Position { get => pos; set => Seek(value,SeekOrigin.Begin); }
        public override int Read(byte[] buffer,int offset,int count) => Read(buffer.AsSpan(offset,count));
        public override int Read(Span<byte> buffer) { int n = RandomAccess.Read(file.SafeFileHandle,buffer[..(int)Math.Min(buffer.Length,size-pos)],start+pos); pos+=n; return n; }
        public override long Seek(long offset,SeekOrigin origin) { long next=checked(offset+(origin switch {SeekOrigin.Begin=>0,SeekOrigin.Current=>pos,SeekOrigin.End=>size,_=>throw new ArgumentException()})); if(next<0||next>size) throw new IOException("超出资源范围。"); return pos=next; }
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer,int offset,int count) => throw new NotSupportedException();
    }
    internal XDocument Xml(string key)
    {
        using var stream = Open(key) ?? throw new InvalidDataException("缺少数据文件：" + key);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 8 * 1024 * 1024 });
        return XDocument.Load(reader);
    }
}
