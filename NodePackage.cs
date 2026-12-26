using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ModForgeStudio;

internal sealed class NodePackage
{
    public required int Version { get; init; }
    public required List<Behavior> Functions { get; init; }
    public required List<FlowVariable> Variables { get; init; }

    static string Unique(string name, HashSet<string> used, int max, string separator)
    {
        if (used.Add(name)) return name;
        for (int i = 2; ; i++)
        {
            string suffix = separator + i;
            var prefix = name[..Math.Min(name.Length, max - suffix.Length)];
            if (char.IsHighSurrogate(prefix[^1])) prefix = prefix[..^1];
            if (used.Add(prefix + suffix)) return prefix + suffix;
        }
    }

    // Keep the trigger in place. All outgoing paths move together into one definition.
    public static Behavior Extract(ModProject project, Behavior source)
    {
        if (source.IsFunction || !source.Enabled || project.Behaviors.Count >= 32)
            throw new InvalidDataException("请选中已启用的事件，并为新函数保留一个位置。");
        source.Check(true);
        if (source.Nodes.Any(n => n.Kind is NodeKind.Ore or NodeKind.Logs or NodeKind.Chain))
            throw new InvalidDataException("当前不能封装依赖方块信息的节点，请把它们留在方块事件中。");
        var fn = JsonSerializer.Deserialize<Behavior>(JsonSerializer.Serialize(source))!;
        var label = source.Name.Length <= 59 ? source.Name + " · 步骤" : source.Name;
        fn.Name = Unique(label, project.Behaviors.Select(b => b.Name).ToHashSet(), 64, " ");
        fn.Entry.Kind = NodeKind.Function;
        if (fn.Nodes.Any(n => n.Data == fn.Entry.Id || n.Arguments.Any(a => a.Source == fn.Entry.Id))) fn.Input = Pin.Player;
        fn.Entry.Target = Enumerable.Range(1, 33).First(i => project.Function(i) == null);
        Capture(project, fn);
        var entry = source.Entry;
        var call = new FlowNode
        {
            Id = entry.Next!.Value,
            Kind = NodeKind.Call,
            Target = fn.Entry.Target,
            Data = fn.Input == Pin.Player ? entry.Id : null,
            X = Math.Min(4000, entry.X + 240),
            Y = entry.Y
        };
        source.Nodes = [entry, call];
        project.Behaviors.Add(fn);
        return fn;
    }

    static NodePackage Capture(ModProject project, Behavior root)
    {
        var functions = new List<Behavior>();
        void Visit(Behavior fn)
        {
            if (functions.Contains(fn)) return;
            functions.Add(fn);
            foreach (var call in fn.Nodes.Where(n => n.Kind == NodeKind.Call))
                Visit(project.Function(call.Target) ?? throw new InvalidDataException("缺少被调用的函数。"));
        }
        Visit(root);
        var nodes = functions.SelectMany(b => b.Nodes).ToList();
        var variables = project.Variables.Where(v => nodes.Any(n =>
            n.UsesVariable && n.Variable == v.Name || n.Kind == NodeKind.Message && n.Text.Contains("{" + v.Name + "}"))).ToList();
        var package = new NodePackage { Version = 4, Functions = functions, Variables = variables };
        package.Validate();
        return package;
    }

    void Validate()
    {
        if (Version is not (1 or 2 or 3 or 4) || Functions == null || Functions.Count is < 1 or > 32 || Variables == null)
            throw new InvalidDataException("节点文件版本或内容无效。");
        var temporary = new ModProject { Behaviors = Functions, Variables = Variables, Items = [] };
        temporary.Validate();
        foreach (var fn in Functions)
        {
            if (!fn.IsFunction || !fn.Enabled) throw new InvalidDataException("只能保存已启用的自定义函数。");
            fn.Check(true);
        }
        temporary.ValidateSymbols(true, library: true);
    }

    const int Limit = 4_000_000;
    public static void Save(ModProject project, Behavior root, string file)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(Capture(project, root), ModProject.Json);
        if (bytes.Length > Limit) throw new InvalidDataException("节点文件超过 4 MB。");
        var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllBytes(temp, bytes); File.Move(temp, file, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public static Behavior Import(ModProject project, string file)
    {
        if (new FileInfo(file).Length > Limit) throw new InvalidDataException("节点文件超过 4 MB。");
        NodePackage data;
        try { data = JsonSerializer.Deserialize<NodePackage>(File.ReadAllBytes(file)) ?? throw new InvalidDataException("节点文件为空。"); }
        catch (JsonException ex) { throw new InvalidDataException("无法识别节点文件，请选择有效的 .mfn 文件。", ex); }
        data.Validate();
        if (project.Behaviors.Count + data.Functions.Count > 32 || project.Variables.Count + data.Variables.Count > 32)
            throw new InvalidDataException("导入后将超过 32 个行为或 32 个变量。");
        var names = project.Behaviors.Select(b => b.Name).ToHashSet();
        var variables = project.Variables.Select(v => v.Name).ToHashSet();
        var rename = new Dictionary<string, string>();
        foreach (var v in data.Variables)
        {
            var original = v.Name;
            v.Name = Unique(original, variables, 24, "_");
            rename.Add(original, v.Name);
        }
        int next = 1;
        var ids = new Dictionary<int, int>();
        foreach (var fn in data.Functions)
        {
            while (project.Function(next) != null) next++;
            ids.Add(fn.Entry.Target, next++);
            fn.Name = Unique(fn.Name, names, 64, " ");
        }
        foreach (var node in data.Functions.SelectMany(b => b.Nodes))
        {
            if (node.Kind is NodeKind.Function or NodeKind.Call) node.Target = ids[node.Target];
            if (node.UsesVariable) node.Variable = rename[node.Variable];
            if (node.Kind == NodeKind.Message)
                node.Text = Regex.Replace(node.Text, @"\{([a-z][a-z0-9_]{0,23})\}", m =>
                    rename.TryGetValue(m.Groups[1].Value, out var name) ? "{" + name + "}" : m.Value);
        }
        data.Validate();
        project.Behaviors.AddRange(data.Functions);
        project.Variables.AddRange(data.Variables);
        return data.Functions[0];
    }
}
