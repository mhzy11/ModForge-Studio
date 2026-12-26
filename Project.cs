global using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;

namespace ModForgeStudio;

[JsonConverter(typeof(JsonStringEnumConverter<Loader>))]
public enum Loader { Fabric, NeoForge }

public sealed class ModItem
{
    public string Name { get; set; } = "烈焰之剑";
    public string Id { get; set; } = "ember_blade";
    public bool Sword { get; set; } = true;
    public int Damage { get; set; } = 12;
    public int Durability { get; set; } = 1200;
    public int Burn { get; set; } = 4;
    public int Stack { get; set; } = 64;
    public byte[]? Png { get; set; }
    public int Palette { get; set; }
    [JsonIgnore] public BitmapSource Image => Textures.Get(this);
    [JsonIgnore] public string Kind => Sword ? "武器" : "材料";
}

public sealed partial class ModProject
{
    public int Format { get; set; } = 7;
    public List<Behavior> Behaviors { get; set; } = [];
    public static ModProject Mining() => new() { Name = "Vein Harvest", Id = "vein_harvest", Items = [], Behaviors = [Behavior.Vein()] };
    public string Name { get; set; } = "Ember Forge";
    public string Id { get; set; } = "ember_forge";
    public Loader Loader { get; set; }
    public List<ModItem> Items { get; set; } = [
        new(),
        new() { Name="霜晶", Id="frost_crystal", Sword=false, Palette=1 },
        new() { Name="星辉之剑", Id="star_blade", Palette=2, Damage=9, Burn=0 },
        new() { Name="翡翠原石", Id="jade_shard", Sword=false, Palette=3 }
    ];
    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    public static bool ValidId(string? id) => id != null && Regex.IsMatch(id, @"\A[a-z][a-z0-9_]{1,47}\z")
        && !Regex.IsMatch(id, @"\A(?:con|prn|aux|nul|com\d|lpt\d)\z");
    public static bool ValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Length <= 64 && !name.Any(char.IsControl);
    public void Validate()
    {
        if (Format is not (1 or 2 or 3 or 4 or 5 or 6 or 7) || !Enum.IsDefined(Loader)) throw new InvalidDataException("无法识别项目版本或加载器。");
        if (!ValidName(Name) || !ValidId(Id) || Id is "minecraft" or "fabric" or "fabricloader" or "neoforge" or "forge" or "java")
            throw new InvalidDataException("请检查项目名称和模组 ID。ID 需用小写字母开头，仅含小写字母、数字和下划线，长度为 2–48，不能使用保留名。");
        if (Items == null || Behaviors == null || Items.Count > 512 || Behaviors.Count > 32 || Items.Count + Behaviors.Count == 0)
            throw new InvalidDataException("至少保留一个资源或行为，最多 512 个资源和 32 个行为。");
        foreach (var behavior in Behaviors)
            (behavior ?? throw new InvalidDataException("无效行为。")).Check();
        ValidateSymbols(false);
        var ids = new HashSet<string>();
        foreach (var item in Items)
        {
            if (item == null || !ValidName(item.Name) || !ValidId(item.Id) || !ids.Add(item.Id))
                throw new InvalidDataException("请检查物品名称与 ID。ID 必须唯一，使用小写字母开头，仅含小写字母、数字和下划线，长度 2–48。");
            if (item.Damage is < 1 or > 1000 || item.Durability is < 1 or > 100000 || item.Burn is < 0 or > 600 ||
                item.Stack is < 1 or > 64 || item.Palette is < 0 or > 3)
                throw new InvalidDataException("属性超出范围。伤害 1–1000，耐久 1–100000，燃烧 0–600，堆叠 1–64。");
            if (item.Png != null) Textures.Decode(item.Png);
        }
    }

    public static ModProject Read(string file)
    {
        if (new FileInfo(file).Length > 32_000_000) throw new InvalidDataException("项目文件过大。");
        var p = JsonSerializer.Deserialize<ModProject>(File.ReadAllBytes(file)) ?? throw new InvalidDataException("空项目");
        p.Validate();
        p.Format = 7;
        return p;
    }
    public void Save(string file)
    {
        Validate();
        var bytes = JsonSerializer.SerializeToUtf8Bytes(this, Json);
        if (bytes.Length > 32_000_000) throw new InvalidDataException("项目文件过大。");
        var tmp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllBytes(tmp, bytes);
        File.Move(tmp, file, true);
    }
}
