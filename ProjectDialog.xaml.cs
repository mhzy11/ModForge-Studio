using System.Windows;
namespace ModForgeStudio;

public partial class ProjectDialog : Window
{
    public ModProject Result { get; private set; } = new();
    public ProjectDialog(Window? owner, ModProject? project = null)
    {
        InitializeComponent();
        Owner = owner;
        Title = project == null ? "新建项目" : "项目设置";
        ProjectName.Text = project?.Name ?? "My Mod";
        ModId.Text = project?.Id ?? "my_mod";
        Loaders.SelectedIndex = (int)(project?.Loader ?? Loader.Fabric);
    }
    void Accept(object sender, RoutedEventArgs e)
    {
        Result = new() { Name = ProjectName.Text.Trim(), Id = ModId.Text.Trim(), Loader = (Loader)Loaders.SelectedIndex, Items = [new()] };
        try { Result.Validate(); DialogResult = true; }
        catch (InvalidDataException ex) { Warning.Text = ex.Message; }
    }
}
