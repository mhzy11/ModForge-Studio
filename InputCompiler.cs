namespace ModForgeStudio;

internal static class InputCompiler
{
    public static string WriteKeys(string pkg, string root, string id, Behavior[] keys, Action<string, string> put)
    {
        string Command(Behavior b) => $"mfs_{id}_{(char)(b.Entry.Key + 32)}";
        var bindings = string.Join("\n", keys.Select(b => $"            case {b.Entry.Key} -> \"{Command(b)}\";"));
        var commands = string.Join("\n", keys.Select(b =>
            $"        dispatcher.register(Commands.literal(\"{Command(b)}\").requires(src -> src.getEntity() instanceof ServerPlayer).executes(ctx -> Flows.key(ctx.getSource().getPlayerOrException(), {b.Entry.Key})));"));
        put(root + "hooks/KeyHook.java", $$"""
            package {{pkg}}.hooks;

            import net.minecraft.client.Minecraft;
            import net.minecraft.client.KeyboardHandler;
            import net.minecraft.client.gui.screens.inventory.InventoryScreen;
            import org.spongepowered.asm.mixin.Mixin;
            import org.spongepowered.asm.mixin.injection.*;
            import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

            @Mixin(KeyboardHandler.class)
            abstract class KeyHook {
                @Inject(method="keyPress", at=@At("HEAD"), cancellable=true)
                private void mfs$key(long window,int key,int scan,int action,int mods,CallbackInfo ci) {
                    if (action!=1 || (mods & 15)!=0) return;
                    Minecraft mc=Minecraft.getInstance();
                    if(window!=mc.getWindow().getWindow() || !mc.isWindowActive() || mc.getOverlay()!=null
                            || mc.player==null || mc.getConnection()==null) return;
                    if(mc.screen!=null && (!(mc.screen instanceof InventoryScreen screen)
                            || screen.getRecipeBookComponent().isVisible())) return;
                    if(mc.player.containerMenu!=mc.player.inventoryMenu || !mc.player.containerMenu.getCarried().isEmpty()) return;
                    String cmd=switch(key) {
            {{bindings}}
                        default -> null;
                    };
                    if(cmd!=null && mc.getConnection().getCommands().getRoot().getChild(cmd)!=null
                            && mc.getConnection().sendUnsignedCommand(cmd)) ci.cancel();
                }
            }
            """);
        put(root + "hooks/CommandHook.java", $$"""
            package {{pkg}}.hooks;

            import {{pkg}}.Flows;
            import net.minecraft.commands.Commands;
            import net.minecraft.server.level.ServerPlayer;
            import org.spongepowered.asm.mixin.Mixin;
            import org.spongepowered.asm.mixin.injection.*;
            import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

            @Mixin(Commands.class)
            abstract class CommandHook {
                @Inject(method="<init>", at=@At("RETURN"))
                private void mfs$commands(CallbackInfo ci) {
                    var dispatcher=((Commands)(Object)this).getDispatcher();
            {{commands}}
                }
            }
            """);
        var cases = string.Join("\n", keys.Select(b => $"                case {b.Entry.Key} -> runKey{b.Entry.Key}(p,null,null,new Context(p));"));
        return $$"""
                private static final Map<ServerPlayer,Map<Integer,Integer>> lastKey=new WeakHashMap<>();
                public static int key(ServerPlayer p,int key) {
                    int now=p.tickCount;
                    var times=lastKey.computeIfAbsent(p,ignored->new HashMap<>());
                    Integer last=times.get(key);
                    if (busy.get() || !p.isAlive() || p.isSpectator() || p.containerMenu!=p.inventoryMenu
                            || !p.containerMenu.getCarried().isEmpty() || (last!=null && now-last<5)) return 0;
                    times.put(key,now);
                    busy.set(true);
                    try {
                        switch(key) {
            {{cases}}
                            default -> { return 0; }
                        }
                        return 1;
                    } finally { busy.remove(); }
                }

            """;
    }

