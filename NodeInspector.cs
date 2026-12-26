using System.Windows;
using System.Windows.Controls;

namespace ModForgeStudio;

public partial class BlueprintView
{
    int group = 3;
    static readonly NodeKind[][] LibraryGroups = [
        [NodeKind.Each,NodeKind.NonEmpty,NodeKind.Stackable,NodeKind.MergeOne,NodeKind.StackCount,NodeKind.Positive,NodeKind.Number,NodeKind.Return,NodeKind.BagRead,NodeKind.BagMerge,NodeKind.BagOrder,NodeKind.BagWrite,NodeKind.Call,NodeKind.Message,NodeKind.Experience,NodeKind.Chain],
        [NodeKind.CanSort,NodeKind.HasSpace,NodeKind.HandEmpty,NodeKind.HealthBelow,NodeKind.Sneaking,NodeKind.Survival,NodeKind.Ore,NodeKind.Logs],
        [NodeKind.Set,NodeKind.Add,NodeKind.Flip,NodeKind.Compare],
        [NodeKind.Resource,NodeKind.IdEquals,NodeKind.AsLiving,NodeKind.MainHand,NodeKind.OffHand,NodeKind.ItemOf,NodeKind.ItemId,NodeKind.EntityId,NodeKind.LastTarget,NodeKind.TagTest,NodeKind.Enchants,NodeKind.Level,NodeKind.Effect,NodeKind.ApplyEffect],
        [NodeKind.NewList,NodeKind.Append,NodeKind.GetAt,NodeKind.Size,NodeKind.RandomInt,NodeKind.SlotIndex,NodeKind.SlotItem,NodeKind.Swap]
    ];
    void GroupClick(object sender, RoutedEventArgs e) => ShowLibrary(int.Parse((string)((Button)sender).Tag));
    void ShowLibrary(int index)
    {
        group = index;
        VariablesButton.Content = $"变量管理    ·    {project.Variables.Count}";
        var buttons = new[] { ActionGroup, ConditionGroup, VariableGroup, CustomGroup, ObjectGroup, ListGroup };
        for (int i = 0; i < buttons.Length; i++)
            buttons[i].Foreground = i == group ? ColorOf("#FFAA70") : ColorOf("#B4BDCB");
        Library.Children.Clear();
        CustomActions.Visibility = VisibleIf(index == 3);
        if (index == 3) { ShowCustom(); return; }
        foreach (var kind in LibraryGroups[index])
        {
            bool needsBlock = kind is NodeKind.Chain or NodeKind.Ore or NodeKind.Logs;
            var button = new Button
            {
                Content = FlowNode.Label(kind),
                Tag = kind,
                ToolTip = JavaNodes.Specs.GetValueOrDefault(kind)?.Java,
                Style = (Style)FindResource("NodeButton"),
                IsEnabled = flow != null && (!needsBlock || flow.Entry.Kind == NodeKind.BlockBroken)
            };
            button.Click += Add;
            Library.Children.Add(button);
        }
    }
    void NewFunction(object sender, RoutedEventArgs e)
    {
        if (Problem == "") Create(new Behavior { Name = "新函数", Nodes = [new() { Kind = NodeKind.Function, Id = 1, X = 42, Y = 55 }] });
    }
    void ManageVariables(object sender, RoutedEventArgs e)
    {
        if (Problem != "") return;
        var dialog = new VariableDialog(Window.GetWindow(this), project);
        dialog.ShowDialog();
        if (!dialog.Modified) return;
        ShowLibrary(group);
        if (selected != null) SelectNode(selected);
        Edited();
    }
    IEnumerable<FlowVariable> Compatible(FlowNode n) => project.Variables.Where(v =>
        n.Kind == NodeKind.Flip ? v.Flag : n.Kind != NodeKind.Add || !v.Flag);

