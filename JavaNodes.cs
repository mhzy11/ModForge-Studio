using System.Text.RegularExpressions;
namespace ModForgeStudio;

internal record JavaNode(string Label, string Java, string Help, Pin A = Pin.None, Pin B = Pin.None, Pin Result = Pin.None, string? DefaultId = null);
internal static class JavaNodes
{
    public static bool Resource(string s) => s.Length <= 120 && Regex.IsMatch(s, @"\A[a-z0-9_.-]+:[a-z0-9_./-]+\z");
    public static readonly Dictionary<NodeKind, JavaNode> Specs = new()
    {
        [NodeKind.Resource] = new("资源 ID", "ResourceLocation.parse", "输入任意合法 ID 或搜索项目和原版目录。", Result: Pin.Resource, DefaultId: "minecraft:stone"),
        [NodeKind.IdEquals] = new("ID 相等", "ResourceLocation.equals", "比较两个资源 ID。", Pin.Resource, Pin.Resource),
        [NodeKind.AsLiving] = new("玩家转活体", "ServerPlayer → LivingEntity", "将玩家作为活体实体传递。", Pin.Player, Result: Pin.Living),
        [NodeKind.LastTarget] = new("上次击中对象", "LivingEntity.getLastHurtMob()", "返回上次击中的活体。如果没有记录则停止。", Pin.Living, Result: Pin.Living),
        [NodeKind.MainHand] = new("主手物品堆", "LivingEntity.getMainHandItem()", "从实体读取主手。", Pin.Living, Result: Pin.Stack),
        [NodeKind.OffHand] = new("副手物品堆", "LivingEntity.getOffhandItem()", "从实体读取副手。", Pin.Living, Result: Pin.Stack),
        [NodeKind.ItemOf] = new("取得物品", "ItemStack.getItem()", "从堆叠取得物品类型。", Pin.Stack, Result: Pin.Item),
        [NodeKind.ItemId] = new("物品注册 ID", "Registry.getKey(Item)", "返回物品注册 ID。", Pin.Item, Result: Pin.Resource),
        [NodeKind.EntityId] = new("实体类型 ID", "Entity.getType() → Registry.getKey", "返回活体类型的注册 ID。", Pin.Living, Result: Pin.Resource),
        [NodeKind.Effect] = new("创建效果实例", "new MobEffectInstance", "A 效果 ID · B 持续刻数，1 到 72000。", Pin.Resource, Pin.Int, Pin.Effect),
        [NodeKind.ApplyEffect] = new("施加效果", "LivingEntity.addEffect", "A 目标实体 · B 效果实例。", Pin.Living, Pin.Effect),
        [NodeKind.NewList] = new("新建整数列表", "new ArrayList<Integer>()", "每次执行创建一个独立的空列表。", Result: Pin.IntList),
        [NodeKind.SlotIndex] = new("当前槽号", "cursor - 1 + offset", "当前循环的槽号，含背包起始偏移。", Result: Pin.Int),
        [NodeKind.Append] = new("追加整数", "List.add(value)", "A 列表 · B 要追加的值。原列表会改变。", Pin.IntList, Pin.Int),
        [NodeKind.Size] = new("列表长度", "List.size()", "返回元素个数。", Pin.IntList, Result: Pin.Int),
        [NodeKind.GetAt] = new("按索引取值", "List.get(index)", "A 列表 · B 从零开始的索引。越界会中止事件。", Pin.IntList, Pin.Int, Pin.Int),
        [NodeKind.RandomInt] = new("随机整数", "RandomSource.nextInt(bound)", "输入正上限，返回从 0 到上限减一的随机数。非正上限会中止事件。", Pin.Int, Result: Pin.Int),
        [NodeKind.TagTest] = new("属于物品标签", "ItemStack.is(TagKey)", "A 物品堆 · B 物品标签的资源 ID。", Pin.Stack, Pin.Resource),
        [NodeKind.Enchants] = new("读取附魔", "ItemStack.getEnchantments()", "读取正在生效的附魔，不包含附魔书储存的附魔。", Pin.Stack, Result: Pin.Enchantments),
        [NodeKind.Level] = new("查询附魔等级", "ItemEnchantments.entrySet()", "按注册 ID 匹配附魔，缺失时返回 0。", Pin.Enchantments, Pin.Resource, Pin.Int),
        [NodeKind.SlotItem] = new("按槽号读物品", "List.get(index)", "从当前背包副本读取指定槽位。输入实际槽号。", Pin.Int, Result: Pin.Stack),
        [NodeKind.Swap] = new("交换两个槽位", "Collections.swap(list, i, j)", "A 源槽 · B 目标槽。交换两个有效槽位。只修改副本，需另接写回节点。", Pin.Int, Pin.Int)
    };
}