    internal const string BagRuntime = """
            private static boolean canSort(ServerPlayer p) {
                return p.isAlive() && !p.isSpectator() && !p.isCreative()
                    && p.containerMenu==p.inventoryMenu && p.inventoryMenu.getCarried().isEmpty();
            }
            private static boolean hasSpace(ServerPlayer p) {
                for(int i=9;i<36;i++) if(p.getInventory().getItem(i).isEmpty())return true;
                return false;
            }
            private static boolean readBag(ServerPlayer p,Context ctx,boolean hotbar) {
                if(!canSort(p))return false;
                var inv=p.getInventory();
                ctx.first=hotbar?0:9;
                ctx.original=new ArrayList<>(36-ctx.first);
                ctx.work=new ArrayList<>(36-ctx.first);
                for(int i=ctx.first;i<36;i++){
                    ItemStack item=inv.getItem(i).copy();
                    ctx.original.add(item);
                    ctx.work.add(item.copy());
                }
                return true;
            }
            private static int mergeOne(ServerPlayer p, Context ctx, ItemStack in) {
                if(in.isEmpty() || !in.isStackable())return 0;
                if(ctx.work==null || ctx.work.stream().noneMatch(s->s==in)){ctx.stopped=true;return 0;}
                int before=in.getCount();
                for(ItemStack out:ctx.work){
                    if(out==in || in.isEmpty())break;
                    if(out.isEmpty() || !out.isStackable() || !ItemStack.isSameItemSameComponents(out,in))continue;
                    int room=Math.min(p.getInventory().getMaxStackSize(),out.getMaxStackSize())-out.getCount();
                    int moved=Math.min(in.getCount(),Math.max(0,room));
                    out.grow(moved);
                    in.shrink(moved);
                }
                return before-in.getCount();
            }
            private static boolean mergeBag(ServerPlayer p,Context ctx) {
                if(ctx.work==null)return false;
                var inv=p.getInventory();
                List<ItemStack> result=new ArrayList<>(27);
                for(ItemStack in:ctx.work){
                    if(in.isEmpty())continue;
                    if(in.isStackable()){
                        for(ItemStack out:result){
                            if(!out.isStackable() || !ItemStack.isSameItemSameComponents(out,in))continue;
                            int room=Math.min(inv.getMaxStackSize(),out.getMaxStackSize())-out.getCount();
                            int moved=Math.min(in.getCount(),Math.max(0,room));
                            out.grow(moved);
                            in.shrink(moved);
                            if(in.isEmpty())break;
                        }
                    }
                    if(!in.isEmpty())result.add(in);
                }
                ctx.work=result;
                return true;
            }
            private static boolean orderBag(Context ctx,boolean byCount) {
                if(ctx.work==null)return false;
                ctx.work.removeIf(ItemStack::isEmpty);
                Comparator<ItemStack> ids=Comparator.comparing(s->BuiltInRegistries.ITEM.getKey(s.getItem()).toString());
                Comparator<ItemStack> counts=Comparator.comparingInt(ItemStack::getCount).reversed();
                ctx.work.sort(byCount?counts.thenComparing(ids):ids.thenComparing(counts));
                return true;
            }
            private static boolean writeBag(ServerPlayer p,Context ctx) {
                if(ctx.work==null || !canSort(p))return false;
                var inv=p.getInventory();
                for(int i=0;i<ctx.original.size();i++)if(!ItemStack.matches(inv.getItem(ctx.first+i),ctx.original.get(i)))return false;
                var result=ctx.work;
                ctx.occupied=(int)result.stream().filter(s->!s.isEmpty()).count();
                ctx.work=null;
                ctx.original=null;
                for(int i=0;i<36-ctx.first;i++)inv.setItem(ctx.first+i,i<result.size()?result.get(i):ItemStack.EMPTY);
                inv.setChanged();
                p.inventoryMenu.broadcastChanges();
                return true;
            }

        """;
}
