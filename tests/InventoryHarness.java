class BlockPos {}
class BlockState {}
class BuiltInRegistries {
    static final BuiltInRegistries ITEM=new BuiltInRegistries();
    String getKey(String id){return id;}
}
class ItemStack {
    static final ItemStack EMPTY=new ItemStack("",0,64,"");
    final String id,component;
    final int max;
    int count;
    ItemStack(String id,int count,int max,String tag){
        this.id=id;this.count=count;this.max=max;component=tag;
    }
    int getMaxStackSize(){return max;}
    ItemStack copy(){return new ItemStack(id,count,max,component);}
    String getItem(){return id;}
    int getCount(){return count;}
    boolean isEmpty(){return count==0;}
    boolean isStackable(){return max>1;}
    static boolean matches(ItemStack a,ItemStack b){
        return a.isEmpty() && b.isEmpty() || a.count==b.count && isSameItemSameComponents(a,b);
    }
    static boolean isSameItemSameComponents(ItemStack a,ItemStack b){
        return a.id.equals(b.id)&&a.component.equals(b.component)&&a.max==b.max;
    }
    void shrink(int n){count-=n;}
    void grow(int n){count+=n;}
    public String toString(){return id+"-"+component+"-"+max+"-"+count;}
}
class Inventory {
    ItemStack[] slots=new ItemStack[41];
    ItemStack cursor=ItemStack.EMPTY;
    int sync;
    Inventory(){Arrays.fill(slots,ItemStack.EMPTY);}
    boolean changeDuringRead;
    ItemStack getItem(int i){
        if(changeDuringRead && i==35){
            changeDuringRead=false;
            slots[9]=new ItemStack("new",2,64,"changed");
        }
        return slots[i];
    }
    void setItem(int i,ItemStack item){
        if(i<9||i>=36)throw new AssertionError("changed protected slot");
        slots[i]=item;
    }
    int getMaxStackSize(){return 64;}
    ItemStack getCarried(){return cursor;}
    void setChanged(){}
    void broadcastChanges(){sync++;}
    Map<String,Integer> totals(){
        var out=new HashMap<String,Integer>();
        for(ItemStack s:slots){
            if(s.count<0||s.count>s.max)throw new AssertionError("stack limit");
            if(!s.isEmpty())out.merge(s.id+":"+s.component+":"+s.max,s.count,Integer::sum);
        }
        return out;
    }
}
class ServerPlayer {
    Inventory inventoryMenu=new Inventory(),containerMenu=inventoryMenu;
    boolean creative,spectator;
    int tickCount;
    String message="";
    Inventory getInventory(){return inventoryMenu;}
    boolean isAlive(){return true;}
    boolean isSpectator(){return spectator;}
    boolean isCreative(){return creative;}
    ServerPlayer getGameProfile(){return this;}
    String getName(){return "Alex";}
    void displayClientMessage(String m,boolean bar){message=m;}
}
class Component{static String literal(String text){return text;}}
class InventoryHarness {
    static void ok(boolean condition){if(!condition)throw new AssertionError();}
    public static void main(String[] args){
        var p=new ServerPlayer();
        var inv=p.inventoryMenu;
        var s=inv.slots;
        s[9]=new ItemStack("stone",60,64,"");
        s[18]=new ItemStack("stone",12,64,"");
        s[19]=new ItemStack("stone",1,64,"named");
        s[35]=new ItemStack("apple",4,64,"");
        s[22]=new ItemStack("sword",1,1,"enchanted");
        s[23]=s[22].copy();
        var before=inv.totals();
        ok(Flows.key(p,82)==1 && inv.sync==1 && p.message.contains("1"));
        ok(p.message.contains("6") && !p.message.contains("{value}"));
        ok(before.equals(inv.totals()) && s[9].id.equals("apple") && s[10].count==64 && s[11].count==8);
        ok(s[12].component.equals("named")&&s[13].count==1&&s[14].count==1);
        ok(Flows.key(p,82)==0 && inv.sync==1);
        p.tickCount=5;
        Flows.key(p,82);
        ok(inv.sync==2 && p.message.contains("2"));
        var other=new ServerPlayer();
        Flows.key(other,82);
        ok(other.message.contains("1"));
        other.containerMenu=new Inventory();
        other.tickCount+=10;Flows.key(other,82);
        other.containerMenu=other.inventoryMenu;
        other.inventoryMenu.cursor=s[9];other.tickCount+=10;Flows.key(other,82);
        other.inventoryMenu.cursor=ItemStack.EMPTY;
        other.creative=true;other.tickCount+=10;Flows.key(other,82);
        other.creative=false;other.spectator=true;other.tickCount+=10;Flows.key(other,82);
        ok(other.inventoryMenu.sync==1);
        var conflict=new ServerPlayer();
        conflict.inventoryMenu.changeDuringRead=true;
        Flows.key(conflict,82);
        ok(conflict.inventoryMenu.sync==0 && conflict.inventoryMenu.slots[9].id.equals("new") && conflict.message.isEmpty());
        conflict.tickCount+=10;
        Flows.key(conflict,82);
        ok(conflict.inventoryMenu.sync==1 && conflict.message.contains("1"));
        Random random=new Random(42);
        for(int k=0;k<500;k++){
            for(int i=0;i<s.length;i++){
                int max=new int[]{1,16,64}[random.nextInt(3)];
                s[i]=new ItemStack("item"+random.nextInt(4),random.nextInt(max+1),max,"tag"+random.nextInt(3));
            }
            before=inv.totals();
            p.tickCount+=10;Flows.key(p,82);
            ok(before.equals(inv.totals()));
            String first=Arrays.toString(s);
            p.tickCount+=10;Flows.key(p,82);
            ok(first.equals(Arrays.toString(s)));
        }
        System.out.println("PASS: inventory invariants, branches, cooldown, player scope and 500 randomized cases");
    }
}
