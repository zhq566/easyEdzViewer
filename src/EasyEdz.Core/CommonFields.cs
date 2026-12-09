namespace EasyEdz.Core;

public sealed partial record Part
{
    public string LengthUnit { get; init; } = "";
    string Value(string key) => Fields.FirstOrDefault(f=>f.Group=="部件" && f.Name==key)?.Value ?? "";
    public string Manufacturer => Value("P_ARTICLE_MANUFACTURER");
    public string[] Category => new[]{"PRODUCTTOPGROUP","PRODUCTGROUP","PRODUCTSUBGROUP"}.Select(k=>Value("P_ARTICLE_"+k)).Select(v=>v.Length==0?"未分类":v).ToArray();
    static readonly System.Text.RegularExpressions.Regex languageTag = new(@"(?:^|;)\s*(?<lang>[a-zA-Z]{2}[_-][a-zA-Z]{2}|\?\?_\?\?)@", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    static string DisplayValue(string raw)
    {
        var tags=languageTag.Matches(raw);
        if(tags.Count==0 || tags[0].Index!=0 || raw.TrimStart().StartsWith(';')) return raw;
        string best=""; int priority=int.MaxValue;
        for(int i=0;i<tags.Count;i++) {
            var tag=tags[i]; int start=tag.Index+tag.Length;
            string text=raw[start..(i+1<tags.Count?tags[i+1].Index:raw.Length)].Trim().TrimEnd(';').TrimEnd();
            if(text.Length==0) continue;
            var lang=tag.Groups["lang"].Value.Replace('-','_').ToLowerInvariant();
            int rank=lang=="zh_cn"?0:lang.StartsWith("zh_")?1:lang=="??_??"?2:3;
            if(rank<priority) { best=text; priority=rank; }
        }
        return best.Length==0?"未提供":best;
    }
    public IEnumerable<Field> CommonFields()
    {
        (string group,string label,string key)[] definitions = [
            ("标识","类型编号","P_ARTICLE_TYPENR"),("标识","部件描述","P_ARTICLE_DESCR1"),("标识","制造商","P_ARTICLE_MANUFACTURER"),
            ("尺寸","宽","P_ARTICLE_WIDTH"),("尺寸","高","P_ARTICLE_HEIGHT"),("尺寸","深","P_ARTICLE_DEPTH"),
            ("分类","产品大组","P_ARTICLE_PRODUCTTOPGROUP"),("分类","产品组","P_ARTICLE_PRODUCTGROUP"),("分类","子组","P_ARTICLE_PRODUCTSUBGROUP"),
            ("连接","连接点样式","P_ARTICLE_CONNECTIONPOINTPATTERN"),("资源","图形宏","P_ARTICLE_GRAPHICSMACRO"),("资源","原理图宏","P_ARTICLE_GROUPSYMBOLMACRO"),("资源","图片文件","P_ARTICLE_PICTUREFILE"),
            ("记录","创建者 / 时间","P_PART_CREATE"),("记录","修订者 / 时间","P_PART_LASTCHANGE")];
        foreach(var (group,label,key) in definitions) {
            var values=Fields.Where(f=>f.Name==key && f.Value.Length!=0).ToArray();
            if(values.Length==0) { yield return new(group,label,"未提供"); continue; }
            foreach(var f in values) { var v=DisplayValue(f.Value); if(group=="分类") v=CategoryNames.Display(key=="P_ARTICLE_PRODUCTTOPGROUP"?0:key=="P_ARTICLE_PRODUCTGROUP"?1:2,v); if(group=="尺寸" && LengthUnit.Length>0)v+=" "+LengthUnit; yield return new(group,label+(f.Group=="部件"?"":"（"+f.Group+"）"),v); }
        }
    }
}
