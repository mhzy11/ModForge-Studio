using System.Text;
using System.Text.Json;
namespace ModForgeStudio;

internal static class BehaviorCompiler
{
    public static void Write(ModProject project, Action<string, string> put)
    {
        var active = project.Behaviors.Where(b => b.Enabled).ToArray();
        if (active.Length == 0) return;
        string pkg = "studio.modforge.m_" + project.Id;
        string root = "src/main/java/" + pkg.Replace('.', '/') + "/";
        var mixins = new List<string>();
        var methods = new StringBuilder();
        var keys = active.Where(b => b.Entry.Kind == NodeKind.KeyPressed).ToArray();
        var variables = project.Variables;
        var initial = string.Join(", ", variables.Select(v => v.Initial));
        methods.AppendLine($$"""
                private static final Map<ServerPlayer,int[]> saved=new WeakHashMap<>();
                private static final class IntList extends ArrayList<Integer> {}
                private static final class Context {
                    int count;
                    boolean stopped;
                    int budget=65536, occupied, first;

                    List<ItemStack> original, work;
                    final int[] local={ {{initial}} };
                    final int[] player;
                    Context(ServerPlayer p){ player=saved.computeIfAbsent(p, ignored -> local.clone()); }
                }
            """);
        if (active.Any(b => b.Entry.Kind == NodeKind.BlockBroken)) methods.AppendLine(MiningRuntime);
        if (active.SelectMany(b => b.Nodes).Any(n => n.Kind is NodeKind.MergeOne or NodeKind.BagRead or NodeKind.BagMerge or NodeKind.BagOrder or NodeKind.BagWrite or NodeKind.SortBag or NodeKind.CanSort or NodeKind.HasSpace))
            methods.AppendLine(InputCompiler.BagRuntime);
        if (keys.Length > 0)
        {
            mixins.Add("CommandHook");
            methods.AppendLine(InputCompiler.WriteKeys(pkg, root, project.Id, keys, put));
            foreach (var b in keys) methods.AppendLine(Method(b, "runKey" + b.Entry.Key, variables));
        }
        foreach (var b in active.Where(x => x.IsFunction)) methods.AppendLine(Method(b, "fn" + b.Entry.Target, variables));
        foreach (var kind in new[] { NodeKind.BlockBroken, NodeKind.Joined, NodeKind.PlayerTick })
        {
            var flows = active.Where(b => b.Entry.Kind == kind).ToArray();
            if (flows.Length == 0) continue;
            var hook = kind == NodeKind.BlockBroken ? "BreakHook" : kind == NodeKind.PlayerTick ? "TickHook" : "JoinHook";
            mixins.Add(hook);
            put(root + "hooks/" + hook + ".java", $"package {pkg}.hooks;\nimport {pkg}.Flows;\n" +
                (kind == NodeKind.BlockBroken ? BreakHook : kind == NodeKind.PlayerTick ? TickHook : JoinHook));
            methods.AppendLine($"    public static void {kind}(ServerPlayer p, BlockPos pos, BlockState state) {{");
            methods.AppendLine("        if (busy.get()) return;\n        busy.set(true);\n        try {");
            for (int i = 0; i < flows.Length; i++) methods.AppendLine($"            {(kind == NodeKind.PlayerTick ? $"if(p.tickCount%{flows[i].Entry.Amount}==0) " : "")}run{kind}{i}(p, pos, state, new Context(p));");
            methods.AppendLine("        } finally { busy.remove(); }\n    }");
            for (int i = 0; i < flows.Length; i++) methods.AppendLine(Method(flows[i], $"run{kind}{i}", variables));
        }
        var config = new Dictionary<string, object>
        {
            ["required"] = true,
            ["minVersion"] = "0.8",
            ["package"] = pkg + ".hooks",
            ["compatibilityLevel"] = "JAVA_21",
            ["mixins"] = mixins,
            ["injectors"] = new { defaultRequire = 1 }
        };
        if (project.Loader == Loader.Fabric) config["refmap"] = project.Id + ".refmap.json";
        if (keys.Length > 0) config["client"] = new[] { "KeyHook" };
        put("src/main/resources/" + project.Id + ".mixins.json", JsonSerializer.Serialize(config, ModProject.Json));
        var substitutions = string.Join("\n", variables.Select(v => $"        text=text.replace(\"{{{v.Name}}}\",Integer.toString({Access(v, variables)}));"));
        put(root + "Flows.java", $"package {pkg};\n" + Runtime.Replace("// variables", substitutions) + "\n" + methods + "}\n");
    }

