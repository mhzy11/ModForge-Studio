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
            private static boolean sortBag(ServerPlayer p,boolean merge,boolean byCount) {
                if(!canSort(p))return false;
                var inv=p.getInventory();
                List<ItemStack> result=new ArrayList<>(27);
                for(int i=9;i<36;i++){
                    ItemStack in=inv.getItem(i).copy();
                    if(in.isEmpty())continue;
                    if(merge && in.isStackable()){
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
                Comparator<ItemStack> ids=Comparator.comparing(s->BuiltInRegistries.ITEM.getKey(s.getItem()).toString());
                Comparator<ItemStack> counts=Comparator.comparingInt(ItemStack::getCount).reversed();
                result.sort(byCount?counts.thenComparing(ids):ids.thenComparing(counts));
                for(int i=0;i<27;i++)inv.setItem(9+i,i<result.size()?result.get(i):ItemStack.EMPTY);
                inv.setChanged();
                p.inventoryMenu.broadcastChanges();
                return true;
            }

        """;
}
