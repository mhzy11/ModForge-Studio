class CallbackInfo {
    boolean stopped;
    void cancel(){stopped=true;}
}
class InventoryScreen {
    boolean book;
    InventoryScreen getRecipeBookComponent(){return this;}
    boolean isVisible(){return book;}
}
class Minecraft {
    static final Minecraft only=new Minecraft();
    static Minecraft getInstance(){return only;}
    Object screen,overlay;
    boolean active=true,known=true,holding;
    Minecraft player=this, containerMenu=this, inventoryMenu=this;
    int sent;
    record Window(long getWindow){}
    Window getWindow(){return new Window(7L);}
    boolean isWindowActive(){return active;}
    Object getOverlay(){return overlay;}
    Minecraft getConnection(){return this;}
    Minecraft getCommands(){return this;}
    Minecraft getRoot(){return this;}
    Object getChild(String id){return known?this:null;}
    Minecraft getCarried(){return this;}
    boolean isEmpty(){return !holding;}
    boolean sendUnsignedCommand(String command){
        if(!command.equals("mfs_pocket_order_r"))throw new AssertionError(command);
        sent++;return true;
    }
}
class KeyHarness extends KeyHook {
    static final Minecraft mc=Minecraft.only;
    static final KeyHarness hook=new KeyHarness();
    static void press(int key,int action,int mods,boolean expected) throws Exception {
        var ci=new CallbackInfo();
        int before=mc.sent;
        var method=KeyHook.class.getDeclaredMethod("mfs$key",long.class,int.class,int.class,int.class,int.class,CallbackInfo.class);
        method.setAccessible(true);
        method.invoke(hook,7L,key,0,action,mods,ci);
        if(ci.stopped!=expected || mc.sent-before!=(expected?1:0))throw new AssertionError();
    }
    public static void main(String[] args) throws Exception {
        press(82,1,0,true);
        press(81,1,0,false);
        press(82,0,0,false);
        press(82,2,0,false);
        press(82,1,2,false);
        mc.screen=new Object();press(82,1,0,false);
        var inv=new InventoryScreen();mc.screen=inv;press(82,1,0,true);
        inv.book=true;press(82,1,0,false);
        mc.screen=null;mc.holding=true;press(82,1,0,false);
        mc.holding=false;mc.containerMenu=new Minecraft();press(82,1,0,false);
        mc.containerMenu=mc;mc.known=false;press(82,1,0,false);
        mc.known=true;mc.active=false;press(82,1,0,false);
        mc.active=true;mc.overlay=mc;press(82,1,0,false);
        System.out.println("PASS: 13 keyboard and interface scenarios");
    }
}
