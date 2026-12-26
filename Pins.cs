namespace ModForgeStudio;

public enum Pin { None, Player, Bag, Stack, Int, IntList, Enchantments, Resource, Living, Item, Effect, Java }

public sealed partial class ModProject
{
    public static string TypeLabel(Pin pin) => pin switch
    {
        Pin.Java => "Java",
        Pin.Living => "活体实体",
        Pin.Resource => "资源 ID",
        Pin.Item => "物品",
        Pin.Effect => "效果实例",
        Pin.IntList => "整数列表",
        Pin.Enchantments => "附魔集合",
        Pin.Player => "玩家",
        Pin.Bag => "背包",
        Pin.Stack => "物品堆",
        Pin.Int => "整数",
        _ => "无"
    };

    public Pin In(Behavior b, FlowNode n) => n.Kind switch
    {
        _ when JavaNodes.Specs.TryGetValue(n.Kind, out var api) => api.A,
        NodeKind.Call => Function(n.Target)?.Input ?? Pin.None,
        NodeKind.Return => b.Output,
        NodeKind.BagRead => Pin.Player,
        NodeKind.Each => Pin.Bag,
        NodeKind.NonEmpty or NodeKind.Stackable or NodeKind.MergeOne or NodeKind.StackCount => Pin.Stack,
        NodeKind.Positive or NodeKind.Message or NodeKind.Set or NodeKind.Add => Pin.Int,
        _ => Pin.None
    };

    public Pin Out(Behavior b, FlowNode n) => n.Kind switch
    {
        _ when JavaNodes.Specs.TryGetValue(n.Kind, out var api) => api.Result,
        NodeKind.Method => MethodCatalog.Output(n.Method!.Result),
        NodeKind.Function => b.Input,
        NodeKind.Call => Function(n.Target)?.Output ?? Pin.None,
        NodeKind.BagRead => Pin.Bag,
        NodeKind.Each => Pin.Stack,
        NodeKind.StackCount or NodeKind.Number or NodeKind.BagWrite or NodeKind.MergeOne => Pin.Int,
        _ => n.Event ? Pin.Player : Pin.None
    };

    void ValidatePins(Behavior b, bool library)
    {
        var nodes = b.Nodes.ToDictionary(n => n.Id);
        InvalidDataException Error(FlowNode n, string msg) => new($"「{b.Name}」#{n.Id} {msg}");
        // An input must have been produced on every incoming execution path.
        var seen = new Dictionary<int, HashSet<int>>();
        var scopes = new Dictionary<int, int>();
        void Walk(int? id, HashSet<int> available, int loop)
        {
            if (id == null)
            {
                if (loop == 0 && b.IsFunction && b.Output != Pin.None) throw Error(b.Entry, "所有退出路径都需要返回结果。");
                return;
            }
            var n = nodes[id.Value];
            if (scopes.TryGetValue(n.Id, out int old) && old != loop) throw Error(n, "循环体与完成路径不能交叉。");
            scopes[n.Id] = loop;
            if (seen.TryGetValue(n.Id, out var known))
            {
                if (known.IsSubsetOf(available)) return;
                available.IntersectWith(known);
            }
            seen[n.Id] = new(available);
            if (n.Method is JavaMethod method)
            {
                if (!library && !MethodCatalog.All.Supports(method.Key, Loader)) throw Error(n, $"{Loader} 缺少 {method.Short}。");
                for (int i = 0; i < method.Inputs.Length; i++)
                {
                    var link = n.Arguments[i]; var arg = method.Inputs[i];
                    if (link.Source is int src)
                    {
                        if (!available.Contains(src) || !MethodCatalog.All.Accepts(this, b, nodes[src], arg.Type))
                            throw Error(n, arg.Label + " 的来源类型不符或未执行。");
                    }
                    else
                    {
                        try { arg.Constant(link.Value); } catch (InvalidDataException e) { throw Error(n, e.Message); }
                    }
                }
            }
            var spec = JavaNodes.Specs.GetValueOrDefault(n.Kind);
            if (spec?.DefaultId != null && !JavaNodes.Resource(n.Text)) throw Error(n, "请填写合法的命名空间和资源 ID。");
            if (spec?.B is Pin second && second != Pin.None)
            {
                if (n.Second is not int other || !available.Contains(other) || Out(b, nodes[other]) != second)
                    throw Error(n, "第二输入需要已执行的" + TypeLabel(second) + "。");
            }
            else if (n.Second != null) throw Error(n, "此节点没有第二个输入。");
            if (n.Kind == NodeKind.SlotIndex && loop == 0) throw Error(n, "当前槽号只能用于遍历体内。");
            Pin type = In(b, n);
            if (n.Data is int source)
            {
                if (type == Pin.None || !available.Contains(source) || Out(b, nodes[source]) != type)
                    throw Error(n, "数据类型不符或来源在此路径不可用。");
                if (n.Kind is NodeKind.Set or NodeKind.Add && Variables.Any(v => v.Name == n.Variable && v.Flag))
                    throw Error(n, "整数不能写入开关。");
            }
            else if (type != Pin.None && n.Kind is not (NodeKind.Message or NodeKind.BagRead or NodeKind.Add or NodeKind.Set))
                throw Error(n, "请连接" + TypeLabel(type) + "输入。");
            if (n.Kind == NodeKind.Return)
            {
                if (!b.IsFunction || type == Pin.None || n.Next != null || loop != 0) throw Error(n, "返回节点必须在有输出的函数末尾。");
                return;
            }
            if (n.Kind == NodeKind.Each)
            {
                if (loop != 0 || n.Next == null) throw Error(n, "请连接逐项分支，暂不支持嵌套遍历。");
                Walk(n.Next, new(available) { n.Id }, n.Id);
                Walk(n.Otherwise, available, 0);
                return;
            }
            if (loop != 0 && n.Kind is NodeKind.BagRead or NodeKind.BagOrder or NodeKind.BagMerge or NodeKind.BagWrite or NodeKind.SortBag)
                throw Error(n, "请在遍历之外处理整个背包。");
            available.Add(n.Id);
            if (n.Condition) Walk(n.Otherwise, new(available), loop);
            Walk(n.Next, available, loop);
        }
        Walk(b.Entry.Id, [], 0);
    }
}
