import sys,pathlib,subprocess,re
root=pathlib.Path(sys.argv[1])
jdk=pathlib.Path(sys.argv[2])/'bin'
base=pathlib.Path('tests/InventoryHarness.java').read_text('utf8').split('class InventoryHarness')[0]
base=base.replace('if(i<9','if(i<0').replace('class ServerPlayer {','''class ServerPlayer {
    Random rng=new Random();
    Random getRandom(){return rng;}''').replace('class ItemStack {','''class ItemStack {
    boolean is(ResourceLocation tag){return tag.id().equals("minecraft:enchantable/sharp_weapon") && (id.equals("axe")||id.equals("sword"));}
    ItemEnchantments getEnchantments(){return new ItemEnchantments(component);}''')
src=next(root.glob('sharp_shift-Fabric-*/src/main/java/studio/modforge/m_sharp_shift/Flows.java')).read_text('utf8')
src=re.sub(r'^(package |import net\.minecraft\.).*$','',src,flags=re.M).replace('net.minecraft.world.item.enchantment.ItemEnchantments','ItemEnchantments')
test="""
record ResourceLocation(String id){static ResourceLocation parse(String id){return new ResourceLocation(id);}}
class Registries {static Object ITEM=null;}
class TagKey {static ResourceLocation create(Object ignored,ResourceLocation id){return id;}}
record ItemEnchantments(String id){
    List<ItemEnchantments> entrySet(){return id.isEmpty()?List.of():List.of(this);}
    ItemEnchantments getKey(){return this;}
    boolean is(ResourceLocation key){return key.id().equals(id);}
    int getIntValue(){return 2;}
}
class ShiftTest {
    static void ok(boolean b){if(!b)throw new AssertionError();}
    static ItemStack item(String id,String ench){return new ItemStack(id,1,1,ench);}
    public static void main(String[] args){
        String sharp="minecraft:sharpness";
        int first=0,second=0;
        for(int i=0;i<512;i++){
            var p=new ServerPlayer();p.rng.setSeed(i*8719L);
            var inv=p.inventoryMenu;var s=inv.slots;
            s[0]=item("sword",sharp);s[35]=item("axe",sharp);
            s[4]=item("sword","minecraft:smite");s[5]=item("book",sharp);s[40]=item("sword",sharp);
            var before=inv.totals();
            Flows.key(p,82);
            ok(inv.sync==1 && before.equals(inv.totals()));
            ok(s[0].isEmpty()!=s[35].isEmpty());
            if(s[0].isEmpty())first++;else second++;
            ok(s[5].id.equals("book")&&s[4].component.equals("minecraft:smite")&&s[40].id.equals("sword"));
            int target=Integer.parseInt(p.message.substring(p.message.lastIndexOf(' ')+1));
            ok(target>0&&target<35&&s[target].component.equals(sharp)&&s[target].id.equals(s[0].isEmpty()?"sword":"axe"));
        }
        ok(first>0&&second>0);
        var p=new ServerPlayer();var inv=p.inventoryMenu;
        inv.slots[7]=item("book",sharp);
        Flows.key(p,82);ok(inv.sync==0&&!p.message.isEmpty());
        Arrays.fill(inv.slots,item("axe",sharp));
        String before=Arrays.toString(inv.slots);
        p.tickCount+=10;Flows.key(p,82);
        ok(inv.sync==0&&before.equals(Arrays.toString(inv.slots)));
        System.out.println("PASS: 512 random transfers, both candidates selected, empty and full guards");
    }
}
"""
work=root/'shift-test'
work.mkdir(exist_ok=True)
(work/'Flows.java').write_text(src+'\n'+base+'\n'+test,'utf8')
subprocess.run([jdk/'javac.exe','-encoding','UTF-8','Flows.java'],cwd=work,check=True)
subprocess.run([jdk/'java.exe','ShiftTest'],cwd=work,check=True)
