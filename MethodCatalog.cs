using System.Globalization;
using System.IO.Compression;
using System.Text;


namespace ModForgeStudio;

public sealed class ArgumentLink
{
    public int? Source { get; set; }
    public string Value { get; set; } = "";
}

internal record MethodPort(string Name, string Type, bool Receiver = false)
{
    public string Label => Name + " · " + Type.Split('.').Last();
    public string? Default => Receiver ? null : Type switch
    {
        "boolean" => "false",
        "byte" or "short" or "int" or "long" or "float" or "double" => "0",
        "java.lang.String" => "",
        "char" => " ",
        _ => null
    };
    public string Constant(string value)
    {
        var c = CultureInfo.InvariantCulture;
        var integer = NumberStyles.Integer;
        if (Default != null) switch (Type)
            {
                case "boolean" when bool.TryParse(value, out var v): return v ? "true" : "false";
                case "byte" when sbyte.TryParse(value, integer, c, out var b): return "(byte)" + b.ToString(c);
                case "short" when short.TryParse(value, integer, c, out var s): return "(short)" + s.ToString(c);
                case "int" when int.TryParse(value, integer, c, out var i): return i.ToString(c);
                case "long" when long.TryParse(value, integer, c, out var l): return l.ToString(c) + "L";
                case "float" when float.TryParse(value, NumberStyles.Float, c, out var f) && float.IsFinite(f): return f.ToString("R", c) + "F";
                case "double" when double.TryParse(value, NumberStyles.Float, c, out var d) && double.IsFinite(d): return d.ToString("R", c) + "D";
                case "char" when value.Length == 1: return "(char)" + (int)value[0];
                case "java.lang.String": return "new String(Base64.getDecoder().decode(\"" + Convert.ToBase64String(Encoding.UTF8.GetBytes(value)) + "\"),StandardCharsets.UTF_8)";
            }
        throw new InvalidDataException(Default == null ? $"请连接 {Label}" : $"{Label} 的常量格式或范围无效。");
    }
}

internal record JavaMethod(string Key, string Owner, string Name, string Result, MethodPort[] Inputs, bool Static)
{
    public string Short => Owner.Split('.').Last() + "." + Name;
    public string Preview => string.Join("\n", Inputs.Select(p => "← " + p.Label).Append(Result == "void" ? "仅执行" : "→ " + Result));
    public FlowNode Create() => new() { Kind = NodeKind.Method, MethodKey = Key, Arguments = Inputs.Select(p => new ArgumentLink { Value = p.Default ?? "" }).ToList() };

    // Resolve all Java identifiers from the bundled index. Project files only supply links and typed values.
    public string Emit(FlowNode node, Func<int, string> data, string output, int yes, int no)
    {
        string Arg(int i)
        {
            var link = node.Arguments[i];
            return link.Source is int id ? "((" + Inputs[i].Type.Replace('$', '.') + ")" + data(id) + ")" : Inputs[i].Constant(link.Value);
        }
        string receiver = Static ? Owner.Replace('$', '.') : Arg(0);
        int skip = Static ? 0 : 1;
        var call = receiver + "." + Name + "(" + string.Join(", ", Enumerable.Range(skip, Inputs.Length - skip).Select(Arg)) + ")";
        if (Result == "void") return $"{{ {call}; step={yes}; }}";
        var advance = Result == "boolean" ? $"step=(Boolean){output}?{yes}:{no};" : $"if({output}==null)ctx.stopped=true; step={yes};";
        return $"{{ {output}={call}; {advance} }}";
    }
}

