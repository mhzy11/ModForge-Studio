using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ModForgeStudio;

public partial class BlueprintView : UserControl
{
    ModProject project = null!;
    Behavior? flow;
    FlowNode? pin;
    FlowNode? selected, source, drag;
    bool locked, negative, panning;
    Point start;
    double scale = 1, offsetX, offsetY;
    const int WidthCard = 184, HeightCard = 116;
    const string Help = "圆点连接执行流程   ·   方块连接同类型数据   ·   右键断开";
    public event Action? Changed;
    string numberError = "";
    public string Problem => numberError != "" ? numberError : InputError.Text;
    static Brush ColorOf(string value) => (Brush)new BrushConverter().ConvertFromString(value)!;
    static Brush Tint(FlowNode n) => ColorOf(n.UsesVariable ? "#80B8FF" : n.Kind is NodeKind.Call or NodeKind.Function ? "#F399CF" : n.Event ? "#FF9957" : n.Condition ? "#65D6CC" : "#B29AFF");
    static Visibility VisibleIf(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
    public BlueprintView() { InitializeComponent(); }

    public void Bind(ModProject p)
    {
        project = p;
        numberError = "";
        InputError.Text = "";
        ShowFlow(p.Behaviors.FirstOrDefault());
    }
    void RefreshList()
    {
        locked = true;
        Flows.ItemsSource = project.Behaviors;
        Flows.Items.Refresh();
        Flows.SelectedItem = flow;
        FlowCount.Text = project.Behaviors.Count.ToString();
        locked = false;
    }
    void ShowFlow(Behavior? next)
    {
        pin = null; flow = next;
        source = null;
        drag = null;
        selected = null;
        RefreshList();
        Inspector.Visibility = VisibleIf(flow != null);
        Empty.Visibility = VisibleIf(flow == null);
        Cards.Children.Clear();
        Wires.Children.Clear();
        Tip.Text = Help;
        ShowLibrary(group);
        PathLabel.Text = "事件蓝图";
        if (flow == null) return;
        locked = true;
        FlowName.Text = flow.Name;
        locked = false;
        FlowLabel.Text = flow.IsFunction ? "函数名称" : "行为名称";
        DeleteFlow.Content = flow.IsFunction ? "删除函数" : "删除行为";
        SelectNode(flow.Nodes.FirstOrDefault(n => n.Kind == NodeKind.Chain) ?? flow.Entry);
        FitBoard();
    }
    void SelectFlow(object sender, SelectionChangedEventArgs e)
    {
        if (locked || Flows.SelectedItem is not Behavior next || flow == next) return;
        if (Problem != "") { RefreshList(); return; }
        ShowFlow(next);
    }
    void Check()
    {
        if (flow == null) return;
        PathLabel.Text = flow.Name + (flow.IsFunction ? "    /    自定义节点" : "    /    事件蓝图");
        EnabledButton.Content = flow.Enabled ? "●  已启用" : "○  已停用";
        EnabledButton.Foreground = ColorOf(flow.Enabled ? "#72DFB4" : "#B6BCC6");
        Counts.Text = $"{flow.Nodes.Count} 个节点   ·   {flow.Nodes.Sum(n => (n.Next != null ? 1 : 0) + (n.Otherwise != null ? 1 : 0))} 条连线";
        try
        {
            flow.Check(true);
            project.ValidateSymbols(true);
            CheckText.Text = flow.Enabled ? "✓  节点连接有效" : "此行为将从构建中排除";
            CheckText.Foreground = EnabledButton.Foreground;
        }
        catch (InvalidDataException ex) { CheckText.Text = ex.Message; CheckText.Foreground = ColorOf("#FFAC76"); }
    }
    void Edited() { Changed?.Invoke(); Check(); }
    void NewFlow(object sender, RoutedEventArgs e)
    {
        if (Problem != "") return;
        var menu = new ContextMenu { PlacementTarget = (Button)sender, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        void Option(string text, Func<Behavior> factory)
        {
            var mi = new MenuItem { Header = text };
            mi.Click += (_, _) => Create(factory());
            menu.Items.Add(mi);
        }
        Option("事件  ·  按键按下", () => Blank(NodeKind.KeyPressed));
        Option("事件  ·  方块破坏后", () => Blank(NodeKind.BlockBroken));
        Option("事件  ·  玩家刻", () => Blank(NodeKind.PlayerTick));
        Option("事件  ·  玩家加入", () => Blank(NodeKind.Joined));
        menu.Items.Add(new Separator());
        Option("模板  ·  连锁采集", Behavior.Vein);
        Option("模板  ·  入服欢迎", Behavior.Welcome);
        menu.IsOpen = true;
    }
    static Behavior Blank(NodeKind kind) => new() { Name = FlowNode.Label(kind), Nodes = [new() { Id = 1, Kind = kind, X = 52, Y = 85 }] };
    void Create(Behavior b)
    {
        if (project.Behaviors.Count >= 32) { Tip.Text = "每个项目最多支持 32 个行为。"; return; }
        var name = b.Name;
        if (b.IsFunction)
        {
            int target = 1;
            while (project.Function(target) != null) target++;
            b.Entry.Target = target;
        }
        if (b.Entry.Kind == NodeKind.KeyPressed)
        {
            var used = project.Behaviors.Where(x => x.Entry.Kind == NodeKind.KeyPressed).Select(x => x.Entry.Key);
            b.Entry.Key = Enumerable.Range(65, 26).Prepend(82).Except(used).FirstOrDefault(82);
        }
        int index = 2;
        while (project.Behaviors.Any(x => x.Name == b.Name)) b.Name = name + " " + index++;
        project.Behaviors.Add(b);
        ShowFlow(b);
        Edited();
    }
    void Toggle(object sender, RoutedEventArgs e)
    {
        if (flow == null) return;
        flow.Enabled = !flow.Enabled;
        RefreshList(); Edited();
    }
    void RemoveFlow(object sender, RoutedEventArgs e)
    {
        if (flow == null) return;
        if (flow.IsFunction && project.Behaviors.SelectMany(b => b.Nodes).Any(n => n.Kind == NodeKind.Call && n.Target == flow.Entry.Target))
        { Tip.Text = "请先移除引用这个函数的调用节点。"; return; }
        if (project.Items.Count == 0 && project.Behaviors.Count == 1) { Tip.Text = "请先添加其他行为或物品。"; return; }
        if (MessageBox.Show(Window.GetWindow(this), $"删除「{flow.Name}」及其所有节点？", "行为与函数", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        project.Behaviors.Remove(flow);
        Bind(project); Edited();
    }
    void Rename(object sender, TextChangedEventArgs e)
    {
        if (locked || flow == null) return;
        if (!ModProject.ValidName(FlowName.Text)) { InputError.Text = "请输入行为名称。"; return; }
        flow.Name = FlowName.Text;
        InputError.Text = selected?.Kind == NodeKind.Message && string.IsNullOrWhiteSpace(Message.Text) ? "请输入提示文字。" : numberError;
        RefreshList(); ShowLibrary(group); Edited(); Draw();
    }
    void EditMessage(object sender, TextChangedEventArgs e)
    {
        if (locked || selected == null) return;
        if (string.IsNullOrWhiteSpace(Message.Text) || Message.Text.Any(char.IsControl))
        { InputError.Text = "名称和提示文字不能为空或包含控制符。"; return; }
        InputError.Text = "";
        if (!ModProject.ValidName(FlowName.Text)) InputError.Text = "请输入行为名称。";
        selected.Text = Message.Text;
        Edited(); Draw();
    }
    void ToggleDiagonal(object sender, RoutedEventArgs e)
    {
        if (selected == null) return;
        if (Problem != "") return;
        selected.Diagonal = !selected.Diagonal;
        Edited(); SelectNode(selected);
    }
    void ChangeAmount(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (locked || selected == null) return;
        selected.Amount = (int)Amount.Value;
        Number.Text = selected.Amount.ToString();
        Edited(); Draw();
    }

    void SelectNode(FlowNode n)
    {
        if (flow == null) return;
        selected = n;
        locked = true;
        NodeTitle.Text = n.Kind == NodeKind.Call ? project.Function(n.Target)?.Name ?? n.Title : n.Title;
        NodeTitle.Foreground = Tint(n);
        Description.Text = n.Kind switch
        {
            NodeKind.BlockBroken => "玩家成功破坏方块后触发。连锁采集产生的破坏不会重复触发本模组。",
            NodeKind.Joined => "玩家进入服务器或单人世界后触发。",
            NodeKind.Sneaking => "潜行时走“是”分支，否则走“否”分支。",
            NodeKind.Survival => "仅生存模式走“是”分支。",
            NodeKind.Ore => "检查原版矿石、远古残骸和 c:ores 标签。不会把普通石头当作矿石。",
            NodeKind.Logs => "检查被破坏方块是否带有 minecraft:logs 标签。",
            NodeKind.Chain => "在生存模式采集相邻的同种方块，按工具消耗耐久。不会跨未加载区块或采集方块实体。",
            NodeKind.Message => "操作栏提示支持 {player}、{count} 、{变量名} 和整数输入 {value}。开关显示为 0 或 1。",
            NodeKind.Each => "上方逐项执行，分支末端自动进入下一格。下方完成分支只执行一次。彩色方块连接数据，右键输入断开。",
            NodeKind.MergeOne => "把当前堆移入前方兼容的未满堆叠，输出移动数量。",
            NodeKind.NonEmpty => "输入物品堆，数量非零时走是分支。",
            NodeKind.Stackable => "判断此物品堆能否堆叠。",
            NodeKind.Return => "将输入作为函数结果，结束本次调用。",
            NodeKind.StackCount => "输出物品堆当前数量。",
            NodeKind.Positive => "输入整数大于零时走是分支。",
            NodeKind.Number => "输出下方设置的整数。",
            NodeKind.KeyPressed => "在游戏中或打开玩家背包时按一次触发。聊天、容器、可见的配方书和组合键不会触发。",
            NodeKind.Function => "设置输入和输出类型。入口方块提供参数，有输出时需在每条结束路径放置返回结果。",
            NodeKind.Call => "运行选中的函数，再沿连线继续。不能递归调用。",
            NodeKind.BagRead => "复制指定范围到本次事件的工作区。读取会替换上一次的副本。",
            NodeKind.BagMerge => "只合并物品和组件相同的可堆叠物品，空格移到末尾。需要先读取。",
            NodeKind.BagOrder => "排列工作区的物品，空格移到末尾。可单独使用，无需先合并。",
            NodeKind.BagWrite => "将工作区写回并同步，随后清空工作区。原背包发生变化或状态不安全时终止本次执行。",
            NodeKind.SortBag => "仅整理主背包 27 格。保留快捷栏、装备和副手。只有物品与组件都一致时才能堆叠。",
            NodeKind.CanSort => "检查玩家存活、未打开外部容器且光标为空。排除创造和旁观模式。",
            NodeKind.HasSpace => "检查主背包的 27 个格子中是否至少有一个空位。",
            NodeKind.HandEmpty => "检查主手是否未持有物品。",
            NodeKind.HealthBelow => "比较当前生命值，1 颗心对应 2 点。",
            NodeKind.Set => "覆盖变量的当前值。开关接受 0 或 1。",
            NodeKind.Add => "在整数变量上累加指定值。负数表示减法。",
            NodeKind.Compare => "比较变量与给定数值，结果决定走是或否分支。",
            NodeKind.Flip => "反转开关变量的当前值。",
            NodeKind.PlayerTick => "在服务端每隔指定游戏刻执行一次，跳过死亡和旁观玩家。",
            _ => JavaNodes.Specs.TryGetValue(n.Kind, out var spec) ? spec.Java + "\n" + spec.Help : "为触发事件的玩家增加经验值。"
        };
        if (n.Method is JavaMethod api) Description.Text = api.Owner + "." + api.Name + "\n" + (api.Static ? "静态" : "实例") + "  →  " + api.Result;
        ShowParameters(n);
        Numeric.Visibility = VisibleIf(n.Kind is NodeKind.PlayerTick or NodeKind.Chain or NodeKind.Experience or NodeKind.HealthBelow);
        ValueLabel.Text = n.Kind == NodeKind.PlayerTick ? "间隔（刻）" : n.Kind == NodeKind.Chain ? "额外采集上限" : n.Kind == NodeKind.HealthBelow ? "生命值阈值" : "经验值";
        Amount.Value = n.Amount; Number.Text = n.Amount.ToString();
        Adjacency.Visibility = VisibleIf(n.Kind == NodeKind.Chain);
        Adjacency.Content = n.Diagonal ? "26 邻域  ·  含斜角   ⇄" : "6 邻域  ·  仅共面   ⇄";
        MessageProps.Visibility = VisibleIf(n.Kind == NodeKind.Message);
        Message.Text = n.Text;
        RemoveButton.Visibility = VisibleIf(!n.Event);
        Connections.Children.Clear();
        void Link(bool no)
        {
            var target = flow.Nodes.FirstOrDefault(x => x.Id == (no ? n.Otherwise : n.Next));
            var b = new Button { Content = (n.Kind == NodeKind.Each ? (no ? "完成" : "逐项") : n.Condition ? (no ? "否" : "是") : "执行") + "   →   " + (target?.Title ?? "结束"), Style = (Style)FindResource("Solid"), Margin = new Thickness(0, 7, 0, 0), ToolTip = "点击连接到其他节点，右键断开" };
            b.Click += (_, _) => Begin(n, no);
            b.MouseRightButtonDown += (_, e) => { e.Handled = true; Disconnect(n, no); };
            Connections.Children.Add(b);
        }
        if (n.Kind != NodeKind.Return) Link(false); if (n.Condition) Link(true);
        locked = false;
        Check(); Draw();
    }
    void Add(object sender, RoutedEventArgs e) => Insert((NodeKind)((Button)sender).Tag);
    public bool CanInsertMethod => flow != null && Problem == "" && flow.Nodes.Count < 64;
    internal void InsertMethod(JavaMethod method) => Insert(NodeKind.Method, method: method);
    static int CardHeight(FlowNode n) => HeightCard + n.Arguments.Count * 24;
    void Insert(NodeKind kind, Behavior? fn = null, Point? position = null, JavaMethod? method = null)
    {
        if (flow == null) { Tip.Text = "请先新建一个全局行为。"; return; }
        if (Problem != "") return;
        if (flow.Nodes.Count >= 64) { Tip.Text = "单个行为最多 64 个节点。"; return; }

        var prev = source ?? selected!;
        bool no = source != null && negative;
        int id = 1;
        while (flow.Nodes.Any(n => n.Id == id)) id++;
        var node = new FlowNode { Kind = kind, Id = id, X = Math.Min(prev.X + 236, 3950), Y = prev.Y };
        if (method != null)
        {
            var fresh = method.Create(); node.MethodKey = method.Key; node.Arguments = fresh.Arguments;
            if (method.Inputs.Length > 0 && MethodCatalog.All.Accepts(project, flow, prev, method.Inputs[0].Type))
                node.Arguments[0].Source = prev.Id;
        }
        if (JavaNodes.Specs.GetValueOrDefault(kind)?.DefaultId is string initial) node.Text = initial;
        if (node.UsesVariable)
        {
            var variable = Compatible(node).FirstOrDefault();
            if (variable == null) { Tip.Text = "请先在变量管理里添加对应类型的变量。"; return; }
            node.Variable = variable.Name;
            node.Value = kind == NodeKind.Add ? 1 : 0;
        }
        if (kind == NodeKind.Call)
        {
            fn ??= project.Behaviors.FirstOrDefault(b => b.IsFunction && b != flow);
            if (fn == null) { Tip.Text = "请先创建一个可调用的自定义函数。"; return; }
            node.Target = fn.Entry.Target;
            if (position is Point p)
            {
                node.X = (int)Math.Clamp(p.X - WidthCard / 2, 0, 4000);
                node.Y = (int)Math.Clamp(p.Y - HeightCard / 2, 0, 2600);
            }
        }
        for (int i = 0; flow.Nodes.Any(n => Math.Abs(n.X - node.X) < 200 && node.Y < n.Y + CardHeight(n) + 16 && node.Y + CardHeight(node) + 16 > n.Y); i++)
        { node.X = 42 + i % 5 * 236; node.Y = 55 + i / 5 * 160; }
        flow.Nodes.Add(node);
        if (prev.Kind != NodeKind.Return && (source != null || prev.Next == null)) flow.Connect(prev, no, node.Id);
        EndLink(); SelectNode(node); Edited(); FitBoard();
    }
    void RemoveNode(object sender, RoutedEventArgs e)
    {
        if (flow == null || selected == null || selected.Event || Problem != "") return;
        flow.Remove(selected);
        EndLink(); SelectNode(flow.Entry); Edited();
    }
    void Begin(FlowNode n, bool no)
    {
        if (Problem != "") return;
        pin = null; source = n; negative = no;
        SelectNode(n);
        Tip.Text = "从「" + n.Title + "」" + (n.Condition ? (no ? "否" : "是") : "") + "连接  ·  点击目标节点，或从节点库添加   ·   右键取消";
    }
    void Disconnect(FlowNode n, bool no)
    {
        if (flow == null || Problem != "") return;
        flow.Connect(n, no, null);
        EndLink(); SelectNode(n); Edited();
    }
    void EndLink() { pin = null; source = null; Tip.Text = Help; }
    void Abort(object sender, MouseButtonEventArgs e) { EndLink(); Draw(); }
    void ClickNode(FlowNode n, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (flow == null || Problem != "") return;
        if (source != null)
        {
            try { flow.Connect(source, negative, n.Id); EndLink(); SelectNode(n); Edited(); }
            catch (InvalidDataException ex) { EndLink(); Tip.Text = ex.Message; Draw(); }
            return;
        }
        SelectNode(n);
        if (e.ClickCount == 2 && n.Kind == NodeKind.Call && project.Function(n.Target) is Behavior target)
        { ShowFlow(target); return; }
        drag = n; start = e.GetPosition(Stage);
        Stage.CaptureMouse();
    }
    void Pan(object sender, MouseButtonEventArgs e)
    {
        if (source != null) { EndLink(); Draw(); return; }
        panning = true; start = e.GetPosition(Stage); Stage.CaptureMouse();
    }
    void FinishDrag(object sender, MouseButtonEventArgs e)
    {
        drag = null; panning = false; Stage.ReleaseMouseCapture();
    }
    void Move(object sender, MouseEventArgs e)
    {
        if (!Stage.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
        var point = e.GetPosition(Stage);
        var delta = point - start;
        start = point;
        if (panning) { offsetX += delta.X; offsetY += delta.Y; ApplyTransform(); }
        else if (drag != null)
        {
            drag.X = Math.Clamp(drag.X + (int)Math.Round(delta.X / scale), 0, 4000);
            drag.Y = Math.Clamp(drag.Y + (int)Math.Round(delta.Y / scale), 0, 2600);
            foreach (FrameworkElement element in Cards.Children)
                if (element.Tag == drag) { Canvas.SetLeft(element, drag.X); Canvas.SetTop(element, drag.Y); }
            DrawWires(); Edited();
        }
    }
    void ApplyTransform()
    {
        Transform.Matrix = new Matrix(scale, 0, 0, scale, offsetX, offsetY);
        ZoomText.Text = $"{Math.Round(scale * 100)}%";
    }
    void FitBoard()
    {
        if (flow == null || Stage.ActualWidth < 2 || Stage.ActualHeight < 2) return;
        int left = flow.Nodes.Min(n => n.X), top = flow.Nodes.Min(n => n.Y);
        double w = flow.Nodes.Max(n => n.X) + WidthCard - left, h = flow.Nodes.Max(n => n.Y + CardHeight(n)) - top;
        scale = Math.Clamp(Math.Min((Stage.ActualWidth - 94) / w, (Stage.ActualHeight - 96) / h), .08, 1.14);
        offsetX = (Stage.ActualWidth - w * scale) / 2 - left * scale;
        offsetY = (Stage.ActualHeight - h * scale) / 2 - top * scale;
        ApplyTransform();
    }
    void StageChanged(object sender, SizeChangedEventArgs e) => FitBoard();
    void Fit(object sender, RoutedEventArgs e) => FitBoard();
    void Zoom(double ratio, Point? cursor = null)
    {
        var pivot = cursor ?? new Point(Stage.ActualWidth / 2, Stage.ActualHeight / 2);
        var next = Math.Clamp(scale * ratio, .08, 2);
        offsetX = pivot.X - (pivot.X - offsetX) * next / scale;
        offsetY = pivot.Y - (pivot.Y - offsetY) * next / scale;
        scale = next; ApplyTransform();
    }
    void Smaller(object sender, RoutedEventArgs e) => Zoom(.85);
    void Larger(object sender, RoutedEventArgs e) => Zoom(1.15);
    void Wheel(object sender, MouseWheelEventArgs e) => Zoom(e.Delta > 0 ? 1.1 : 1 / 1.1, e.GetPosition(Stage));

    static int PortY(FlowNode n, bool no) => n.Condition ? (no ? 94 : 64) : 78;
    static Brush PinColor(Pin type) => ColorOf(type switch { Pin.Living => "#FA8984", Pin.Item => "#ECAF78", Pin.Resource => "#8BAFFF", Pin.Enchantments => "#B290FF", Pin.IntList => "#4CDDC3", Pin.Effect => "#E678FF", Pin.Int => "#94DF8B", Pin.Stack => "#FBCD68", Pin.Bag => "#66D7FC", _ => "#F399CF" });
    void DrawWires()
    {
        Wires.Children.Clear();
        if (flow == null) return;
        foreach (var dst in flow.Nodes)
            foreach (int port in Enumerable.Range(-2, dst.Arguments.Count + 2))
            {
                if (flow.Nodes.FirstOrDefault(x => x.Id == (port < 0 ? (port == -1 ? dst.Second : dst.Data) : dst.Arguments[port].Source)) is not FlowNode src) continue;
                var startPoint = new Point(src.X + WidthCard, src.Y + 19);
                var endPoint = new Point(dst.X, dst.Y + (port < 0 ? (port == -1 ? 44 : 19) : HeightCard + 11 + port * 24));
                var curve = new PathFigure { StartPoint = startPoint };
                if (endPoint.X > startPoint.X)
                    curve.Segments.Add(new BezierSegment(new(startPoint.X + 42, startPoint.Y), new(endPoint.X - 42, endPoint.Y), endPoint, true));
                else
                {
                    double y = dst.Y - 22;
                    curve.Segments.Add(new BezierSegment(new(startPoint.X + 32, startPoint.Y), new(startPoint.X + 32, y), new(startPoint.X, y), true));
                    curve.Segments.Add(new LineSegment(new(endPoint.X, y), true));
                    curve.Segments.Add(new BezierSegment(new(endPoint.X - 32, y), new(endPoint.X - 32, endPoint.Y), endPoint, true));
                }
                Wires.Children.Add(new System.Windows.Shapes.Path { Data = new PathGeometry([curve]), Stroke = PinColor(project.Out(flow, src)), StrokeThickness = 2, StrokeDashArray = new DoubleCollection { 4, 2 } });
            }
        foreach (var n in flow.Nodes)
            foreach (bool no in new[] { false, true })
            {
                var to = flow.Nodes.FirstOrDefault(x => x.Id == (no ? n.Otherwise : n.Next));
                if (to == null) continue;
                double x = n.X + WidthCard, y = n.Y + PortY(n, no), a = to.X, b = to.Y + 78;
                var geometry = new PathGeometry();
                var path = new PathFigure { StartPoint = new Point(x, y) };
                geometry.Figures.Add(path);
                if (n.Kind == NodeKind.Each && no && to.Y > n.Y + HeightCard && a < x)
                {
                    double outside = flow.Nodes.Where(k => k.Y >= n.Y && k.Y < to.Y).Max(k => k.X) + WidthCard + 44;
                    double mid = to.Y - 40;
                    path.Segments.Add(new BezierSegment(new(outside, y), new(outside, y), new(outside, y + 35), true));
                    path.Segments.Add(new LineSegment(new(outside, mid - 18), true));
                    path.Segments.Add(new QuadraticBezierSegment(new(outside, mid), new(outside - 18, mid), true));
                    path.Segments.Add(new LineSegment(new(a, mid), true));
                    path.Segments.Add(new BezierSegment(new(a - 38, mid), new(a - 38, b), new(a, b), true));
                }
                else if (a >= x + 20)
                {
                    var bend = Math.Max(25, (a - x) * .5);
                    path.Segments.Add(new BezierSegment(new(x + bend, y), new(a - bend, b), new(a, b), true));
                }
                else
                {
                    var mid = Math.Abs(n.Y - to.Y) > HeightCard ? (n.Y + to.Y + (n.Y < to.Y ? CardHeight(n) : CardHeight(to))) * .5 : Math.Max(n.Y + CardHeight(n), to.Y + CardHeight(to)) + 26;
                    path.Segments.Add(new BezierSegment(new(x + 38, y), new(x + 38, mid), new(x, mid), true));
                    path.Segments.Add(new LineSegment(new(a, mid), true));
                    path.Segments.Add(new BezierSegment(new(a - 38, mid), new(a - 38, b), new(a, b), true));
                }
                Wires.Children.Add(new System.Windows.Shapes.Path { Data = geometry, Stroke = no ? ColorOf("#EB908A") : Tint(n), StrokeThickness = 2.4 });
            }
    }
    void Draw()
    {
        Cards.Children.Clear(); DrawWires();
        if (flow == null) return;
        foreach (var node in flow.Nodes)
        {
            var tint = Tint(node);
            var content = new Canvas();
            var card = new Border
            {
                Tag = node,
                CornerRadius = new CornerRadius(9),
                Width = WidthCard,
                Height = CardHeight(node),
                Background = ColorOf("#232934"),
                BorderThickness = new Thickness(1.8),
                BorderBrush = selected == node ? tint : ColorOf("#485261"),
                Child = content,
                Cursor = Cursors.Hand
            };
            Canvas.SetLeft(card, node.X); Canvas.SetTop(card, node.Y);
            Cards.Children.Add(card);
            card.MouseLeftButtonDown += (_, e) => ClickNode(node, e);
            void Put(UIElement element, double x, double y)
            { Canvas.SetLeft(element, x); Canvas.SetTop(element, y); content.Children.Add(element); }
            void Caption(string text, double x, double y, double size, Brush color, double width)
            {
                Put(new TextBlock
                {
                    Text = text,
                    FontSize = size,
                    Foreground = color,
                    Width = width,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    FontWeight = size >= 14 ? FontWeights.SemiBold : FontWeights.Normal,
                    IsHitTestVisible = false
                }, x, y);
            }
            Put(new Border { Width = WidthCard - 4, Height = 36, CornerRadius = new CornerRadius(7, 7, 0, 0), Background = tint, Opacity = .13 }, 0, 0);
            Caption(node.Method != null ? (node.Method.Static ? "J   静态方法" : "J   实例方法") : node.UsesVariable ? "x   变量" : node.Kind is NodeKind.Call or NodeKind.Function ? "ƒ   函数" : node.Event ? "⚡  事件" : node.Condition ? "◆  条件" : "▶  动作", 12, 8, 13, tint, 115);
            Caption($"#{node.Id:00}", 142, 9, 12, tint, 39);
            var definition = node.Kind == NodeKind.Call ? project.Function(node.Target) : null;
            Caption(definition?.Name ?? node.Title, 15, 47, 16, Brushes.White, 136);
            Caption(definition != null ? $"双击编辑 · {definition.Nodes.Count - 1} 个步骤" : node.Summary, 15, 82, 12, ColorOf("#B4BDCB"), node.Condition ? 128 : 145);
            if (!node.Event) Put(new Ellipse { Width = 12, Height = 12, Fill = ColorOf("#CBD2DD"), Stroke = ColorOf("#202631"), StrokeThickness = 2 }, -8, 70);
            void Port(bool no)
            {
                int y = PortY(node, no) - 2;
                Brush color = no ? ColorOf("#EB908A") : tint;
                if (node.Condition) Caption(node.Kind == NodeKind.Each ? (no ? "完成" : "逐项") : no ? "否" : "是", node.Kind == NodeKind.Each ? 132 : 151, y - 9, 11, color, 38);
                bool linked = (no ? node.Otherwise : node.Next) != null || (source == node && negative == no);
                var port = new Border
                {
                    Background = Brushes.Transparent,
                    Width = 26,
                    Height = 26,
                    ToolTip = "点击连线，右键断开",
                    Child = new Ellipse { Width = 14, Height = 14, Stroke = color, StrokeThickness = 2.6, Fill = linked ? color : ColorOf("#161A20") }
                };
                Put(port, WidthCard - 15, y - 13);
                port.MouseLeftButtonDown += (_, e) => { e.Handled = true; Begin(node, no); };
                port.MouseRightButtonDown += (_, e) => { e.Handled = true; Disconnect(node, no); };
            }
            if (node.Kind != NodeKind.Return) Port(false); if (node.Condition) Port(true);
            void Socket(bool input, Pin type, bool second = false, int index = -1)
            {
                if (type == Pin.None) return;
                var argument = index < 0 ? null : node.Arguments[index];
                var spec = index < 0 ? null : node.Method!.Inputs[index];
                var color = PinColor(type);
                var box = new Border
                {
                    Width = 16,
                    Height = 16,
                    CornerRadius = new CornerRadius(3),
                    BorderThickness = new Thickness(2),
                    BorderBrush = color,
                    Background = (input ? (argument != null ? argument.Source != null : (second ? node.Second : node.Data) != null) : pin == node || flow.Nodes.Any(d => d.Data == node.Id || d.Second == node.Id || d.Arguments.Any(a => a.Source == node.Id))) ? color : ColorOf("#141920"),
                    ToolTip = spec?.Type ?? (!input ? node.Method?.Result : null) ?? (input ? (second ? "B · " : "A · ") : "") + ModProject.TypeLabel(type) + (input ? "输入 · 右键断开" : "输出 · 点击后选择输入")
                };
                Put(box, input ? -10 : WidthCard - 10, index >= 0 ? HeightCard + index * 24 + 1 : second ? 34 : 9);
                box.MouseLeftButtonDown += (_, e) =>
                {
                    e.Handled = true;
                    if (Problem != "") return;
                    if (!input) { EndLink(); pin = node; SelectNode(node); Tip.Text = "选择匹配的" + ModProject.TypeLabel(type) + "输入方块"; return; }
                    if (pin == null || pin == node || (spec != null ? !MethodCatalog.All.Accepts(project, flow, pin, spec.Type) : project.Out(flow, pin) != type)) { Tip.Text = "请先点击其他节点的同类型输出方块"; return; }
                    if (argument != null) argument.Source = pin.Id; else if (second) node.Second = pin.Id; else node.Data = pin.Id; EndLink(); SelectNode(node); Edited();
                };
                box.MouseRightButtonDown += (_, e) => { e.Handled = true; if (Problem != "") return; EndLink(); if (input) { if (argument != null) argument.Source = null; else if (second) node.Second = null; else node.Data = null; Edited(); } SelectNode(node); };
            }
            if (node.Method is JavaMethod method)
            {
                for (int i = 0; i < node.Arguments.Count; i++)
                {
                    var arg = method.Inputs[i]; var link = node.Arguments[i]; var type = MethodCatalog.Output(arg.Type);
                    Socket(true, type, index: i);
                    string value = link.Source != null ? "#" + link.Source : arg.Default != null ? link.Value : "待接";
                    Caption(arg.Label, 13, HeightCard + i * 24, 12, PinColor(type), 116);
                    Caption(value, 131, HeightCard + i * 24, 12, Brushes.White, 45);
                }
            }
            Socket(true, project.In(flow, node)); Socket(true, JavaNodes.Specs.GetValueOrDefault(node.Kind)?.B ?? Pin.None, true); Socket(false, project.Out(flow, node));
        }
    }
}