public sealed partial class ModProject
{
    public static Behavior HeldGraph(string id)
    {
        var nodes = new List<FlowNode>();
        void Add(NodeKind kind, int? a = null, int? b = null, string? text = null)
        {
            int i = nodes.Count;
            if (i > 0) nodes[^1].Next = i + 1;
            nodes.Add(new() { Id = i + 1, Kind = kind, Data = a, Second = b, Text = text ?? "提示", Value = 30, Amount = 20, X = 48 + i % 4 * 248, Y = 50 + i / 4 * 206 });
        }
        Add(NodeKind.PlayerTick); Add(NodeKind.AsLiving, 1); Add(NodeKind.MainHand, 2); Add(NodeKind.ItemOf, 3);
        Add(NodeKind.ItemId, 4); Add(NodeKind.Resource, text: id); Add(NodeKind.IdEquals, 5, 6);
        Add(NodeKind.Resource, text: "minecraft:speed"); Add(NodeKind.Number); Add(NodeKind.Effect, 8, 9); Add(NodeKind.ApplyEffect, 2, 10);
        return new() { Name = "手持物品示例", Nodes = nodes };
    }
    public static ModProject HeldDemo() => new() { Id = "held_demo", Name = "Held Demo", Items = [new()], Behaviors = [HeldGraph("held_demo:ember_blade")] };
    public static ModProject SharpShift()
    {
        static FlowNode N(int id, NodeKind kind, int? next = null, int? data = null, int? second = null, int? no = null, int target = 0, string? text = null)
            => new()
            {
                Id = id,
                Kind = kind,
                Next = next,
                Data = data,
                Second = second,
                Otherwise = no,
                Target = target,
                X = 54 + (id - 1) % 4 * 250,
                Y = 60 + (id - 1) / 4 * 206,
                Hotbar = kind == NodeKind.BagRead,
                Text = text ?? JavaNodes.Specs.GetValueOrDefault(kind)?.DefaultId ?? "提示"
            };
        return new()
        {
            Id = "sharp_shift",
            Name = "Sharp Shift",
            Items = [],
            Behaviors = [
            new(){Name="随机移动锋利武器",Nodes=[
                N(1,NodeKind.KeyPressed,2),N(2,NodeKind.BagRead,3,1),N(3,NodeKind.NewList,4,text:"候选武器"),N(4,NodeKind.NewList,5,text:"空格"),
                N(5,NodeKind.Each,6,2,no:12),N(6,NodeKind.SlotIndex,7),N(7,NodeKind.NonEmpty,9,5,no:8),N(8,NodeKind.Append,null,4,6),
                N(9,NodeKind.Call,10,5,target:1),N(10,NodeKind.Positive,11,9),N(11,NodeKind.Append,null,3,6),
                N(12,NodeKind.Size,13,3),N(13,NodeKind.Positive,14,12,no:21),N(14,NodeKind.Size,15,4),N(15,NodeKind.Positive,16,14,no:22),
                N(16,NodeKind.Call,17,3,target:2),N(17,NodeKind.Call,18,4,target:2),N(18,NodeKind.Swap,19,16,17),N(19,NodeKind.BagWrite,20),
                N(20,NodeKind.Message,null,17,text:"已移动至槽位 {value}"),N(21,NodeKind.Message,text:"没有带锋利的武器"),N(22,NodeKind.Message,text:"没有空格")
            ]},
            new(){Name="武器附魔等级",Input=Pin.Stack,Output=Pin.Int,Nodes=[
                N(1,NodeKind.Function,2,target:1),N(2,NodeKind.Resource,3,text:"minecraft:enchantable/sharp_weapon"),N(3,NodeKind.TagTest,4,1,2,no:8),N(4,NodeKind.Enchants,5,1),
                N(5,NodeKind.Resource,6,text:"minecraft:sharpness"),N(6,NodeKind.Level,7,4,5),N(7,NodeKind.Return,null,6),N(8,NodeKind.Number,9),N(9,NodeKind.Return,null,8)
            ]},
            new(){Name="随机取一个元素",Input=Pin.IntList,Output=Pin.Int,Nodes=[
                N(1,NodeKind.Function,2,target:2),N(2,NodeKind.Size,3,1),N(3,NodeKind.RandomInt,4,2),N(4,NodeKind.GetAt,5,1,3),N(5,NodeKind.Return,null,4)
            ]}
        ]
        };
    }
}
