import java.io.*;
import java.nio.file.*;
import java.util.*;
import java.util.jar.*;
import java.util.zip.*;
import org.objectweb.asm.*;


// Read class metadata without loading game classes or executing static initializers.
public class ApiIndex extends ClassVisitor {
    String source,owner;
    PrintWriter table;
    ApiIndex(String source,PrintWriter table){super(Opcodes.ASM9);this.source=source;this.table=table;}
    static String dotted(String s){return s==null?"":s.replace('/','.');}
    static String mods(int a,boolean method){
        String m=java.lang.reflect.Modifier.toString(a & (method ? 0xd3f : 0x5df));
        if((a&7)==0)m="package "+m;
        if((a&4096)!=0)m+=" synthetic";
        if(method&&(a&64)!=0)m+=" bridge";
        if(method&&(a&128)!=0)m+=" varargs";
        if((a&Opcodes.ACC_DEPRECATED)!=0)m+=" deprecated";
        return m.trim();
    }
    void row(String kind,String name,String access,String args,String result,String desc,String sig,String extra){
        table.println(String.join("\t",source,owner,kind,name,access,args,result,desc,sig==null?"":sig,extra));
    }
    public void visit(int v,int a,String n,String sig,String parent,String[] interfaces){
        owner=dotted(n);
        String kind=(a&8192)!=0?"注解":(a&512)!=0?"接口":(a&16384)!=0?"枚举":(a&65536)!=0?"记录":"类";
        row(kind,owner.substring(owner.lastIndexOf('.')+1),mods(a&~32,false),"",dotted(parent),"L"+n+";",sig,dotted(String.join(", ",interfaces)));
    }
    public FieldVisitor visitField(int a,String n,String d,String sig,Object value){
        row("字段",n,mods(a,false),"",Type.getType(d).getClassName(),d,sig,"");
        return null;
    }
    public RecordComponentVisitor visitRecordComponent(String n,String d,String sig){
        row("记录组件",n,"", "",Type.getType(d).getClassName(),d,sig,"");
        return null;
    }
    public MethodVisitor visitMethod(int a,String n,String d,String sig,String[] exceptions){
        var types=Type.getArgumentTypes(d);
        String kind=n.equals("<init>")?"构造器":n.equals("<clinit>")?"静态初始化":"方法";
        return new MethodVisitor(Opcodes.ASM9){
            String[] names=new String[types.length];
            int index;
            public void visitParameter(String name,int flags){if(index<names.length)names[index++]=name;}
            public void visitLocalVariable(String name,String desc,String signature,Label start,Label end,int slot){
                int s=(a&8)==0?1:0;
                for(int i=0;i<types.length;i++){
                    if(s==slot&&names[i]==null&&desc.equals(types[i].getDescriptor()))names[i]=name;
                    s+=types[i].getSize();
                }
            }
            public void visitEnd(){
                StringJoiner args=new StringJoiner(", ");
                for(int i=0;i<types.length;i++)args.add(types[i].getClassName()+" "+(names[i]==null?"arg"+i:names[i]));
                row(kind,n,mods(a,true),args.toString(),Type.getReturnType(d).getClassName(),d,sig,exceptions==null?"":dotted(String.join(", ",exceptions)));
            }
        };
    }
    public static void main(String[] args)throws Exception{
        try(var out=new PrintWriter(new BufferedWriter(new OutputStreamWriter(new GZIPOutputStream(Files.newOutputStream(Path.of(args[0]))),java.nio.charset.StandardCharsets.UTF_8)))){
            for(int i=1;i<args.length;i+=2){
                var visitor=new ApiIndex(args[i],out);
                int count=0;
                try(var jar=new JarFile(args[i+1])){
                    for(var e:Collections.list(jar.entries()))if(e.getName().endsWith(".class")){
                        try(var in=jar.getInputStream(e)){new ClassReader(in).accept(visitor,ClassReader.SKIP_FRAMES);}
                        count++;
                    }
                }
                System.out.println(args[i]+" classes: "+count);
            }
            if(out.checkError())throw new IOException("Index write failed");
        }
    }
}