    static string Access(FlowVariable v, List<FlowVariable> all) => $"ctx.{(v.PerPlayer ? "player" : "local")}[{all.IndexOf(v)}]";
    static string Method(Behavior b, string name, List<FlowVariable> variables)
    {
        var code = new StringBuilder();
        code.AppendLine($"    private static {(b.IsFunction ? "Object" : "void")} {name}(ServerPlayer p, BlockPos pos, BlockState state, Context ctx{(b.IsFunction ? ", Object argument" : "")}) {{");
        string Data(int id) => "data[" + b.Nodes.FindIndex(n => n.Id == id) + "]";
        string exit = b.IsFunction ? "return null;" : "return;";
        code.AppendLine($"        Object[] data=new Object[{b.Nodes.Count}];");
        code.AppendLine($"        int step = {b.Entry.Id}, resume=0, done=0, cursor=0;");
        code.AppendLine("        List<ItemStack> items=null;");
        code.AppendLine($"        {Data(b.Entry.Id)}={(b.IsFunction ? "argument" : "p")};");
        code.AppendLine("        while (!ctx.stopped) {\n            if(--ctx.budget<0){ctx.stopped=true;break;}\n            if(step==0){if(resume==0)break;step=resume;}\n            switch (step) {");
        foreach (var node in b.Nodes)
        {
            int yes = node.Next ?? 0, no = node.Otherwise ?? 0;
            string slot = node.UsesVariable ? Access(variables.Single(v => v.Name == node.Variable), variables) : "";
            string Branch(string value) => $"step = {value} ? {yes} : {no};";
            string Action(string value) => $"{{ {value}; step = {yes}; }}";
            var input = node.Data is int id ? Data(id) : "null";
            var second = node.Second is int other ? Data(other) : "null";
            var entity = $"((net.minecraft.world.entity.LivingEntity){input})";
            var output = Data(node.Id);
            var number = node.Data == null ? node.Value.ToString() : "(Integer)" + input;
            string op = node.Kind switch
            {
                NodeKind.Method => node.Method!.Emit(node, Data, output, yes, no),
                NodeKind.PlayerTick or NodeKind.BlockBroken or NodeKind.Joined or NodeKind.KeyPressed or NodeKind.Function => $"step = {yes};",
                NodeKind.Set => Action($"{slot} = {number}"),
                NodeKind.Add => Action($"{slot} += {number}"),
                NodeKind.Flip => Action($"{slot} = 1 - {slot}"),
                NodeKind.Compare => Branch($"{slot} {FlowNode.Operators[node.Comparison]} {node.Value}"),
                NodeKind.CanSort => Branch("canSort(p)"),
                NodeKind.BagRead => Action($"ctx.stopped = !readBag({(node.Data == null ? "p" : "(ServerPlayer)" + input)},ctx,{(node.Hotbar ? "true" : "false")}); {output}=ctx.work"),
                NodeKind.Each => $"{{ if(resume==0){{items=ctx.work;cursor=0;resume={node.Id};done={no};}} if(items==null || items!={input} || items!=ctx.work)ctx.stopped=true; else if(cursor<items.size()){{ {output}=items.get(cursor++); step={yes}; }}else{{resume=0;step=done;}} }}",
                NodeKind.NonEmpty => Branch($"!((ItemStack){input}).isEmpty()"),
                NodeKind.Stackable => Branch($"((ItemStack){input}).isStackable()"),
                NodeKind.Resource => Action($"{output}=ResourceLocation.parse(\"{node.Text}\")"),
                NodeKind.IdEquals => Branch($"{input}.equals({second})"),
                NodeKind.AsLiving => Action($"{output}={input}"),
                NodeKind.MainHand => Action($"{output}={entity}.getMainHandItem()"),
                NodeKind.OffHand => Action($"{output}={entity}.getOffhandItem()"),
                NodeKind.LastTarget => Action($"{output}={entity}.getLastHurtMob(); if({output}==null)ctx.stopped=true"),
                NodeKind.EntityId => Action($"{output}=BuiltInRegistries.ENTITY_TYPE.getKey({entity}.getType())"),
                NodeKind.ItemOf => Action($"{output}=((ItemStack){input}).getItem()"),
                NodeKind.ItemId => Action($"{output}=BuiltInRegistries.ITEM.getKey((net.minecraft.world.item.Item){input})"),
                NodeKind.Effect => Action($"var type=p.registryAccess().registryOrThrow(Registries.MOB_EFFECT).getHolder((ResourceLocation){input}); int ticks=(Integer){second}; if(type.isEmpty()||ticks<1||ticks>72000)ctx.stopped=true;else {output}=new net.minecraft.world.effect.MobEffectInstance(type.get(),ticks)"),
                NodeKind.ApplyEffect => Action($"{entity}.addEffect(new net.minecraft.world.effect.MobEffectInstance((net.minecraft.world.effect.MobEffectInstance){second}))"),
                NodeKind.SlotIndex => Action($"{output}=ctx.first+cursor-1"),
                NodeKind.NewList => Action($"{output}=new IntList()"),
                NodeKind.Append => Action($"((IntList){input}).add((Integer){second})"),
                NodeKind.Size => Action($"{output}=((IntList){input}).size()"),
                NodeKind.GetAt => Action($"var list=((IntList){input}); int i=(Integer){second}; if(i<0||i>=list.size())ctx.stopped=true;else {output}=list.get(i)"),
                NodeKind.RandomInt => Action($"int limit=(Integer){input}; if(limit<=0)ctx.stopped=true;else {output}=p.getRandom().nextInt(limit)"),
                NodeKind.TagTest => Branch($"((ItemStack){input}).is(TagKey.create(Registries.ITEM,(ResourceLocation){second}))"),
                NodeKind.Enchants => Action($"{output}=((ItemStack){input}).getEnchantments()"),
                NodeKind.Level => Action($"{output}=((net.minecraft.world.item.enchantment.ItemEnchantments){input}).entrySet().stream().filter(e->e.getKey().is((ResourceLocation){second})).mapToInt(e->e.getIntValue()).findFirst().orElse(0)"),
                NodeKind.SlotItem => Action($"int i=(Integer){input}-ctx.first; if(ctx.work==null||i<0||i>=ctx.work.size())ctx.stopped=true;else {output}=ctx.work.get(i)"),
                NodeKind.Swap => $"{{ int i=(Integer){input}-ctx.first,j=(Integer){second}-ctx.first; if(ctx.work!=null&&i>=0&&j>=0&&i!=j&&i<ctx.work.size()&&j<ctx.work.size()){{ Collections.swap(ctx.work,i,j);step={yes}; }}else step={no}; }}",
                NodeKind.StackCount => Action($"{output}=((ItemStack){input}).getCount()"),
                NodeKind.MergeOne => Action($"{output}=mergeOne(p,ctx,(ItemStack){input})"),
                NodeKind.Number => Action($"{output}={node.Value}"),
                NodeKind.Positive => Branch($"(Integer){input}>0"),
                NodeKind.Return => $"{{ return {input}; }}",
                NodeKind.BagMerge => Action("ctx.stopped = !mergeBag(p,ctx)"),
                NodeKind.BagOrder => Action($"ctx.stopped = !orderBag(ctx,{(node.ByCount ? "true" : "false")})"),
                NodeKind.BagWrite => Action($"ctx.stopped = !writeBag(p,ctx); {output}=ctx.occupied"),
                NodeKind.SortBag => Action($"ctx.stopped = !(readBag(p,ctx,false) && {(node.Merge ? "mergeBag(p,ctx) && " : "")}orderBag(ctx,{(node.ByCount ? "true" : "false")}) && writeBag(p,ctx))"),
                NodeKind.HasSpace => Branch("hasSpace(p)"),
                NodeKind.HandEmpty => Branch("p.getMainHandItem().isEmpty()"),
                NodeKind.HealthBelow => Branch($"p.getHealth() < {node.Amount}"),
                NodeKind.Call => Action($"{output}=fn{node.Target}(p,pos,state,ctx,{input})"),
                NodeKind.Sneaking => Branch("p.isShiftKeyDown()"),
                NodeKind.Survival => Branch("p.gameMode.getGameModeForPlayer() == GameType.SURVIVAL"),
                NodeKind.Logs => Branch("state.is(BlockTags.LOGS)"),
                NodeKind.Ore => Branch("ore(state)"),
                NodeKind.Chain => Action($"ctx.count += mine(p, pos, state, {node.Amount}, {(node.Diagonal ? "true" : "false")})"),
                NodeKind.Message => Action("message(p, ctx, " + input + ", \"" + Convert.ToBase64String(Encoding.UTF8.GetBytes(node.Text)) + "\")"),
                NodeKind.Experience => Action($"p.giveExperiencePoints({node.Amount})"),
                _ => throw new InvalidDataException("不支持的蓝图节点。")
            };
            code.AppendLine($"                case {node.Id} -> {op}");
        }
        code.AppendLine("                default -> { " + exit + " }\n            }\n        }\n        " + exit + "\n    }");
        return code.ToString();
    }