    void ShowParameters(FlowNode n)
    {
        Parameters.Children.Clear();
        void Apply(Action update)
        {
            if (Problem != "") return;
            update(); RefreshList(); SelectNode(n); Edited();
        }
        Button ButtonFor(string label)
        {
            var button = new Button { Content = label, Style = (Style)FindResource("Solid"), Margin = new Thickness(0, 6, 0, 0) };
            Parameters.Children.Add(button);
            return button;
        }
        void Option(string label, Action action) => ButtonFor(label).Click += (_, _) => Apply(action);
        void Menu<T>(string label, IEnumerable<T> values, Func<T, string> display, Action<T> pick)
        {
            var b = ButtonFor(label + "   ▾");
            b.Click += (_, _) =>
            {
                var menu = new ContextMenu { PlacementTarget = b, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, MaxHeight = 360 };
                foreach (var v in values)
                {
                    var mi = new MenuItem { Header = new TextBlock { Text = display(v), Foreground = SystemColors.MenuTextBrush } };
                    mi.Click += (_, _) => Apply(() => pick(v));
                    menu.Items.Add(mi);
                }
                menu.IsOpen = true;
            };
        }
        if (flow == null) return;
        if (n.Kind == NodeKind.Function)
        {
            var types = Enum.GetValues<Pin>().Where(x => x != Pin.Java);
            Menu("输入   " + ModProject.TypeLabel(flow.Input), types, ModProject.TypeLabel, x => flow.Input = x);
            Menu("输出   " + ModProject.TypeLabel(flow.Output), types, ModProject.TypeLabel, x => flow.Output = x);
        }
        if (n.Method is JavaMethod method)
        {
            foreach (var index in Enumerable.Range(0, method.Inputs.Length))
            {
                var arg = method.Inputs[index]; var link = n.Arguments[index];
                Parameters.Children.Add(new TextBlock { Text = arg.Label, ToolTip = arg.Type, Style = (Style)FindResource("Caption") });
                var choices = flow.Nodes.Where(x => x != n && MethodCatalog.All.Accepts(project, flow, x, arg.Type)).ToList();
                Menu(link.Source == null ? "选择来源  ·  " + choices.Count : "#" + link.Source, choices, x => "#" + x.Id + "  " + x.Title, x => link.Source = x.Id);
                if (link.Source != null) Option("断开输入", () => link.Source = null);
                else if (arg.Default != null)
                {
                    if (arg.Type == "boolean") Option(link.Value + "   ⇄", () => link.Value = link.Value == "true" ? "false" : "true");
                    else
                    {
                        var valueBox = new TextBox { Text = link.Value, MaxLength = 512, Margin = new Thickness(0, 4, 0, 0) };
                        valueBox.TextChanged += (_, _) => { link.Value = valueBox.Text; Edited(); Draw(); };
                        Parameters.Children.Add(valueBox);
                    }
                }
            }
            return;
        }
        var type = project.In(flow, n);
        if (type != Pin.None || n.Data != null)
        {
            Menu(ModProject.TypeLabel(type) + " ← " + (n.Data == null ? "选择来源" : "#" + n.Data),
                flow.Nodes.Where(x => x != n && type != Pin.None && project.Out(flow, x) == type),
                x => "#" + x.Id + "  " + x.Title, x => n.Data = x.Id);
            if (n.Data != null) Option("断开数据", () => n.Data = null);
        }
        if (JavaNodes.Specs.GetValueOrDefault(n.Kind)?.B is Pin extra && extra != Pin.None)
        {
            Menu("B · " + ModProject.TypeLabel(extra) + " ← " + (n.Second == null ? "选择来源" : "#" + n.Second),
                flow.Nodes.Where(x => x != n && project.Out(flow, x) == extra), x => "#" + x.Id + "  " + x.Title, x => n.Second = x.Id);
            if (n.Second != null) Option("断开 B", () => n.Second = null);
        }
        if (n.Kind == NodeKind.Resource)
            ButtonFor("选择资源 ID…").Click += (_, _) =>
            {
                var chooser = new RegistryPicker(project, n.Text) { Owner = Window.GetWindow(this) };
                if (chooser.ShowDialog() == true) Apply(() => n.Text = chooser.Value);
            };
        if (n.Kind == NodeKind.BagRead) Option(n.Hotbar ? "含快捷栏 · 0–35" : "主背包 · 9–35", () => n.Hotbar = !n.Hotbar);
        if (n.Kind == NodeKind.KeyPressed)
        {
            Menu("绑定按键    " + (char)n.Key, Enumerable.Range(65, 26), k => ((char)k).ToString(), k => n.Key = k);
        }
        if (n.Kind == NodeKind.Call)
        {
            var target = project.Function(n.Target);
            Menu(target?.Name ?? "选择函数", project.Behaviors.Where(b => b.IsFunction && b != flow),
                b => b.Name + "   #" + b.Entry.Target, b => n.Target = b.Entry.Target);
            if (target != null) ButtonFor("打开函数   →").Click += (_, _) => { if (Problem == "") ShowFlow(target); };
        }
        if (n.Kind is NodeKind.SortBag or NodeKind.BagOrder)
        {
            if (n.Kind == NodeKind.SortBag) Option(n.Merge ? "合并堆叠   ·   开" : "合并堆叠   ·   关", () => n.Merge = !n.Merge);
            Option(n.ByCount ? "数量降序   ⇄" : "物品 ID 升序   ⇄", () => n.ByCount = !n.ByCount);
        }
        if (n.Kind != NodeKind.Number)
        {
            if (!n.UsesVariable) return;
            var v = project.Variables.FirstOrDefault(x => x.Name == n.Variable);
            Menu(v?.Name ?? "选择变量", Compatible(n), x => x.ToString(), x => { n.Variable = x.Name; if (x.Flag) n.Value = 0; });
            if (n.Kind == NodeKind.Flip) return;
            if (n.Kind == NodeKind.Compare) Menu("比较    " + FlowNode.Operators[n.Comparison], Enumerable.Range(0, 6), i => FlowNode.Operators[i], i => n.Comparison = i);
            if (v?.Flag == true) { Option(n.Value == 1 ? "真   ·   1" : "假   ·   0", () => n.Value = 1 - n.Value); return; }
        }
        Parameters.Children.Add(new TextBlock { Text = n.Kind == NodeKind.Add ? "增量（可为负数）" : "整数值", Style = (Style)FindResource("Caption") });
        var box = new TextBox { Text = n.Value.ToString(), MaxLength = 7 };
        box.TextChanged += (_, _) =>
        {
            if (!int.TryParse(box.Text, out int x) || x is < -999999 or > 999999)
            {
                numberError = "请输入 -999999 到 999999 之间的整数。";
                InputError.Text = numberError;
                return;
            }
            numberError = "";
            InputError.Text = ModProject.ValidName(FlowName.Text) ? "" : "请输入行为名称。";
            n.Value = x; Edited(); Draw();
        };
        Parameters.Children.Add(box);
    }
}
