"""Smoke-test the generated method graph with small Minecraft stand-ins.
Usage: python tests/Methods.py CHECK_ROOT JDK_HOME
"""
from pathlib import Path
import re
import subprocess
import sys

root = Path(sys.argv[1])
bin_dir = Path(sys.argv[2]) / "bin"
src = next(root.glob("method_demo-Fabric-*/src/main/java/studio/modforge/m_method_demo/Flows.java"))
code = re.sub(r"^(package |import net\.minecraft\.).*$", "", src.read_text("utf8"), flags=re.M)
code = re.sub(r"net\.minecraft\.(?:[a-z]+\.)+([A-Z]\w*)", r"\1", code)
test = """
class BlockPos {}
class BlockState {}
record ItemStack(int count) {
    boolean isEmpty(){return count==0;}
    int getCount(){return count;}
}
record Component(String text) {
    static Component literal(String s){return new Component(s);}
}
class Inventory {
    int count;
    ItemStack getItem(int slot){
        if(slot!=0)throw new AssertionError();
        return new ItemStack(count);
    }
    ItemStack getCarried(){return new ItemStack(0);}
}
class Player {
    final Inventory inventoryMenu=new Inventory(),containerMenu=inventoryMenu;
    Inventory getInventory(){return inventoryMenu;}
    String shown;
    void displayClientMessage(Component msg,boolean actionBar){
        if(!actionBar)throw new AssertionError();
        shown=msg.text();
    }
}
class ServerPlayer extends Player {
    int tickCount;
    boolean isAlive(){return true;}
    boolean isSpectator(){return false;}
    ServerPlayer getGameProfile(){return this;}
    String getName(){return "Alex";}
}
class Mth {
    static int clamp(int n,int a,int b){return Math.max(a,Math.min(b,n));}
}
class TestMethods {
    public static void main(String[] args){
        var player=new ServerPlayer();
        for(int count:new int[]{0,1,33,64,97}){
            player.tickCount+=10;
            player.inventoryMenu.count=count;
            String expected=count==0?"快捷栏第一格为空":"快捷栏第一格 · "+Math.min(64,count)+" 件（上限 64）";
            if(Flows.key(player,82)!=1 || !expected.equals(player.shown))throw new AssertionError(player.shown);
        }
        System.out.println("PASS: empty slot, counts, clamp, boolean and void calls");
    }
}
"""
work = root / "method-test"
work.mkdir(exist_ok=True)
(work / "Flows.java").write_text(code + test, "utf8")
subprocess.run([bin_dir/"javac.exe", "-encoding", "UTF-8", "Flows.java"], cwd=work, check=True)
subprocess.run([bin_dir/"java.exe", "TestMethods"], cwd=work, check=True)
