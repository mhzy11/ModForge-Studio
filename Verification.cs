using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ModForgeStudio;

internal static class Verification
{
    public static void Run(string root)
    {
        static void Require(bool condition)
        {
            if (!condition) throw new InvalidOperationException("Verification failed.");
        }
        var p = new ModProject { Name = "中文 \"Test\"" };
        p.Items[0].Png = Textures.Encode(p.Items[0].Image);
        var file = Path.Combine(root, "example.mfs");
        p.Save(file);
        p = ModProject.Read(file);
        Require(p.Name == "中文 \"Test\"");
        p.Name = "Ember Forge";
        Require(p.Items.Count == 4 && p.Items[0].Png != null && Textures.Mesh(p.Items[0].Image).Children.Count > 1);
        foreach (var loader in Enum.GetValues<Loader>())
        {
            p.Loader = loader;
            var dir = Exporter.Write(p, root);
            foreach (string path in Directory.EnumerateFiles(dir, "*.json", SearchOption.AllDirectories))
                using (JsonDocument.Parse(File.ReadAllBytes(path))) { }
            Require(Directory.GetFiles(dir, "*.png", SearchOption.AllDirectories).Length == 4);
            string code = File.ReadAllText(Directory.GetFiles(dir, "Main.java", SearchOption.AllDirectories).Single());
            Require(code.Contains("new Blade(12, 1200, 4)") && code.Contains("stacksTo(64)"));
            Require(code.Contains("new BladeTier(durability)") && code.Contains("getUses() { return uses; }"));
            Require(code.Contains(loader == Loader.Fabric ? "implements ModInitializer" : "items.register(bus)"));
        }
        foreach (var id in new[] { "../escape", "CON", "con", "frost_crystal", "x\n", "2bad", "bad id" })
        {
            p.Items[0].Id = id;
            try { p.Validate(); throw new InvalidOperationException("Invalid ID accepted"); }
            catch (InvalidDataException) { }
        }
        var window = new MainWindow(verification: true);
        var rootPanel = (FrameworkElement)window.Content;
        var size = new Size(1260, 760);
        rootPanel.Measure(size);
        rootPanel.Arrange(new Rect(size));
        rootPanel.UpdateLayout();
        var render = new RenderTargetBitmap(1260, 760, 96, 96, PixelFormats.Pbgra32);
        render.Render(rootPanel);
        File.WriteAllBytes(Path.Combine(root, "editor.png"), Textures.Encode(render));
        var tree = (ListBox)window.FindName("Tree");
        tree.SelectedIndex = 1;
        var edit = (TextBox)window.FindName("EditName");
        Require(edit.Text == "霜晶");
        edit.Text = "蓝水晶";
        Require(((ModItem)tree.SelectedItem).Name == "蓝水晶");
        ((TextBox)window.FindName("Stack")).Text = "1000";
        Require(((TextBlock)window.FindName("Error")).Text.Length > 0);
        ((TextBox)window.FindName("Stack")).Text = "32";
        Require(((ModItem)tree.SelectedItem).Stack == 32);
        var dialog = new ProjectDialog(null, p);
        Require(((ListBox)dialog.FindName("Loaders")).SelectedIndex == 1);
    }
}
