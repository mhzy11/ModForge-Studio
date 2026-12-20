using System.Windows;
using System.Windows.Controls;

namespace ModForgeStudio;

public partial class VariableDialog : Window
{
    readonly ModProject project;
    FlowVariable? active;
    bool flag, player;
    public bool Modified { get; private set; }
    public VariableDialog(Window? owner, ModProject p)
    {
        InitializeComponent(); Owner = owner; project = p;
        Items.ItemsSource = p.Variables;
        Load(p.Variables.FirstOrDefault());
    }
    void Choose(object sender, SelectionChangedEventArgs e)
    {
        if (Items.SelectedItem is FlowVariable v) Load(v);
    }
    void New(object sender, RoutedEventArgs e) => Load(null);
    void Load(FlowVariable? v)
    {
        active = v;
        Items.SelectedItem = v;
        VariableName.Text = v?.Name ?? "";
        Initial.Text = (v?.Initial ?? 0).ToString();
        flag = v?.Flag ?? false;
        player = v?.PerPlayer ?? true;
        RemoveButton.IsEnabled = v != null;
        Warning.Text = "";
        Labels();
    }
    void Labels()
    {
        TypeButton.Content = flag ? "开关   ⇄" : "整数   ⇄";
        ScopeButton.Content = player ? "玩家级   ⇄" : "事件级   ⇄";
        ScopeTip.Text = player ? "同一玩家实例跨事件共享，重生、重新登录时重置。" : "每次触发事件重新初始化，函数与调用者共享。";
        InitialLabel.Text = flag ? "初值（0 关闭，1 开启）" : "初值（-999999 到 999999）";
    }
    void ChangeType(object sender, RoutedEventArgs e) { flag = !flag; Labels(); }
    void ChangeScope(object sender, RoutedEventArgs e) { player = !player; Labels(); }
    IEnumerable<FlowNode> References(string name) => project.Behaviors.SelectMany(b => b.Nodes)
        .Where(n => n.UsesVariable && n.Variable == name || n.Kind == NodeKind.Message && n.Text.Contains("{" + name + "}"));
    void Remove(object sender, RoutedEventArgs e)
    {
        if (active == null) return;
        if (References(active.Name).Any()) { Warning.Text = "蓝图仍在使用此变量，先移除引用。"; return; }
        project.Variables.Remove(active); Modified = true; Items.Items.Refresh(); Load(null);
    }
    void Apply(object sender, RoutedEventArgs e)
    {
        string name = VariableName.Text.Trim();
        if (!ModProject.IsVariableName(name) || project.Variables.Any(v => v != active && v.Name == name))
        { Warning.Text = "变量名无效或重复。player 和 count 是保留名。"; return; }
        if (!int.TryParse(Initial.Text, out int value) || value is < -999999 or > 999999 || flag && value is not (0 or 1))
        { Warning.Text = "初值超出范围。"; return; }
        if (active == null && project.Variables.Count >= 32) { Warning.Text = "每个项目最多 32 个变量。"; return; }
        if (active != null)
        {
            var refs = References(active.Name).ToList();
            if (active.Flag != flag && refs.Any(n => n.UsesVariable)) { Warning.Text = "已有节点关联该变量，不能直接更改类型。"; return; }
            if (refs.Any(n => n.Kind == NodeKind.Message && n.Text.Replace("{" + active.Name + "}", "{" + name + "}").Length > 120))
            { Warning.Text = "改名后提示文字超过 120 字。"; return; }
            foreach (var node in refs)
                if (node.UsesVariable) node.Variable = name;
                else node.Text = node.Text.Replace("{" + active.Name + "}", "{" + name + "}");
        }
        else { active = new FlowVariable(); project.Variables.Add(active); }
        active.Name = name; active.Initial = value; active.PerPlayer = player; active.Flag = flag;
        Modified = true; Items.Items.Refresh(); Load(active); Warning.Text = "已应用到项目。";
    }
}