    const string BreakHook = """
        import net.minecraft.core.BlockPos;
        import net.minecraft.server.level.ServerPlayer;
        import net.minecraft.server.level.ServerPlayerGameMode;
        import net.minecraft.world.level.block.state.BlockState;
        import org.spongepowered.asm.mixin.*;
        import org.spongepowered.asm.mixin.injection.*;
        import org.spongepowered.asm.mixin.injection.callback.CallbackInfoReturnable;

        @Mixin(ServerPlayerGameMode.class)
        abstract class BreakHook {
            @Shadow @Final protected ServerPlayer player;
            @Unique private BlockState mfs$before;

            @Inject(method="destroyBlock", at=@At("HEAD"))
            private void mfs$start(BlockPos pos, CallbackInfoReturnable<Boolean> result) {
                mfs$before = player.serverLevel().getBlockState(pos);
            }

            @Inject(method="destroyBlock", at=@At("RETURN"))
            private void mfs$finish(BlockPos pos, CallbackInfoReturnable<Boolean> result) {
                BlockState before = mfs$before;
                mfs$before = null;
                if (result.getReturnValueZ() && before != null && !before.isAir()
                        && !player.serverLevel().getBlockState(pos).is(before.getBlock())) {
                    Flows.BlockBroken(player, pos, before);
                }
            }
        }
        """;

