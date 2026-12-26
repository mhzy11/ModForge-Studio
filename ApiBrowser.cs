using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;

namespace ModForgeStudio;

internal sealed class ApiBrowser : Window
{
    readonly TextBox search = new() { Margin = new Thickness(0, 8, 0, 10) };
    readonly TextBlock status = new() { Margin = new Thickness(0, 10, 0, 0) };
    readonly DataGrid grid = new()
    {
        AutoGenerateColumns = false,
        IsReadOnly = true,
        EnableRowVirtualization = true,
        RowHeight = 29,
        Background = Brush("#171B22"),
        Foreground = Brush("#E6EDF5"),
        RowBackground = Brush("#20262F"),
        AlternatingRowBackground = Brush("#242C36"),
        GridLinesVisibility = DataGridGridLinesVisibility.None,
        HeadersVisibility = DataGridHeadersVisibility.Column,
        BorderThickness = new Thickness(0)
    };
    static SolidColorBrush Brush(string value) => (SolidColorBrush)new BrushConverter().ConvertFromString(value)!;
    readonly DispatcherTimer debounce = new() { Interval = TimeSpan.FromMilliseconds(260) };
    CancellationTokenSource? current;
    const int PageSize = 1500;
    int page;
    readonly Button previous = new() { Content = "上一页", IsEnabled = false };
    readonly Button next = new() { Content = "下一页", IsEnabled = false };
    public ApiBrowser()
    {
        Title = "Java API  ·  Minecraft 1.21.1";
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Width = Math.Min(1140, SystemParameters.WorkArea.Width); Height = Math.Min(740, SystemParameters.WorkArea.Height);
        var root = new DockPanel { Margin = new Thickness(20), Background = Brush("#121418") };
        System.Windows.Documents.TextElement.SetForeground(root, Brush("#E6EDF5"));
        Content = root;
        var top = new StackPanel();
        DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
        top.Children.Add(new TextBlock { Text = "Java 声明表    /    Vanilla · NeoForge · Fabric Loader", FontSize = 18, FontWeight = FontWeights.SemiBold });
        top.Children.Add(new TextBlock { Text = "空格组合关键词，搜索类、方法、字段、参数、返回值或来源。例如 ItemStack getEnchantments 或 LivingEntity 主手。", Margin = new Thickness(0, 9, 0, 0) });
        top.Children.Add(search);
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) }; top.Children.Add(bar);
        foreach (var term in new[] { "全部", "ItemStack", "LivingEntity", "Enchantment", "Inventory", "BlockState", "ServerPlayer", "Registry" })
        {
            var button = new Button { Content = term };
            button.Click += (_, _) => search.Text = term == "全部" ? "" : term;
            bar.Children.Add(button);
        }
        var footer = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        DockPanel.SetDock(next, Dock.Right); DockPanel.SetDock(previous, Dock.Right);
        footer.Children.Add(next); footer.Children.Add(previous); footer.Children.Add(status);
        previous.Click += (_, _) => { page--; Refresh(); };
        next.Click += (_, _) => { page++; Refresh(); };
        var header = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader));
        header.Setters.Add(new Setter(BackgroundProperty, Brush("#343E4D")));
        header.Setters.Add(new Setter(ForegroundProperty, Brush("#8BDECE")));
        header.Setters.Add(new Setter(PaddingProperty, new Thickness(5, 8, 0, 8))); grid.ColumnHeaderStyle = header;
        string[] titles = ["来源", "声明类型", "种类", "名称", "修饰符", "参数", "返回值 / 字段类型 / 父类", "JVM 描述符", "泛型签名", "异常 / 接口"];
        int[] widths = [160, 340, 94, 220, 190, 380, 300, 400, 420, 300];
        foreach (int i in new[] { 3, 2, 1, 5, 6, 4, 0, 7, 8, 9 })
            grid.Columns.Add(new DataGridTextColumn { Header = titles[i], Width = widths[i], Binding = new Binding($"[{i}]") });
        var detail = new TextBox
        {
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            Height = 88,
            Margin = new Thickness(0, 8, 0, 0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Text = "选中行查看完整声明。"
        };
        DockPanel.SetDock(detail, Dock.Bottom);
        root.Children.Add(detail);
        grid.SelectionChanged += (_, _) =>
        {
            if (grid.SelectedItem is not string[] r) { detail.Text = "选中行查看完整声明。"; return; }
            var args = r[2] is "方法" or "构造器" ? $"({r[5]})" : "";
            detail.Text = $"{r[0]}   ·   {r[1]}   ·   {r[2]}\n{r[4]}  {r[3]}{args}  →  {r[6]}\n{r[7]}  {r[8]}  {r[9]}";
        };
        root.Children.Add(grid);
        debounce.Tick += (_, _) => { debounce.Stop(); Refresh(); };
        search.TextChanged += (_, _) => { page = 0; previous.IsEnabled = next.IsEnabled = false; debounce.Stop(); current?.Cancel(); debounce.Start(); };
        Loaded += (_, _) => { search.Focus(); Refresh(); };
        Closed += (_, _) => { debounce.Stop(); current?.Cancel(); };
    }

    internal static (List<string[]> Rows, int Total) Query(string query, CancellationToken token, int page = 0)
    {
        var terms = query.Replace("主手", "MainHand").Replace("副手", "Offhand").Replace("附魔", "Enchant").Replace("背包", "Inventory").Replace("物品", "Item").Replace("实体", "Entity").Replace("玩家", "Player").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        using var raw = typeof(ApiBrowser).Assembly.GetManifestResourceStream("JavaIndex")!;
        using var reader = new StreamReader(new GZipStream(raw, CompressionMode.Decompress));
        var rows = new List<string[]>(); int total = 0;
        while (reader.ReadLine() is string line)
        {
            token.ThrowIfCancellationRequested();
            bool match = true;
            foreach (var term in terms) if (!line.Contains(term, StringComparison.OrdinalIgnoreCase)) { match = false; break; }
            if (!match) continue;
            if (++total > page * PageSize && total <= (page + 1) * PageSize) rows.Add(line.Split('\t'));
        }
        return (rows, total);
    }
    async void Refresh()
    {
        current?.Cancel(); current?.Dispose(); current = new();
        previous.IsEnabled = next.IsEnabled = false; var token = current.Token; string q = search.Text; int requested = page;
        status.Text = "正在检索本地声明…";
        try
        {
            var result = await Task.Run(() => Query(q, token, requested), token);
            if (token.IsCancellationRequested) return;
            grid.ItemsSource = result.Rows;
            if (result.Rows.Count != 0) { grid.SelectedIndex = 0; grid.ScrollIntoView(result.Rows[0]); }
            previous.IsEnabled = page > 0; next.IsEnabled = (page + 1) * PageSize < result.Total;
            status.Text = $"匹配 {result.Total:N0} 条  ·  第 {page + 1} / {Math.Max(1, (result.Total + PageSize - 1) / PageSize)} 页  ·  Ctrl+C 复制行  ·  仅供查阅，节点库收录其中一部分";
        }
        catch (OperationCanceledException) { }
        catch (IOException e) { status.Text = e.Message; }
    }
}

