using System.Text.Json.Serialization;

namespace ModForgeStudio;

[JsonConverter(typeof(JsonStringEnumConverter<NodeKind>))]
public enum NodeKind
{
    BlockBroken, Joined, Sneaking, Survival, Ore, Logs, Chain, Message, Experience,
    KeyPressed, Function, Call, SortBag, CanSort, HandEmpty, HasSpace, HealthBelow, Set, Add, Compare, Flip,
    BagRead, BagMerge, BagOrder, BagWrite, Each, Stackable, MergeOne, StackCount, Return, Number, Positive, NonEmpty,
    SlotIndex, NewList, Append, Size, GetAt, RandomInt, TagTest, Enchants, Level, SlotItem, Swap, Resource, IdEquals, PlayerTick, AsLiving, MainHand, OffHand, ItemOf, ItemId, Effect, ApplyEffect, EntityId, LastTarget, Method
}

public sealed class FlowNode
{
    public string MethodKey { get; set; } = "";
    public List<ArgumentLink> Arguments { get; set; } = [];
    [JsonIgnore] internal JavaMethod? Method => Kind == NodeKind.Method ? MethodCatalog.All.Get(MethodKey) : null;
    public int? Second { get; set; }
    public bool Hotbar { get; set; }
    public int? Data { get; set; }
    public int Id { get; set; }
    public NodeKind Kind { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int? Next { get; set; }
    public int? Otherwise { get; set; }
    public int Amount { get; set; } = 16;
    public bool Diagonal { get; set; }
    public int Key { get; set; } = 82;
    public int Target { get; set; }
    public string Variable { get; set; } = "";
    public int Value { get; set; }
    public int Comparison { get; set; }
    public static readonly string[] Operators = ["==", "!=", ">", ">=", "<", "<="];
    public bool Merge { get; set; } = true;
    public bool ByCount { get; set; }
    [JsonIgnore] public bool UsesVariable => Kind is NodeKind.Set or NodeKind.Add or NodeKind.Compare or NodeKind.Flip;
    public string Text { get; set; } = "你好，{player}！";

    public static string Label(NodeKind kind) => kind switch
    {
        NodeKind.Method => "Java 方法",
        NodeKind.BlockBroken => "方块破坏后",
        NodeKind.PlayerTick => "玩家刻",
        NodeKind.Joined => "玩家加入",
        NodeKind.Sneaking => "正在潜行",
        NodeKind.Survival => "生存模式",
        NodeKind.Ore => "属于矿石",
        NodeKind.Logs => "属于原木",
        NodeKind.Chain => "连锁采集",
        NodeKind.Message => "发送提示",
        NodeKind.Experience => "给予经验",
        NodeKind.KeyPressed => "按键按下",
        NodeKind.Function => "函数入口",
        NodeKind.Call => "调用函数",
        NodeKind.SortBag => "整理背包（旧版）",
        NodeKind.BagRead => "读取主背包",
        NodeKind.BagMerge => "合并同类堆叠",
        NodeKind.BagOrder => "排列物品",
        NodeKind.BagWrite => "写回主背包",
        NodeKind.CanSort => "可整理背包",
        NodeKind.Each => "遍历背包",
        NodeKind.Stackable => "可堆叠",
        NodeKind.NonEmpty => "非空物品",
        NodeKind.MergeOne => "补齐前方堆叠",
        NodeKind.StackCount => "读取物品数量",
        NodeKind.Number => "整数常量",
        NodeKind.Positive => "大于零",
        NodeKind.Return => "返回结果",
        NodeKind.HandEmpty => "主手为空",
        NodeKind.HasSpace => "背包有空位",
        NodeKind.HealthBelow => "生命值低于",
        NodeKind.Set => "设置变量",
        NodeKind.Add => "增减变量",
        NodeKind.Compare => "比较变量",
        NodeKind.Flip => "切换开关",
        _ => JavaNodes.Specs[kind].Label
    };
    [JsonIgnore] public bool Event => Kind is NodeKind.PlayerTick or NodeKind.BlockBroken or NodeKind.Joined or NodeKind.KeyPressed or NodeKind.Function;
    [JsonIgnore] public bool Condition => Method?.Result == "boolean" || Kind is NodeKind.IdEquals or NodeKind.TagTest or NodeKind.Swap or NodeKind.Each or NodeKind.Stackable or NodeKind.NonEmpty or NodeKind.Positive or NodeKind.Sneaking or NodeKind.Survival or NodeKind.Ore or NodeKind.Logs or NodeKind.CanSort or NodeKind.HandEmpty or NodeKind.HasSpace or NodeKind.HealthBelow or NodeKind.Compare;
    [JsonIgnore] public string Title => Method?.Name ?? Label(Kind);
    [JsonIgnore]
    public string Summary => Kind switch
    {
        NodeKind.Method => Method!.Owner.Split('.').Last() + " → " + Method.Result.Split('.').Last(),
        NodeKind.PlayerTick => $"每 {Amount} 刻",
        NodeKind.Each => "逐项 / 完成",
        NodeKind.Stackable => "检查堆叠规则",
        NodeKind.NonEmpty => "跳过空槽",
        NodeKind.StackCount => "物品堆 → 整数",
        NodeKind.Return => "传回调用节点",
        NodeKind.Positive => "整数 > 0",
        NodeKind.MergeOne => "同物品与组件",
        NodeKind.Number => Value.ToString(),
        NodeKind.Chain => $"{(Diagonal ? 26 : 6)} 邻域 · 上限 {Amount}",
        NodeKind.Experience => $"+ {Amount} 经验值",
        NodeKind.Message => Text,
        NodeKind.Ore => "原版矿石及 c:ores",
        NodeKind.Logs => "minecraft:logs",
        NodeKind.Sneaking => "检查玩家姿态",
        NodeKind.Survival => "检查游戏模式",
        NodeKind.KeyPressed => $"键盘   [ {(char)Key} ]",
        NodeKind.Function => "共享调用者的变量",
        NodeKind.Call => "选择目标函数",
        NodeKind.BagRead => Hotbar ? "复制第 0–35 号槽" : "复制第 9–35 号槽",
        NodeKind.BagMerge => "匹配物品与组件",
        NodeKind.BagOrder => ByCount ? "数量降序" : "物品 ID 升序",
        NodeKind.BagWrite => "检查并同步原范围",
        NodeKind.SortBag => (ByCount ? "数量优先" : "物品 ID") + (Merge ? " · 合并堆叠" : " · 保留堆叠"),
        NodeKind.CanSort => "空光标 · 无外部容器",
        NodeKind.HandEmpty => "主手物品栏",
        NodeKind.HasSpace => "检查 27 格主背包",
        NodeKind.HealthBelow => $"生命值 < {Amount}",
        NodeKind.Set => $"{Variable} = {Value}",
        NodeKind.Add => $"{Variable} += {Value}",
        NodeKind.Flip => $"! {Variable}",
        NodeKind.Compare => $"{Variable} {Operators[Comparison]} {Value}",
        _ => JavaNodes.Specs.TryGetValue(Kind, out var spec) ? (spec.DefaultId == null ? spec.Java : Text) : "服务端事件"
    };
}

public sealed class Behavior
{
    public Pin Input { get; set; }
    public Pin Output { get; set; }
    public string Name { get; set; } = "连锁采集";
    public bool Enabled { get; set; } = true;
    public List<FlowNode> Nodes { get; set; } = [];
    [JsonIgnore] public FlowNode Entry => Nodes.Single(n => n.Event);
    [JsonIgnore] public bool IsFunction => Entry.Kind == NodeKind.Function;
    [JsonIgnore] public string Detail => (Enabled ? "" : "已停用 · ") + (IsFunction ? "ƒ  自定义函数" : Entry.Title + (Entry.Kind == NodeKind.KeyPressed ? " · " + (char)Entry.Key : ""));
    public static Behavior Vein() => new()
    {
        Nodes = [
        new(){Id=1, Kind=NodeKind.BlockBroken, X=42,Y=55,Next=2},
        new(){Id=2, Kind=NodeKind.Sneaking, X=282,Y=55,Next=3},
        new(){Id=3, Kind=NodeKind.Ore, X=522,Y=55,Next=4},
        new(){Id=4, Kind=NodeKind.Chain, X=42,Y=264,Next=5},
        new(){Id=5, Kind=NodeKind.Message, X=282,Y=264,Text="额外采集 {count} 块"}
    ]
    };
    public static Behavior Welcome() => new()
    {
        Name = "入服欢迎",
        Nodes = [
        new(){Id=1,Kind=NodeKind.Joined,X=50,Y=75,Next=2},
        new(){Id=2,Kind=NodeKind.Message,X=310,Y=75}
    ]
    };

