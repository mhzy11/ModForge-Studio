// Minimal fake server types for exercising the generated Java logic without a game client.
record BlockPos(int x,int y,int z) {
    BlockPos offset(int dx,int dy,int dz){return new BlockPos(x+dx,y+dy,z+dz);}
}
class Block {}
class Blocks { static final Block NETHER_QUARTZ_ORE=new Block(), ANCIENT_DEBRIS=new Block(); }
class TagKey<T> { static TagKey<Block> create(Object r,Object key){return new TagKey<>();} }
class Registries {static final Object BLOCK=new Object();}
class ResourceLocation {static String fromNamespaceAndPath(String a,String b){return a+":"+b;}}
class BlockTags {
    static Object COAL_ORES=new Object(),IRON_ORES=new Object(),COPPER_ORES=new Object(),GOLD_ORES=new Object(),
        REDSTONE_ORES=new Object(),LAPIS_ORES=new Object(),DIAMOND_ORES=new Object(),EMERALD_ORES=new Object();
}
record BlockState(Block getBlock,boolean ore) {
    boolean is(Object what){return what==getBlock || ore && what==BlockTags.IRON_ORES;}
    boolean hasBlockEntity(){return false;}
    float getDestroySpeed(ServerLevel world,BlockPos pos){return 1;}
}
enum GameType {SURVIVAL,CREATIVE}
class ItemStack {int uses=100; boolean isEmpty(){return uses<=0;}}
class ServerLevel {
    Map<BlockPos,BlockState> cells=new HashMap<>();
    BlockPos protectedPos,unloaded;
    ServerLevel getWorldBorder(){return this;}
    boolean isWithinBounds(BlockPos p){return true;}
    boolean hasChunkAt(BlockPos p){return !p.equals(unloaded);}
    boolean mayInteract(ServerPlayer player,BlockPos p){return !p.equals(protectedPos);}
    BlockState getBlockState(BlockPos pos){return cells.getOrDefault(pos,MiningHarness.AIR);}
}
class ServerPlayer {
    ServerPlayer gameMode=this;
    ServerLevel world=new ServerLevel();
    ItemStack stack=new ItemStack();
    boolean sneak=true,correct=true;
    GameType mode=GameType.SURVIVAL;
    BlockPos cancelled;
    int broken,notifications;
    ServerPlayer getGameProfile(){return this;}
    String getName(){return "Alex";}
    boolean isShiftKeyDown(){return sneak;}
    boolean isAlive(){return true;}
    ServerLevel serverLevel(){return world;}
    ItemStack getMainHandItem(){return stack;}
    boolean hasCorrectToolForDrops(BlockState s){return correct;}
    GameType getGameModeForPlayer(){return mode;}
    boolean destroyBlock(BlockPos pos){
        if(pos.equals(cancelled))return false;
        BlockState old=world.cells.remove(pos);
        if(old==null)throw new AssertionError("duplicate break");
        stack.uses--;broken++;
        Flows.BlockBroken(this,pos,old);
        return true;
    }
    void displayClientMessage(String text,boolean actionbar){
        if(!text.contains(Integer.toString(broken)))throw new AssertionError(text);
        notifications++;
    }
}
class Component {static String literal(String s){return s;}}
class MiningHarness {
    static final BlockState AIR=new BlockState(new Block(),false),IRON=new BlockState(new Block(),true);
    static BlockPos at(int x){return new BlockPos(x,0,0);}
    static ServerPlayer vein(){
        ServerPlayer p=new ServerPlayer();
        for(int i=1;i<=40;i++)p.world.cells.put(at(i),IRON);
        return p;
    }
    static void run(ServerPlayer p,BlockState state,int expect){
        Flows.BlockBroken(p,at(0),state);
        if(p.broken!=expect || p.notifications>1 || (expect>0 && p.notifications!=1))
            throw new AssertionError("mined "+p.broken+" expected "+expect);
    }
    public static void main(String[] args){
        run(vein(),IRON,16);
        var p=vein();p.sneak=false;run(p,IRON,0);
        p=vein();p.mode=GameType.CREATIVE;run(p,IRON,0);
        p=vein();p.correct=false;run(p,IRON,0);
        p=vein();p.stack.uses=3;run(p,IRON,3);
        p=vein();p.world.protectedPos=at(4);run(p,IRON,3);
        p=vein();p.cancelled=at(6);run(p,IRON,5);
        p=vein();p.world.unloaded=at(5);run(p,IRON,4);
        p=vein();p.world.cells.put(at(2),new BlockState(new Block(),true));run(p,IRON,1);
        p=vein();run(p,AIR,0);
        p=new ServerPlayer();p.world.cells.put(new BlockPos(1,1,0),IRON);run(p,IRON,0);
        System.out.println("PASS: 11 mining scenarios");
    }
}