internal sealed class RegistryPicker : Window
{
    readonly TextBox query = new() { MaxLength = 120, Margin = new Thickness(0, 12, 0, 10) };
    public string Value => query.Text.Trim().TrimStart('#', '@');
    public RegistryPicker(ModProject project, string initial)
    {
        Title = "选择资源 ID"; Width = 580; Height = 550; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new DockPanel { Margin = new Thickness(16) }; Content = root;
        var top = new StackPanel(); DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
        top.Children.Add(new TextBlock { Text = "清空可查看全部 · 双击选取物品、标签或附魔，也可填写模组 ID" });
        top.Children.Add(query);
        using var reader = new StreamReader(typeof(RegistryPicker).Assembly.GetManifestResourceStream("Registry")!);
        var list = project.Items.Select(i => ("项目 · " + i.Name, project.Id + ":" + i.Id)).Concat(
            reader.ReadToEnd().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(s => (s[0] == '#' ? "物品标签" : s[0] == '@' ? "附魔" : "物品", s.TrimStart('#', '@')))).ToArray();
        var items = new ListBox();
        var accept = new Button { Content = "使用输入的 ID", IsDefault = true, Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(accept, Dock.Bottom); root.Children.Add(accept); root.Children.Add(items);
        accept.Click += (_, _) => { if (JavaNodes.Resource(Value)) DialogResult = true; };
        query.TextChanged += (_, _) =>
        {
            var matches = list.Where(s => (s.Item1 + " " + s.Item2).Contains(Value, StringComparison.OrdinalIgnoreCase)).ToArray();
            items.ItemsSource = matches.Select(s => s.Item1 + "    " + s.Item2).ToArray();
            accept.IsEnabled = JavaNodes.Resource(Value);
        };
        items.MouseDoubleClick += (_, _) =>
        {
            if (items.SelectedItem is string line) { query.Text = line.Split(' ')[^1]; DialogResult = true; }
        };
        query.Text = initial; Loaded += (_, _) => { query.Focus(); query.SelectAll(); };
    }
}