    const string TickHook = """
        import net.minecraft.server.level.ServerPlayer;
        import org.spongepowered.asm.mixin.Mixin;
        import org.spongepowered.asm.mixin.injection.*;
        import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;
        @Mixin(ServerPlayer.class)
        abstract class TickHook {
            @Inject(method="tick",at=@At("TAIL"))
            private void mfs$tick(CallbackInfo ci){
                ServerPlayer p=(ServerPlayer)(Object)this;
                if(p.isAlive()&&!p.isSpectator())Flows.PlayerTick(p,null,null);
            }
        }
        """;
    const string JoinHook = """
        import net.minecraft.network.Connection;
        import net.minecraft.server.level.ServerPlayer;
        import net.minecraft.server.network.CommonListenerCookie;
        import net.minecraft.server.players.PlayerList;
        import org.spongepowered.asm.mixin.Mixin;
        import org.spongepowered.asm.mixin.injection.*;
        import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

        @Mixin(PlayerList.class)
        abstract class JoinHook {
            @Inject(method="placeNewPlayer", at=@At("RETURN"))
            private void mfs$join(Connection net, ServerPlayer p, CommonListenerCookie cookie, CallbackInfo ci) {
                Flows.Joined(p, null, null);
            }
        }
        """;

    const string Runtime = """
        import java.nio.charset.StandardCharsets;
        import java.util.*;
        import net.minecraft.core.BlockPos;
        import net.minecraft.core.registries.Registries;
        import net.minecraft.core.registries.BuiltInRegistries;
        import net.minecraft.network.chat.Component;
        import net.minecraft.resources.ResourceLocation;
        import net.minecraft.server.level.ServerLevel;
        import net.minecraft.server.level.ServerPlayer;
        import net.minecraft.tags.BlockTags;
        import net.minecraft.tags.TagKey;
        import net.minecraft.world.item.ItemStack;
        import net.minecraft.world.level.GameType;
        import net.minecraft.world.level.block.Block;
        import net.minecraft.world.level.block.Blocks;
        import net.minecraft.world.level.block.state.BlockState;

        public final class Flows {
            private static final ThreadLocal<Boolean> busy = ThreadLocal.withInitial(() -> false);
            private static void message(ServerPlayer p, Context ctx, Object value, String encoded) {
                int count=ctx.count;
                String text = new String(Base64.getDecoder().decode(encoded), StandardCharsets.UTF_8);
                // variables
                if(value!=null)text=text.replace("{value}",value.toString());
                p.displayClientMessage(Component.literal(text.replace("{count}", Integer.toString(count))
                        .replace("{player}",p.getGameProfile().getName())), true);
            }
        """;

