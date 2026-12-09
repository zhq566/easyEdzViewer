using System.Text.Json;
namespace EasyEdz.Core;

public static class CategoryNames
{
    private static readonly Dictionary<string,string>[] Levels = Load();
    private static Dictionary<string,string>[] Load()
    {
        using var stream = typeof(CategoryNames).Assembly.GetManifestResourceStream("EasyEdz.Eplan29Categories") ?? throw new InvalidDataException("缺少分类表");
        return JsonSerializer.Deserialize<Dictionary<string,string>[]>(stream)!;
    }
    public static string Display(int level,string value)
    {
        if (value is "" or "未分类") return "未分类";
        if (!Levels[level].TryGetValue(value,out var id)) return $"未知分类（{value}）";
        var label=id switch {"Electric"=>"电气", "Fluid"=>"流体", "Mechanic"=>"机械", "Process"=>"过程工程", "Undefined"=>"未定义", "Invalid" or "Invaild"=>"无效", "Common"=>"通用", "Several"=>"多种", "ElectricalRelay"=>"继电器", "ElectricalCableConnection"=>"电缆连接", "ElectricalTerminal"=>"端子", "ElectricalPlug"=>"插头", "ElectricalMotor"=>"电动机", "ElectricalSwitch"=>"开关", "ElectricalTransformer"=>"变压器", "ElectricalContactor"=>"接触器", _=>id};
        return $"{label}（{value}）";
    }
}
