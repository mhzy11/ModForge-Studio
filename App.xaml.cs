using System.Windows;

namespace ModForgeStudio;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is ["--verify", var root])
        {
            Directory.CreateDirectory(root);
            try
            {
                Verification.Run(root);
                File.WriteAllText(Path.Combine(root, "result.txt"), "PASS");
                Shutdown(0);
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(root, "result.txt"), ex.ToString());
                Shutdown(1);
            }
            return;
        }
        new MainWindow().Show();
    }
}