internal sealed class MethodCatalog
{
    static readonly Lazy<MethodCatalog> catalog = new(() => new());
    public static MethodCatalog All => catalog.Value;
    readonly Dictionary<string, JavaMethod> methods = new();
    readonly Dictionary<string, HashSet<string>> parents = new();
    readonly Dictionary<string, HashSet<string>> platforms = new();
    static readonly Dictionary<Pin, string> types = new()
    {
        [Pin.Player] = "net.minecraft.server.level.ServerPlayer",
        [Pin.Stack] = "net.minecraft.world.item.ItemStack",
        [Pin.Living] = "net.minecraft.world.entity.LivingEntity",
        [Pin.Int] = "int",
        [Pin.Item] = "net.minecraft.world.item.Item",
        [Pin.Resource] = "net.minecraft.resources.ResourceLocation",
        [Pin.Enchantments] = "net.minecraft.world.item.enchantment.ItemEnchantments",
        [Pin.Effect] = "net.minecraft.world.effect.MobEffectInstance",
        [Pin.IntList] = "java.util.ArrayList",
        [Pin.Bag] = "java.util.List"
    };
    public static Pin Output(string result)
    {
        if (result == "void") return Pin.None;
        foreach (var (pin, type) in types)
            if (pin is not (Pin.IntList or Pin.Bag) && type == result) return pin;
        return Pin.Java;
    }
    public static string Key(string[] row) => row[1] + "#" + row[3] + row[7];
    public static bool IsType(string kind) => kind is "类" or "接口" or "枚举" or "记录" or "注解";
    static bool Eligible(string[] r) => r[2] == "方法" && r[4].StartsWith("public") && !r[4].Contains("synthetic") && !r[4].Contains("bridge")
        && r[9] == "" && !r[1].StartsWith("net.minecraft.client.") && !r[1].StartsWith("com.mojang.blaze3d.")
        && !r[7].Contains("Lnet/minecraft/client/") && !r[7].Contains("Lcom/mojang/blaze3d/")
        && !r[1].Contains('$') && !r[3].Contains('$') && r[8] == "";
    MethodCatalog()
    {
        using var stream = typeof(MethodCatalog).Assembly.GetManifestResourceStream("JavaIndex")!;
        using var reader = new StreamReader(new GZipStream(stream, CompressionMode.Decompress));
        var accessible = new HashSet<(string, string)>();
        while (reader.ReadLine() is string line)
        {
            var r = line.Split('\t');
            if (IsType(r[2]))
            {
                if (r[4].StartsWith("public")) accessible.Add((r[0], r[1]));
                if (!parents.TryGetValue(r[1], out var bases)) parents[r[1]] = bases = [];
                if (r[6] != "") bases.Add(r[6]);
                bases.UnionWith(r[9].Split(", ", StringSplitOptions.RemoveEmptyEntries));
            }
            if (!Eligible(r) || !accessible.Contains((r[0], r[1]))) continue;
            var key = Key(r);
            if (!methods.ContainsKey(key))
            {
                bool isStatic = r[4].Contains("static");
                var inputs = new List<MethodPort>();
                if (!isStatic) inputs.Add(new("对象", r[1], true));
                foreach (var parameter in r[5].Split(", ", StringSplitOptions.RemoveEmptyEntries))
                {
                    var parts = parameter.Split(' ');
                    inputs.Add(new(parts[1], parts[0]));
                }
                methods[key] = new(key, r[1], r[3], r[6], inputs.ToArray(), isStatic);
                platforms[key] = [];
            }
            platforms[key].Add(r[0].Split(' ')[0]);
        }
    }
    public JavaMethod Get(string key) => methods.TryGetValue(key, out var m) ? m : throw new InvalidDataException("索引中没有可生成的 Java 方法：" + key);
    public bool Supports(string key, Loader loader) => platforms.TryGetValue(key, out var sources) && (loader == Loader.NeoForge ? sources.Contains("NeoForge") : sources.Contains("Vanilla") || sources.Contains("Fabric"));
    public bool Matches(string key, string source) => platforms.TryGetValue(key, out var names) && names.Contains(source.Split(' ')[0]);
    public bool Accepts(ModProject project, Behavior flow, FlowNode source, string expected)
    {
        string? type = source.Method?.Result ?? types.GetValueOrDefault(project.Out(flow, source));
        if (type is null or "void") return false;
        if (type == expected) return true;
        var visited = new HashSet<string>();
        bool Reaches(string current) => current == expected || visited.Add(current) && parents.TryGetValue(current, out var next) && next.Any(Reaches);
        return Reaches(type);
    }
}

public sealed partial class ModProject
{
    public static ModProject MethodDemo()
    {
        FlowNode Call(int id, string key, int from, int? next, int? no = null)
        {
            var n = MethodCatalog.All.Get(key).Create();
            n.Id = id; n.Next = next; n.Otherwise = no; n.Arguments[0].Source = from;
            return n;
        }
        var clamp = Call(5, "net.minecraft.util.Mth#clamp(III)I", 4, 6);
        clamp.Arguments[2].Value = "64";
        var literal = MethodCatalog.All.Get("net.minecraft.network.chat.Component#literal(Ljava/lang/String;)Lnet/minecraft/network/chat/MutableComponent;").Create();
        literal.Id = 8; literal.Next = 9; literal.Arguments[0].Value = "快捷栏第一格为空";
        var display = Call(9, "net.minecraft.world.entity.player.Player#displayClientMessage(Lnet/minecraft/network/chat/Component;Z)V", 1, null);
        display.Arguments[1].Source = 8; display.Arguments[2].Value = "true";
        var graph = new Behavior
        {
            Name = "读取快捷栏物品数量",
            Nodes = [
            new(){Id=1,Kind=NodeKind.KeyPressed,Next=2},
            Call(2,"net.minecraft.world.entity.player.Player#getInventory()Lnet/minecraft/world/entity/player/Inventory;",1,3),
            Call(3,"net.minecraft.world.entity.player.Inventory#getItem(I)Lnet/minecraft/world/item/ItemStack;",2,7),
            Call(4,"net.minecraft.world.item.ItemStack#getCount()I",3,5),
            clamp,new(){Id=6,Kind=NodeKind.Message,Data=5,Text="快捷栏第一格 · {value} 件（上限 64）"},
            Call(7,"net.minecraft.world.item.ItemStack#isEmpty()Z",3,8,4),literal,display
        ]
        };
        foreach (var n in graph.Nodes) { n.X = 48 + ((n.Id - 1) % 3) * 254; n.Y = 52 + (n.Id < 4 ? 0 : n.Id < 7 ? 2 : 1) * 256; }
        return new() { Id = "method_demo", Name = "Method Demo", Items = [], Behaviors = [graph] };
    }
}
