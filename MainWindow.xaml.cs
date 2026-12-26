using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace ModForgeStudio;

public partial class MainWindow : Window
{
    ModProject project = new();
    ModItem current = null!;
    string? path, output;
    bool syncing = true, dirty, invalid;
    double scale = 1;
    Point anchor;
    CancellationTokenSource? task;
    const string Filter = "ModForgeStudio 项目 (*.mfs)|*.mfs";

    public MainWindow(bool verification = false)
    {
        InitializeComponent();
        if (!verification) Closing += CloseCheck;
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Blueprint.Changed += () => { dirty = true; TitleBar(); };
        SetProject(verification ? project : ModProject.Organizer(), null);
    }

    void Report(string text)
    {
        Status.Text = text.Split('\n')[0];
        if (Log.Text.Length > 160000) Log.Text = Log.Text[^100000..];
        Log.AppendText($"[{DateTime.Now:HH:mm:ss}]  {text}\n");
        Log.ScrollToEnd();
        BuildLog.ScrollToEnd();
    }
    void Warn(string text)
    {
        Report(text);
        MessageBox.Show(this, text, "ModForgeStudio", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
    void TitleBar()
    {
        Title = $"{(dirty ? "* " : "")}{project.Name}   —   ModForgeStudio";
        Settings.Content = $"1.21.1   /   {project.Loader}   ▾";
        Count.Text = project.Items.Count.ToString();
        ProjectLabel.Text = project.Name;
        ModLabel.Text = project.Name + "   /   " + project.Id;
    }
    void BrowseApi(object sender, RoutedEventArgs e)
    {
        if (!Valid()) return;
        var api = new ApiBrowser(project.Loader, Blueprint.CanInsertMethod) { Owner = this };
        if (api.ShowDialog() == true && api.Chosen != null) { Mode(true); Blueprint.InsertMethod(api.Chosen); }
    }
    void UpdateReferences(string from, string to)
    {
        foreach (var n in project.Behaviors.SelectMany(b => b.Nodes).Where(n => n.Kind == NodeKind.Resource && n.Text == from)) n.Text = to;
    }
    void Examples(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = (Button)sender, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var sample in new[] { ModProject.MethodDemo(), ModProject.SharpShift(), ModProject.HeldDemo(), ModProject.Organizer(), ModProject.Mining(), new ModProject() })
        {
            var item = new MenuItem { Header = sample.Id == "method_demo" ? "Java 方法  ·  读取快捷栏第一格" : sample.Id == "held_demo" ? "手持物品  ·  实体与效果" : sample.Id == "sharp_shift" ? "锋利武器移位  ·  Java 节点" : sample.Id == "pocket_order" ? "一键整理背包  ·  按键与函数" : sample.Items.Count == 0 ? "连锁采集  ·  纯行为" : "烈焰之剑  ·  物品与模型" };
            item.Click += (_, _) => { if (Idle() && Leave()) { SetProject(sample, null); Report("已载入示例  ·  " + project.Name); } };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }
    void ChooseMode(object sender, RoutedEventArgs e) { if (Valid()) Mode(sender == GraphTab); }
    void Mode(bool graph)
    {
        ItemsView.Visibility = graph ? Visibility.Collapsed : Visibility.Visible;
        Blueprint.Visibility = graph ? Visibility.Visible : Visibility.Collapsed;
        GraphTab.Foreground = (Brush)FindResource(graph ? "Orange" : "Ink");
        ItemTab.Foreground = (Brush)FindResource(graph ? "Ink" : "Orange");
        Drawer.Visibility = Visibility.Collapsed;
    }
    void ToggleConsole(object sender, RoutedEventArgs e)
    {
        Drawer.Visibility = Drawer.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        BuildLog.ScrollToEnd();
    }
    internal void SetProject(ModProject p, string? file)
    {
        project = p;
        path = file;
        dirty = false;
        invalid = false;
        Reveal.IsEnabled = false;
        output = null;
        Blueprint.Bind(project);
        Mode(p.Behaviors.Count > 0);
        ShowItem(p.Items.FirstOrDefault());
        Report(p.Id == "pocket_order" ? "一键整理背包   ·   默认按 R 整理主背包，保留快捷栏、装备和副手。" : "已载入项目  ·  " + p.Name);
    }
    void ShowItem(ModItem? item)
    {
        syncing = true;
        current = item!;
        Tree.ItemsSource = Assets.ItemsSource = project.Items;
        Tree.Items.Refresh();
        Assets.Items.Refresh();
        Tree.SelectedItem = Assets.SelectedItem = item;
        ItemInspector.Visibility = item == null ? Visibility.Collapsed : Visibility.Visible;
        if (item == null)
        {
            Model.Content = null;
            Preview.Source = null;
            SelectedName.Text = "当前项目没有物品";
            Identity.Text = "使用左下角按钮添加武器或材料";
            TitleBar(); syncing = false;
            return;
        }
        Tree.ScrollIntoView(item);
        Assets.ScrollIntoView(item);
        EditName.Text = item.Name;
        EditId.Text = item.Id;
        Damage.Text = item.Damage.ToString();
        Burn.Text = item.Burn.ToString();
        Durability.Text = item.Durability.ToString();
        Stack.Text = item.Stack.ToString();
        WeaponFields.Visibility = item.Sword ? Visibility.Visible : Visibility.Collapsed;
        MaterialFields.Visibility = item.Sword ? Visibility.Collapsed : Visibility.Visible;
        Kind.Text = item.Sword ? "武器  /  剑" : "物品  /  材料";
        Error.Text = "";
        invalid = false;
        UpdatePreview();
        TitleBar();
        syncing = false;
    }
    void UpdatePreview()
    {
        SelectedName.Text = current.Name;
        Identity.Text = $"{project.Id}:{current.Id}";
        var img = current.Image;
        Resolution.Text = $"{img.PixelWidth} × {img.PixelHeight} px   ·   " + (current.Png != null ? "自定义贴图" : "内置贴图");
        IconImage.Source = Preview.Source = img;
        Model.Content = Textures.Mesh(img);
    }
    void SelectItem(object sender, SelectionChangedEventArgs e)
    {
        if (syncing || ((ListBox)sender).SelectedItem is not ModItem item || item == current) return;
        if (invalid)
        {
            syncing = true;
            Tree.SelectedItem = Assets.SelectedItem = current;
            syncing = false;
            Warn(Error.Text);
            return;
        }
        ShowItem(item);
    }
    void Edited(object sender, TextChangedEventArgs e)
    {
        if (syncing) return;
        dirty = true;
        TitleBar();
        invalid = true;
        if (!ModProject.ValidName(EditName.Text))
            Error.Text = "请输入物品名称。";
        else if (!ModProject.ValidId(EditId.Text) || project.Items.Any(i => i != current && i.Id == EditId.Text))
            Error.Text = "ID 必须唯一。用小写字母开头，仅含小写字母、数字和下划线，长度 2–48。";
        else if (!int.TryParse(Damage.Text, out int damage) || damage is < 1 or > 1000 ||
                !int.TryParse(Durability.Text, out int hp) || hp is < 1 or > 100000 ||
                !int.TryParse(Burn.Text, out int burn) || burn is < 0 or > 600 ||
                !int.TryParse(Stack.Text, out int stack) || stack is < 1 or > 64)
            Error.Text = current.Sword ? "伤害 1–1000，耐久 1–100000，燃烧 0–600 秒。" : "堆叠范围 1–64。";
        else
        {
            invalid = false;
            Error.Text = "";
            current.Name = EditName.Text;
            UpdateReferences(project.Id + ":" + current.Id, project.Id + ":" + EditId.Text);
            current.Id = EditId.Text;
            current.Damage = damage;
            current.Durability = hp;
            current.Burn = burn;
            current.Stack = stack;
            SelectedName.Text = current.Name;
            Identity.Text = $"{project.Id}:{current.Id}";
            if (sender == EditName)
            {
                syncing = true;
                Tree.Items.Refresh();
                Assets.Items.Refresh();
                syncing = false;
            }
        }
    }
    bool Valid()
    {
        if (Blueprint.Problem != "") { Warn(Blueprint.Problem); return false; }
        if (invalid) Warn(Error.Text);
        return !invalid;
    }
    bool Idle()
    {
        if (task == null) return true;
        Report("请等待当前任务完成或点击停止。");
        return false;
    }
    bool SaveFile(bool choose = false)
    {
        if (!Valid()) return false;
        string? file = path;
        if (choose || file == null)
        {
            var dialog = new SaveFileDialog { Filter = Filter, FileName = project.Id + ".mfs", DefaultExt = ".mfs" };
            if (dialog.ShowDialog(this) != true) return false;
            file = dialog.FileName;
        }
        try
        {
            project.Save(file);
            path = file;
            dirty = false;
            TitleBar();
            Report("已保存  ·  " + path);
            return true;
        }
        catch (Exception ex) { Warn(ex.Message); return false; }
    }
    void Save(object sender, RoutedEventArgs e) => SaveFile();
    void SaveAs(object sender, RoutedEventArgs e) => SaveFile(true);
    bool Leave()
    {
        if (!dirty) return true;
        var answer = MessageBox.Show(this, "保存当前项目的修改吗？", Title, MessageBoxButton.YesNoCancel);
        return answer == MessageBoxResult.No || answer == MessageBoxResult.Yes && SaveFile();
    }
    void CloseCheck(object? sender, CancelEventArgs e)
    {
        if (task != null)
        {
            e.Cancel = true;
            Warn("请先停止构建任务，或等待构建完成。");
            return;
        }
        if (!Leave()) e.Cancel = true;
    }
    void NewProject(object sender, RoutedEventArgs e)
    {
        if (!Idle() || !Leave()) return;
        var dialog = new ProjectDialog(this);
        if (dialog.ShowDialog() != true) return;
        SetProject(dialog.Result, null);
        dirty = true;
        TitleBar();
        Report("已创建项目  ·  " + project.Name);
    }
    void Open(object sender, RoutedEventArgs e)
    {
        if (!Idle() || !Leave()) return;
        var dlg = new OpenFileDialog { Filter = Filter };
        if (dlg.ShowDialog(this) != true) return;
        try { SetProject(ModProject.Read(dlg.FileName), dlg.FileName); Report("已打开  ·  " + path); }
        catch (Exception ex) { Warn(ex.Message); }
    }
    void Configure(object sender, RoutedEventArgs e)
    {
        if (!Idle() || !Valid()) return;
        var dlg = new ProjectDialog(this, project);
        if (dlg.ShowDialog() != true) return;
        project.Name = dlg.Result.Name;
        foreach (var it in project.Items) UpdateReferences(project.Id + ":" + it.Id, dlg.Result.Id + ":" + it.Id);
        project.Id = dlg.Result.Id;
        project.Loader = dlg.Result.Loader;
        dirty = true;
        ShowItem(current);
        Report("项目设置已更新  ·  " + project.Loader);
    }
    void Add(object sender, RoutedEventArgs e)
    {
        if (!Valid()) return;
        if (project.Items.Count >= 512) { Warn("每个项目最多 512 个资源。"); return; }
        bool sword = (string)((Button)sender).Tag == "Sword";
        int i = 1;
        string prefix = sword ? "sword_" : "material_";
        while (project.Items.Any(item => item.Id == prefix + i)) i++;
        var item = new ModItem { Sword = sword, Name = (sword ? "新武器 " : "新材料 ") + i, Id = prefix + i, Palette = sword ? 0 : 1 };
        project.Items.Add(item);
        dirty = true;
        ShowItem(item);
        EditName.Focus();
        EditName.SelectAll();
    }
    void Delete(object sender, RoutedEventArgs e)
    {
        if (project.Items.Count == 1 && project.Behaviors.Count == 0) { Warn("请至少保留一个资源或行为。"); return; }
        if (MessageBox.Show(this, $"删除「{current.Name}」？", Title, MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        if (project.Behaviors.SelectMany(b => b.Nodes).Any(n => n.Kind == NodeKind.Resource && n.Text == project.Id + ":" + current.Id)) { Warn("此物品的资源 ID 正被蓝图引用，请先更改引用。"); return; }
        project.Items.Remove(current);
        dirty = true;
        ShowItem(project.Items.FirstOrDefault());
    }
    void Recolor(object sender, RoutedEventArgs e)
    {
        if (!Valid()) return;
        if (current.Png != null && MessageBox.Show(this, "用内置贴图替换导入的 PNG？", Title, MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        current.Png = null;
        current.Palette = int.Parse((string)((Button)sender).Tag);
        dirty = true;
        ShowItem(current);
    }
    void Import(object sender, RoutedEventArgs e)
    {
        if (!Valid()) return;
        var dlg = new OpenFileDialog { Filter = "PNG 贴图 (*.png)|*.png" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            if (new FileInfo(dlg.FileName).Length > 1_000_000) throw new InvalidDataException("贴图请小于 1 MB。");
            current.Png = Textures.Encode(Textures.Decode(File.ReadAllBytes(dlg.FileName)));
            dirty = true;
            ShowItem(current);
        }
        catch (Exception ex) { Warn(ex.Message); }
    }
    void CopyCommand(object sender, RoutedEventArgs e)
    {
        if (!Valid()) return;
        var command = $"/give @s {project.Id}:{current.Id}";
        try { Clipboard.SetText(command); Report("已复制  ·  " + command); }
        catch (Exception ex) { Warn(ex.Message); }
    }
    void Export(object sender, RoutedEventArgs e)
    {
        if (!Idle() || !Valid()) return;
        var dlg = new OpenFolderDialog { Title = "选择导出位置，将新建独立的 Gradle 工程目录" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            output = Exporter.Write(project, dlg.FolderName);
            Reveal.IsEnabled = true;
            Report("已导出  ·  " + output);
        }
        catch (Exception ex) { Warn(ex.Message); }
    }
    void ShowOutput(object sender, RoutedEventArgs e)
    {
        if (output != null && Directory.Exists(output)) Process.Start(new ProcessStartInfo(output) { UseShellExecute = true });
        else Report("输出目录已移动或不存在。");
    }
    async void Start(object sender, RoutedEventArgs e)
    {
        if (!Idle() || !Valid() || ((path == null || dirty) && !SaveFile())) return;
        var tokenSource = task = new CancellationTokenSource();
        Build.IsEnabled = Settings.IsEnabled = false;
        Stop.IsEnabled = true;
        if (Blueprint.Visibility == Visibility.Visible) Drawer.Visibility = Visibility.Visible;
        else PanelTab(LogTab, e);
        try
        {
            var folder = Exporter.Write(project, Path.Combine(Path.GetDirectoryName(path!)!, "ModForgeBuilds"));
            output = folder;
            Reveal.IsEnabled = true;
            Report("已生成工程快照  ·  " + folder);
            Report("首次构建需要联网下载工具和游戏依赖，请耐心等待。");
            var progress = new Progress<string>(Report);
            await Task.Run(() => ModBuilder.Build(folder, progress, tokenSource.Token));
            output = Path.Combine(folder, "build", "libs");
            var jar = Directory.GetFiles(output, "*.jar").First(f => !f.EndsWith("-sources.jar"));
            Report("将 JAR 放入对应加载器实例的 mods 文件夹，用自己的启动器测试。");
            Report("构建成功  ·  " + jar);
        }
        catch (Exception) when (tokenSource.IsCancellationRequested) { Report("任务已停止。"); }
        catch (Exception ex) { Report("任务失败  ·  " + ex.Message); }
        finally
        {
            tokenSource.Dispose();
            task = null;
            Build.IsEnabled = Settings.IsEnabled = true;
            Stop.IsEnabled = false;
        }
    }
    void Cancel(object sender, RoutedEventArgs e)
    {
        Stop.IsEnabled = false;
        Report("正在停止任务…");
        task?.Cancel();
    }
    void PanelTab(object sender, RoutedEventArgs e)
    {
        bool console = sender == LogTab;
        Assets.Visibility = console ? Visibility.Collapsed : Visibility.Visible;
        Log.Visibility = Clear.Visibility = console ? Visibility.Visible : Visibility.Collapsed;
        LogTab.Foreground = (Brush)FindResource(console ? "Orange" : "Ink");
        AssetsTab.Foreground = (Brush)FindResource(console ? "Ink" : "Orange");
        if (console) Log.ScrollToEnd();
    }
    void ClearLog(object sender, RoutedEventArgs e) => Log.Clear();
    void ChangeView(object sender, RoutedEventArgs e)
    {
        bool flat = sender == Flat;
        View.Visibility = flat ? Visibility.Collapsed : Visibility.Visible;
        Preview.Visibility = flat ? Visibility.Visible : Visibility.Collapsed;
        ThreeD.Foreground = (Brush)FindResource(flat ? "Ink" : "Orange");
        Flat.Foreground = (Brush)FindResource(flat ? "Orange" : "Ink");
        Hint.Text = flat ? "滚轮缩放" : "拖动旋转    ·    滚轮缩放";
        Scene.Cursor = flat ? Cursors.Arrow : Cursors.SizeAll;
    }
    void ResetView(object sender, RoutedEventArgs e) { scale = 1; Yaw.Angle = -24; Pitch.Angle = 12; ResizeScene(); }
    void ToggleGrid(object sender, RoutedEventArgs e) => Lines.Visibility = Lines.IsVisible ? Visibility.Hidden : Visibility.Visible;
    void Fit(object sender, SizeChangedEventArgs e) => ResizeScene();
    void ResizeScene()
    {
        var size = Math.Max(1, Math.Min(Scene.ActualHeight, Scene.ActualWidth));
        Camera.Width = 24 * Math.Max(1, Scene.ActualWidth / size) / scale;
        Preview.RenderTransformOrigin = new Point(.5, .5);
        Preview.RenderTransform = new ScaleTransform(scale * .68, scale * .68);
        ScaleLabel.Text = $"{scale:P0}";
    }
    void Zoom(object sender, MouseWheelEventArgs e) { scale = Math.Clamp(scale * Math.Pow(1.12, e.Delta / 120.0), .3, 4); ResizeScene(); }
    void DragStart(object sender, MouseButtonEventArgs e) { anchor = e.GetPosition(Scene); Scene.CaptureMouse(); }
    void DragEnd(object sender, MouseButtonEventArgs e) => Scene.ReleaseMouseCapture();
    void Rotate(object sender, MouseEventArgs e)
    {
        if (!Scene.IsMouseCaptured || !View.IsVisible) return;
        var p = e.GetPosition(Scene);
        Yaw.Angle += (p.X - anchor.X) * .6;
        Pitch.Angle = Math.Clamp(Pitch.Angle + (p.Y - anchor.Y) * .6, -89, 89);
        anchor = p;
    }
    void Keys(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control || e.IsRepeat) return;
        switch (e.Key)
        {
            case Key.S: SaveFile(); break;
            case Key.N: NewProject(this, e); break;
            case Key.O: Open(this, e); break;
            case Key.B: Start(Build, e); break;
            default: return;
        }
        e.Handled = true;
    }
}