    const string MiningRuntime = """
            private static final TagKey<Block> ORES = TagKey.create(Registries.BLOCK, ResourceLocation.fromNamespaceAndPath("c","ores"));

            private static boolean ore(BlockState s) {
                return s.is(ORES) || s.is(BlockTags.COAL_ORES) || s.is(BlockTags.IRON_ORES)
                    || s.is(BlockTags.COPPER_ORES) || s.is(BlockTags.GOLD_ORES)
                    || s.is(BlockTags.REDSTONE_ORES) || s.is(BlockTags.LAPIS_ORES)
                    || s.is(BlockTags.DIAMOND_ORES) || s.is(BlockTags.EMERALD_ORES)
                    || s.is(Blocks.NETHER_QUARTZ_ORE) || s.is(Blocks.ANCIENT_DEBRIS);
            }

            private static int mine(ServerPlayer p, BlockPos start, BlockState origin, int max, boolean diagonal) {
                if (p.gameMode.getGameModeForPlayer() != GameType.SURVIVAL || origin.hasBlockEntity()) return 0;
                ServerLevel world = p.serverLevel();
                ItemStack tool = p.getMainHandItem();
                if (tool.isEmpty() || !p.hasCorrectToolForDrops(origin)) return 0;
                Set<BlockPos> visited = new HashSet<>();
                ArrayDeque<BlockPos> queue = new ArrayDeque<>();
                visited.add(start);
                queue.add(start);
                int mined = 0;
                while (!queue.isEmpty()) {
                    BlockPos center = queue.removeFirst();
                    for (int x=-1;x<=1;x++) for (int y=-1;y<=1;y++) for (int z=-1;z<=1;z++) {
                        if (mined >= max || tool.isEmpty() || p.getMainHandItem() != tool || !p.isAlive()
                                || p.serverLevel() != world) return mined;
                        if (!diagonal && Math.abs(x)+Math.abs(y)+Math.abs(z)!=1) continue;
                        BlockPos pos = center.offset(x,y,z);
                        if (!visited.add(pos) || !world.hasChunkAt(pos) || !world.getWorldBorder().isWithinBounds(pos)
                                || !world.mayInteract(p,pos)) continue;
                        BlockState s = world.getBlockState(pos);
                        if (!s.is(origin.getBlock()) || s.hasBlockEntity() || s.getDestroySpeed(world,pos)<0
                                || !p.hasCorrectToolForDrops(s)) continue;
                        // Use the player's break path for permissions, drops, enchantments and wear.
                        if (p.gameMode.destroyBlock(pos) && !world.getBlockState(pos).is(origin.getBlock())) {
                            mined++;
                            queue.addLast(pos);
                        }
                    }
                }
                return mined;
            }
        """;
}