    public void Check(bool building = false)
    {
        if (Input == Pin.Java || Output == Pin.Java || !Enum.IsDefined(Input) || !Enum.IsDefined(Output) || !ModProject.ValidName(Name) || Nodes == null || Nodes.Count is < 1 or > 64 ||
            Nodes.Any(n => n == null || !Enum.IsDefined(n.Kind) || n.Id is < 1 or > 100000 || n.X is < 0 or > 4000 || n.Y is < 0 or > 2600) ||
            Nodes.Select(n => n.Id).Distinct().Count() != Nodes.Count || Nodes.Count(n => n.Event) != 1)
            throw new InvalidDataException("行为需有名称、一个事件入口和最多 64 个不同节点。");
        var lookup = Nodes.ToDictionary(n => n.Id);
        foreach (var n in Nodes)
        {
            if (n.MethodKey == null || n.Arguments == null || n.Arguments.Any(a => a == null || a.Value == null || a.Value.Length > 512) ||
                n.Arguments.Count != (n.Method?.Inputs.Length ?? 0) || n.Kind != NodeKind.Method && n.MethodKey != "")
                throw new InvalidDataException("Java 签名或参数数量无效。");
            if (n.Amount is < 1 or > 64 || string.IsNullOrWhiteSpace(n.Text) || n.Text.Length > 120 || n.Text.Any(char.IsControl))
                throw new InvalidDataException("数值须为 1–64，提示文字须为 1–120 个字符。");
            if (n.Otherwise != null && !n.Condition) throw new InvalidDataException("只有条件节点可以连接否分支。");
            if (Entry.Kind != NodeKind.BlockBroken && n.Kind is NodeKind.Ore or NodeKind.Logs or NodeKind.Chain)
                throw new InvalidDataException("只有方块破坏事件提供方块信息。");
            if (n.Key is < 65 or > 90 || n.Comparison is < 0 or > 5 || n.Value is < -999999 or > 999999 || n.Variable == null || n.Target is < 0 or > 100000)
                throw new InvalidDataException("按键、变量或函数参数无效。");
        }
        var done = new HashSet<int>();
        var visiting = new HashSet<int>();
        void Visit(int? id)
        {
            if (id == null || done.Contains(id.Value)) return;
            if (!lookup.TryGetValue(id.Value, out var node)) throw new InvalidDataException("连线指向不存在的节点。");
            if (!visiting.Add(node.Id)) throw new InvalidDataException("蓝图不允许循环连线。");
            Visit(node.Next);
            Visit(node.Otherwise);
            visiting.Remove(node.Id);
            done.Add(node.Id);
        }
        Visit(Entry.Id);
        if (building && Enabled && (done.Count != Nodes.Count || !Nodes.Any(n => !n.Event && !n.Condition)))
            throw new InvalidDataException($"「{Name}」需要连接所有节点，且至少包含一个动作。");
        foreach (var n in Nodes)
        {
            if (n.Next == Entry.Id || n.Otherwise == Entry.Id) throw new InvalidDataException("不能连接到事件入口。");
            Visit(n.Id);
        }
    }
    public void Connect(FlowNode source, bool no, int? target)
    {
        int? before = no ? source.Otherwise : source.Next;
        void Set(int? value) { if (no) source.Otherwise = value; else source.Next = value; }
        Set(target);
        try { Check(); }
        catch { Set(before); throw; }
    }
    public void Remove(FlowNode node)
    {
        if (node.Event) throw new InvalidOperationException("事件入口不能删除。");
        Nodes.Remove(node);
        foreach (var n in Nodes)
        {
            if (n.Second == node.Id) n.Second = null;
            foreach (var arg in n.Arguments) if (arg.Source == node.Id) arg.Source = null;
            if (n.Data == node.Id) n.Data = null;
            if (n.Next == node.Id) n.Next = null;
            if (n.Otherwise == node.Id) n.Otherwise = null;
        }
    }
}
