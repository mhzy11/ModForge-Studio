import gzip,csv,collections,io,zipfile,pathlib
root=pathlib.Path('artifacts/API-1.21.1')
header=['来源','声明类型','种类','名称','修饰符','参数','返回值 / 字段类型 / 父类','JVM 描述符','泛型签名','异常 / 接口']
count=collections.Counter()
with gzip.open(root/'index.tsv.gz','rt',encoding='utf8') as src, (root/'Java-API.csv').open('w',encoding='utf-8-sig',newline='') as dest, (root/'Gameplay.csv').open('w',encoding='utf-8-sig',newline='') as game:
 out=csv.writer(dest);out.writerow(header)
 g=csv.writer(game);g.writerow(header)
 for line in src:
  row=line.rstrip('\r\n').split('\t')
  assert len(row)==10
  count[row[0],row[2]]+=1
  out.writerow(row)
  if row[1].split('.')[-1] in ('ServerPlayer','Player','LivingEntity','Entity','Item','ItemStack','Inventory','Enchantment','EnchantmentHelper','ItemEnchantments','Holder','Level','BlockState','MobEffectInstance','AbstractContainerMenu','Slot','Registry','ResourceLocation','RandomSource','TagKey'):g.writerow(row)
with (root/'Summary.csv').open('w',encoding='utf-8-sig',newline='') as f:
 w=csv.writer(f);w.writerow(['来源','类型','数量']);w.writerows((a,b,c) for (a,b),c in count.items())
with (root/'Registry.csv').open('w',encoding='utf-8-sig',newline='') as f:
 w=csv.writer(f);w.writerow(['类别','资源 ID'])
 for l in pathlib.Path('artifacts/Registry.txt').read_text('utf8').splitlines():w.writerow(['物品标签' if l.startswith('#') else '附魔' if l.startswith('@') else '物品',l.lstrip('#@')])
(root/'使用说明.txt').write_text('''Minecraft Java 1.21.1  本地声明索引
Java-API.csv 按来源和声明类列出三个 JAR 中全部 class 文件的直接声明，包含非公开成员、构造器、静态初始化块、记录组件和编译器生成项。
Gameplay.csv 是玩家、实体、背包、物品等常用类的子集。Registry.csv 是原版物品、物品标签及附魔 ID 速查表。Summary.csv 按来源计数。
Vanilla 是 Fabric Loom 的 Mojang 命名合并包。NeoForge 是包含游戏类的开发包，两者有重复。Fabric Loader 仅表示加载器本身，不包括 Fabric API。
查继承方法请沿父类和接口继续检索。参数名取自可用的参数表或局部变量表，缺失时用 arg 加序号。JVM 描述符区分重载。方法可见不代表适合在任意线程或游戏端调用。
本表不包含 JDK、第三方依赖、其他模组或运行时注入内容。表格索引不代表全部函数已可用作蓝图节点。
''','utf-8-sig')
with zipfile.ZipFile(root/'Java-API-1.21.1.zip','w',zipfile.ZIP_DEFLATED) as z:
 for f in [*root.glob('*.csv'),*root.glob('*.txt')]:z.write(f,f.name)
print(sum(count.values()))
