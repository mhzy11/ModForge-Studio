using System.Text.RegularExpressions;

namespace ModForgeStudio;

public sealed class FlowVariable
{
    public string Name { get; set; } = "counter";
    public int Initial { get; set; }
    public bool Flag { get; set; }
    public bool PerPlayer { get; set; } = true;
    public override string ToString() => $"{Name}   ·   {(Flag ? "开关" : "整数")}   ·   {(PerPlayer ? "玩家" : "事件")}";
}

public sealed partial class ModProject
{
    public List<FlowVariable> Variables { get; set; } = [];
    public static ModProject Organizer() => new()
    {
        Id = "pocket_order",
        Name = "Pocket Order",
        Items = [],
        Variables = [new() { Name = "sorts" }],
        Behaviors = [
            new(){ Name="一键整理背包",Nodes=[
                new(){Id=1,Kind=NodeKind.KeyPressed,X=42,Y=55,Next=2},
                new(){Id=2,Kind=NodeKind.CanSort,X=282,Y=55,Next=3},
                new(){Id=3,Kind=NodeKind.Call,Target=1,Data=1,X=522,Y=55,Next=4},
                new(){Id=4,Kind=NodeKind.Add,Variable="sorts",Value=1,X=42,Y=264,Next=5},
                new(){Id=5,Kind=NodeKind.Message,Data=3,Text="整理完成 · 第 {sorts} 次 · 占用 {value} 格",X=282,Y=264}
            ]},
            new(){Name="整理背包",Input=Pin.Player,Output=Pin.Int,Nodes=[
                new(){Id=1,Kind=NodeKind.Function,Target=1,X=42,Y=55,Next=2},
                new(){Id=2,Kind=NodeKind.BagRead,Data=1,X=282,Y=55,Next=3},
                new(){Id=3,Kind=NodeKind.Each,Data=2,X=522,Y=55,Next=4,Otherwise=7},
                new(){Id=4,Kind=NodeKind.NonEmpty,Data=3,X=42,Y=255,Next=5},
                new(){Id=5,Kind=NodeKind.Stackable,Data=3,X=282,Y=255,Next=6},
                new(){Id=6,Kind=NodeKind.MergeOne,Data=3,X=522,Y=255},
                new(){Id=7,Kind=NodeKind.BagOrder,X=42,Y=455,Next=8},
                new(){Id=8,Kind=NodeKind.BagWrite,X=282,Y=455,Next=9},
                new(){Id=9,Kind=NodeKind.Return,Data=8,X=522,Y=455}
            ]}
        ]
    };
    public static bool IsVariableName(string? s) => s != null && Regex.IsMatch(s, @"\A[a-z][a-z0-9_]{0,23}\z") && s is not ("player" or "count");
    public Behavior? Function(int id) => Behaviors.FirstOrDefault(b => b.IsFunction && b.Entry.Target == id);
    public void ValidateSymbols(bool building, bool library = false)
    {
        if (Variables == null || Variables.Count > 32 || Variables.Any(v => v == null || !IsVariableName(v.Name) ||
            v.Initial is < -999999 or > 999999 || v.Flag && v.Initial is not (0 or 1)) ||
            Variables.Select(v => v.Name).Distinct().Count() != Variables.Count)
            throw new InvalidDataException("变量名称必须唯一且合法，开关初值为 0 或 1，最多 32 个变量。");
        var functions = Behaviors.Where(b => b.IsFunction).ToList();
        if (functions.Any(b => b.Entry.Target == 0) || functions.Select(b => b.Entry.Target).Distinct().Count() != functions.Count)
            throw new InvalidDataException("函数编号无效或重复。");
        if (!building) return;
        var enabled = Behaviors.Where(b => b.Enabled).ToArray();
        if (!library && Items.Count == 0 && !enabled.Any(b => !b.IsFunction)) throw new InvalidDataException("需要启用至少一个事件或添加一个物品。");
        if (enabled.Where(b => b.Entry.Kind == NodeKind.KeyPressed).GroupBy(b => b.Entry.Key).Any(g => g.Count() > 1))
            throw new InvalidDataException("多个事件使用了同一按键，请更换绑定。");
        var visiting = new HashSet<Behavior>();
        var costs = new Dictionary<Behavior, int>();
        int ValidateFlow(Behavior b)
        {
            if (costs.TryGetValue(b, out var known)) return known;
            if (!visiting.Add(b)) throw new InvalidDataException($"函数「{b.Name}」存在递归调用。");
            ValidatePins(b, library);
            int steps = b.Nodes.Count;
            foreach (var n in b.Nodes)
            {
                if (n.UsesVariable)
                {
                    var v = Variables.FirstOrDefault(v => v.Name == n.Variable) ?? throw new InvalidDataException($"「{b.Name}」节点 {n.Id} 需要选择变量。");
                    if (v.Flag && (n.Kind == NodeKind.Add || n.Kind != NodeKind.Flip && n.Value is not (0 or 1)) || !v.Flag && n.Kind == NodeKind.Flip)
                        throw new InvalidDataException($"节点 {n.Id} 与变量 {v.Name} 类型不匹配。");
                }
                if (n.Kind == NodeKind.Call)
                {
                    var f = Function(n.Target);
                    if (f == null || !f.Enabled) throw new InvalidDataException($"「{b.Name}」节点 {n.Id} 需要选择已启用的函数。");
                    steps += ValidateFlow(f);
                    if (steps > 2048) throw new InvalidDataException("函数展开超过 2048 个节点，请减少重复调用。");
                }
            }
            visiting.Remove(b); return costs[b] = steps;
        }
        foreach (var b in enabled) ValidateFlow(b);
        // Follow both outcomes through nested calls. A function can work on its caller's copy.
        var visits = new Dictionary<(Behavior, int, bool), HashSet<bool>>();
        HashSet<bool> BagStates(Behavior b, int? id, bool ready)
        {
            if (id == null) return [ready];
            var key = (b, id.Value, ready);
            if (visits.TryGetValue(key, out var states)) return states;
            var node = b.Nodes.Single(n => n.Id == id.Value);
            if (!ready && node.Kind is NodeKind.SlotItem or NodeKind.Swap or NodeKind.Each or NodeKind.BagMerge or NodeKind.BagOrder or NodeKind.BagWrite)
                throw new InvalidDataException($"「{b.Name}」节点 {node.Id} 需要先读取主背包。");
            HashSet<bool> outputs;
            if (node.Kind == NodeKind.Call)
            {
                var fn = Function(node.Target)!;
                outputs = BagStates(fn, fn.Entry.Id, ready);
            }
            else
            {
                if (node.Kind == NodeKind.BagRead) ready = true;
                if (node.Kind is NodeKind.BagWrite or NodeKind.SortBag) ready = false;
                outputs = [ready];
            }
            states = [];
            foreach (var output in outputs)
            {
                states.UnionWith(BagStates(b, node.Next, output));
                if (node.Condition) states.UnionWith(BagStates(b, node.Otherwise, output));
            }
            return visits[key] = states;
        }
        foreach (var b in enabled.Where(b => !b.IsFunction)) BagStates(b, b.Entry.Id, false);
    }
}
