using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ModForgeStudio;

public partial class BlueprintView
{
    const string NodeFilter = "ModForgeStudio 自定义节点 (*.mfn)|*.mfn";
    Behavior? draggingFunction;
    void ShowCustom()
    {
        var functions = project.Behaviors.Where(b => b.IsFunction).ToList();
        Library.Children.Add(new TextBlock
        {
            Text = functions.Count == 0 ? "新建函数或导入节点后即可复用" : "点击或拖入画布 · 双击卡片编辑",
            Style = (Style)FindResource("Minor"),
            Margin = new Thickness(0, 5, 0, 4),
            TextWrapping = TextWrapping.Wrap
        });
        foreach (var fn in functions)
        {
            var button = new Button
            {
                Style = (Style)FindResource("NodeButton"),
                Foreground = ColorOf("#F399CF"),
                Content = new TextBlock { Text = "ƒ   " + fn.Name, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 152 },
                ToolTip = $"{fn.Name}   #{fn.Entry.Target} · {fn.Nodes.Count - 1} 个步骤",
                IsEnabled = flow != null && fn != flow && fn.Enabled
            };
            button.Click += (_, _) => Insert(NodeKind.Call, fn);
            Point down = default;
            button.PreviewMouseLeftButtonDown += (_, e) => down = e.GetPosition(button);
            button.PreviewMouseMove += (_, e) =>
            {
                if (!button.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed ||
                    (e.GetPosition(button) - down).Length < SystemParameters.MinimumHorizontalDragDistance) return;
                button.ReleaseMouseCapture();
                draggingFunction = fn;
                try { DragDrop.DoDragDrop(button, new DataObject("ModForgeStudio.Function", fn.Entry.Target.ToString()), DragDropEffects.Copy); }
                finally { draggingFunction = null; }
            };
            Library.Children.Add(button);
        }
    }

    void DragCustom(object sender, DragEventArgs e)
    {
        e.Effects = draggingFunction == null ? DragDropEffects.None : DragDropEffects.Copy;
        e.Handled = true;
    }
    void DropCustom(object sender, DragEventArgs e)
    {
        DragCustom(sender, e);
        if (draggingFunction != null) Insert(NodeKind.Call, draggingFunction, e.GetPosition(Board));
    }

    void NodeOperation(Action operation)
    {
        if (Problem != "") return;
        try { operation(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException or ArgumentException)
        { MessageBox.Show(Window.GetWindow(this), ex.Message, "自定义节点", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    void ExtractNode(object sender, RoutedEventArgs e) => NodeOperation(() =>
    {
        if (flow == null || flow.IsFunction) { Tip.Text = "请先选择要封装的事件行为。"; return; }
        var fn = NodePackage.Extract(project, flow);
        ShowFlow(flow);
        SelectNode(flow.Nodes[1]);
        Edited();
        Tip.Text = $"已封装「{fn.Name}」 · 双击编辑内部步骤，点击保存节点可导出";
    });

    void SaveNode(object sender, RoutedEventArgs e) => NodeOperation(() =>
    {
        var fn = flow?.IsFunction == true ? flow : selected?.Kind == NodeKind.Call ? project.Function(selected.Target) : null;
        if (fn == null) { Tip.Text = "请先打开函数、选中调用卡片，或点击「封装当前行为」。"; return; }
        var name = string.Concat(fn.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        var dialog = new SaveFileDialog { Filter = NodeFilter, DefaultExt = ".mfn", FileName = name + ".mfn" };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        NodePackage.Save(project, fn, dialog.FileName);
        Tip.Text = $"已保存「{fn.Name}」和依赖 · 在其他项目中点击「导入节点」即可复用";
    });

    void ImportNode(object sender, RoutedEventArgs e) => NodeOperation(() =>
    {
        var dialog = new OpenFileDialog { Filter = NodeFilter };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        var fn = NodePackage.Import(project, dialog.FileName);
        RefreshList();
        ShowLibrary(3);
        Edited();
        Tip.Text = $"已导入「{fn.Name}」 · 选中行为，从自定义库点击或拖入节点";
    });
}
