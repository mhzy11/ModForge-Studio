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
        // The executable icon is rendered from the same vector mark as the window.
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
            context.DrawImage((ImageSource)window.FindResource("Logo"), new Rect(12, 0, 232, 256));
        var icon = new RenderTargetBitmap(256, 256, 96, 96, PixelFormats.Pbgra32);
        icon.Render(visual);
        byte[] pixels = Textures.Encode(icon);
        using (var writer = new BinaryWriter(File.Create(Path.Combine(root, "Studio.ico"))))
        {
            writer.Write(new byte[] { 0, 0, 1, 0, 1, 0, 0, 0, 0, 0, 1, 0, 32, 0 });
            writer.Write(pixels.Length);
            writer.Write(22);
            writer.Write(pixels);
        }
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
        var sample = ModProject.Mining();
        var graph = sample.Behaviors.Single();
        graph.Check(true);
        try { graph.Connect(graph.Nodes[2], true, 2); throw new InvalidOperationException("cycle accepted"); }
        catch (InvalidDataException) { Require(graph.Nodes[2].Otherwise == null); }
        graph.Connect(graph.Nodes[1], true, 5);
        graph.Check(true);
        graph.Connect(graph.Nodes[1], true, null);
        sample.Save(Path.Combine(root, "VeinHarvest.mfs"));
        sample = ModProject.Read(Path.Combine(root, "VeinHarvest.mfs"));
        window.SetProject(sample, null);
        rootPanel.Measure(size);
        rootPanel.Arrange(new Rect(size));
        rootPanel.UpdateLayout();
        var screenshot = new RenderTargetBitmap(1260, 760, 96, 96, PixelFormats.Pbgra32);
        screenshot.Render(rootPanel);
        File.WriteAllBytes(Path.Combine(root, "blueprint.png"), Textures.Encode(screenshot));
        var board = (BlueprintView)window.FindName("Blueprint");
        var slider = (Slider)board.FindName("Amount");
        slider.Value = 37;
        Require(sample.Behaviors[0].Nodes[3].Amount == 37);
        slider.Value = 16;
        var adjacency = (Button)board.FindName("Adjacency");
        adjacency.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(sample.Behaviors[0].Nodes[3].Diagonal);
        adjacency.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(!sample.Behaviors[0].Nodes[3].Diagonal);
        foreach (var loader in Enum.GetValues<Loader>())
        {
            sample.Loader = loader;
            Exporter.Write(sample, root);
        }
        sample.Behaviors.Add(Behavior.Welcome());
        sample.Id = "event_test";
        foreach (var loader in Enum.GetValues<Loader>())
        {
            sample.Loader = loader;
            Exporter.Write(sample, root);
        }
        sample.Behaviors[1].Enabled = false;
        sample.Behaviors[0].Nodes[3].Amount = 5;
        sample.Behaviors[0].Nodes[3].Diagonal = true;
        sample.Behaviors[0].Connect(sample.Behaviors[0].Nodes[1], true, 5);
        var output = new Dictionary<string, string>();
        BehaviorCompiler.Write(sample, (name, contents) => output[name] = contents);
        var codeText = output.Single(pair => pair.Key.EndsWith("Flows.java")).Value;
        Require(!codeText.Contains("Joined(") && codeText.Contains("state, 5, true)") && codeText.Contains("? 3 : 5"));
        var behavior = sample.Behaviors[0];
        behavior.Remove(behavior.Nodes[2]);
        try { behavior.Check(true); throw new InvalidOperationException("unreachable action accepted"); }
        catch (InvalidDataException) { }
        behavior.Connect(behavior.Nodes[1], false, 4);
        behavior.Check(true);
        var v1 = JsonSerializer.Deserialize<ModProject>("""{"Format":1,"Name":"Old","Id":"old_mod"}""")!;
        v1.Validate();
        Require(v1.Behaviors.Count == 0);
        foreach (var demo in new[] { ModProject.MethodDemo(), ModProject.SharpShift(), ModProject.HeldDemo() })
        {
            string saved = Path.Combine(root, demo.Id + ".mfs");
            demo.Save(saved);
            var restored = ModProject.Read(saved);
            window.SetProject(restored, null); rootPanel.UpdateLayout();
            var preview = new RenderTargetBitmap(1260, 760, 96, 96, PixelFormats.Pbgra32);
            preview.Render(rootPanel);
            File.WriteAllBytes(Path.Combine(root, demo.Id + ".png"), Textures.Encode(preview));
            foreach (var loader in Enum.GetValues<Loader>()) { restored.Loader = loader; Exporter.Write(restored, root); }
        }
        var lookup = ApiBrowser.Query("ItemStack getEnchantments", default);
        Require(lookup.Rows.Any(r => r[3] == "getEnchantments"));
        Require(ApiBrowser.Query("", default, 1).Rows.Count == 1500);
        var picker = new RegistryPicker(ModProject.HeldDemo(), "held_demo:ember_blade");
        Require(picker.Value == "held_demo:ember_blade");
        picker.Close();
        var api = new ApiBrowser();
        var panel = (DockPanel)api.Content;
        var table = panel.Children.OfType<DataGrid>().Single();
        table.ItemsSource = ApiBrowser.Query("LivingEntity getMainHandItem", default).Rows;
        table.SelectedIndex = 0;
        Require(api.Chosen?.Name == "getMainHandItem");
        var probe = new ModProject { Items = [], Behaviors = [new() { Name = "方法插入", Nodes = [new() { Id = 1, Kind = NodeKind.KeyPressed, X = 40, Y = 55 }] }] };
        window.SetProject(probe, null);
        board.InsertMethod(api.Chosen!);
        Require(probe.Behaviors[0].Nodes[1].Arguments.Single().Source == 1);
        probe.ValidateSymbols(true);
        var overloads = ApiBrowser.Query("clamp", default, owner: "net.minecraft.util.Mth", eligible: Loader.Fabric).Rows.Where(r => r[3] == "clamp").ToList();
        Require(overloads.Select(MethodCatalog.Key).Distinct().Count() >= 4);
        Require(overloads.All(r => MethodCatalog.All.Get(MethodCatalog.Key(r)).Inputs.Length == 3));
        panel.Measure(size); panel.Arrange(new Rect(size)); panel.UpdateLayout();
        var apiImage = new RenderTargetBitmap(1260, 760, 96, 96, PixelFormats.Pbgra32);
        apiImage.Render(panel);
        File.WriteAllBytes(Path.Combine(root, "api.png"), Textures.Encode(apiImage));
        api.Close();
        var bag = ModProject.Organizer();
        bag.Save(Path.Combine(root, "PocketOrder.mfs"));
        bag = ModProject.Read(Path.Combine(root, "PocketOrder.mfs"));
        window.SetProject(bag, null);
        rootPanel.Measure(size);
        rootPanel.Arrange(new Rect(size));
        rootPanel.UpdateLayout();
        var bagImage = new RenderTargetBitmap(1260, 760, 96, 96, PixelFormats.Pbgra32);
        bagImage.Render(rootPanel);
        File.WriteAllBytes(Path.Combine(root, "organizer.png"), Textures.Encode(bagImage));
        var flows = (ListBox)board.FindName("Flows");
        flows.SelectedIndex = 1;
        Require(((TextBlock)board.FindName("NodeTitle")).Text == "函数入口");
        rootPanel.UpdateLayout();
        var detail = new RenderTargetBitmap(1260, 760, 96, 96, PixelFormats.Pbgra32);
        detail.Render(rootPanel);
        File.WriteAllBytes(Path.Combine(root, "custom-node.png"), Textures.Encode(detail));
        flows.SelectedIndex = 0;
        Require(((TextBlock)board.FindName("NodeTitle")).Text == "按键按下");
        var palette = (StackPanel)board.FindName("Library");
        var custom = palette.Children.OfType<Button>().Single();
        custom.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var inserted = bag.Behaviors[0].Nodes.Last();
        Require(inserted.Kind == NodeKind.Call && inserted.Target == 1);
        bag.Behaviors[0].Remove(inserted);
        board.Bind(bag);
        var varDialog = new VariableDialog(null, bag);
        Require(((TextBox)varDialog.FindName("VariableName")).Text == "sorts");
        foreach (var loader in Enum.GetValues<Loader>())
        {
            bag.Loader = loader;
            Exporter.Write(bag, root);
        }
        void Reject(Action action)
        {
            try { action(); throw new InvalidOperationException("Invalid graph accepted"); }
            catch (InvalidDataException) { }
        }
        var demo7 = ModProject.MethodDemo();
        var demoFlow = demo7.Behaviors.Single();
        var apiFn = NodePackage.Extract(demo7, demoFlow);
        Require(apiFn.Input == Pin.Player);
        var portable = Path.Combine(root, "SlotCount.mfn");
        NodePackage.Save(demo7, apiFn, portable);
        var loadedFn = NodePackage.Import(demo7, portable);
        Require(loadedFn.Nodes[4].Arguments[2].Value == "64");
        demo7.ValidateSymbols(true);
        apiFn.Nodes[4].Arguments[1].Value = "0); unexpected(";
        Reject(() => demo7.ValidateSymbols(true));
        apiFn.Nodes[4].Arguments[1].Value = "0";
        apiFn.Nodes[2].Arguments[0].Source = 1;
        Reject(() => demo7.ValidateSymbols(true));
        apiFn.Nodes[2].Arguments[0].Source = 2;
        apiFn.Nodes[4].MethodKey += "x";
        Reject(() => demo7.Validate());
        var broken = ModProject.SharpShift();
        broken.Behaviors[0].Nodes[17].Second = 3;
        Reject(() => broken.ValidateSymbols(true));
        var fn = bag.Behaviors[1];
        var package = Path.Combine(root, "OrganizeBag.mfn");
        NodePackage.Save(bag, fn, package);
        var copy = ModProject.Organizer();
        var extracted = NodePackage.Extract(copy, copy.Behaviors[0]);
        Require(copy.Behaviors[0].Nodes.Count == 2 && copy.Behaviors[0].Entry.Key == 82);
        var nested = Path.Combine(root, "nested.mfn");
        NodePackage.Save(copy, extracted, nested);
        var imported = NodePackage.Import(copy, nested);
        Require(copy.Variables[1].Name == "sorts_2" && imported.Nodes[3].Variable == "sorts_2" &&
            imported.Nodes[4].Text.Contains("{sorts_2}") && copy.Function(imported.Nodes[2].Target) == copy.Behaviors[4]);
        Require(copy.Behaviors[4].Nodes[2].Kind == NodeKind.Each);
        copy.ValidateSymbols(true);
        Reject(() => NodePackage.Import(copy, Path.Combine(root, "PocketOrder.mfs")));
        Require(copy.Behaviors.Count == 5 && copy.Variables.Count == 2);
        fn.Nodes[4].Data = 2;
        Reject(() => bag.ValidateSymbols(true));
        fn.Nodes[4].Data = 3;
        fn.Nodes[8].Data = 3;
        Reject(() => bag.ValidateSymbols(true));
        fn.Nodes[8].Data = 8;
        fn.Nodes[7].Next = null;
        Reject(() => bag.ValidateSymbols(true));
        fn.Nodes[7].Next = 9;
        fn.Entry.Next = 3;
        Reject(() => bag.ValidateSymbols(true));
        fn.Entry.Next = 2;
        fn.Enabled = false;
        Reject(() => bag.ValidateSymbols(true));
        fn.Enabled = true;
        fn.Nodes[1].Kind = NodeKind.Call;
        fn.Nodes[1].Target = 1;
        Reject(() => bag.ValidateSymbols(true));
        fn.Input = fn.Output = Pin.None;
        foreach (var n in bag.Behaviors[0].Nodes) n.Data = null;
        fn.Nodes.RemoveRange(1, fn.Nodes.Count - 1);
        fn.Nodes.Add(new() { Id = 2, Kind = NodeKind.SortBag });
        bag.Variables[0].Flag = true;
        Reject(() => bag.ValidateSymbols(true));
        bag.Variables[0].Flag = false;
        bag.Behaviors.Add(ModProject.Organizer().Behaviors[0]);
        Reject(() => bag.ValidateSymbols(true));
        bag.Behaviors.RemoveAt(2);
        bag.Id = "logic_test";
        bag.Behaviors[0].Entry.Key = 71;
        bag.Variables.Add(new() { Name = "check", Flag = true, PerPlayer = false });
        fn.Nodes[1].Next = 3;
        fn.Nodes.AddRange([
            new(){Id=3,Kind=NodeKind.Flip,Variable="check",Next=4},
            new(){Id=4,Kind=NodeKind.Compare,Variable="check",Value=1,Next=5,Otherwise=6},
            new(){Id=5,Kind=NodeKind.Set,Variable="sorts",Value=10,Next=6},
            new(){Id=6,Kind=NodeKind.HandEmpty,Next=7},
            new(){Id=7,Kind=NodeKind.HasSpace,Next=8},
            new(){Id=8,Kind=NodeKind.HealthBelow,Next=9},
            new(){Id=9,Kind=NodeKind.Experience,Amount=1}]);
        bag.Behaviors.Add(Behavior.Welcome());
        bag.Behaviors.Add(Behavior.Vein());
        foreach (var loader in Enum.GetValues<Loader>()) { bag.Loader = loader; Exporter.Write(bag, root); }
    }
}
