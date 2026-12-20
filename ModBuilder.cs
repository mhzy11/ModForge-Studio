using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;

namespace ModForgeStudio;

internal static class ModBuilder
{
    static readonly string Tools = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ModForgeStudio", "tools");
    static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(30) };
    const string JdkFolder = "jdk-21.0.13.1+2";
    const string GradleFolder = "gradle-8.12.1";
    const string GradleHash = "8d97a97984f6cbd2b85fe4c60a743440a347544bf18818048e611f5288d46c94";
    const string JavaHash = "206e1fff36e6651cf3317901f185b66e755b4a4cbac916260b3595444deb5452";

    static async Task Install(string folder, string hash, string[] urls, IProgress<string> log, CancellationToken token)
    {
        string target = Path.Combine(Tools, folder);
        if (Directory.Exists(target)) return;
        string staging = Path.Combine(Tools, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            var zip = Path.Combine(staging, "download.zip");
            foreach (string url in urls)
            {
                try
                {
                    log.Report($"下载 {folder} · {new Uri(url).Host}");
                    using var response = await Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
                    response.EnsureSuccessStatusCode();
                    await using var source = await response.Content.ReadAsStreamAsync(token);
                    await using var dest = File.Create(zip);
                    byte[] chunk = new byte[131072];
                    long total = 0, next = 10_485_760;
                    while (true)
                    {
                        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                        timeout.CancelAfter(TimeSpan.FromSeconds(90));
                        var count = await source.ReadAsync(chunk, timeout.Token);
                        if (count == 0) break;
                        await dest.WriteAsync(chunk.AsMemory(0, count), token);
                        total += count;
                        if (total > next) { log.Report($"{folder} · {total / 1048576} MB"); next += 10_485_760; }
                    }
                    dest.Position = 0;
                    var sum = Convert.ToHexString(await SHA256.HashDataAsync(dest, token));
                    if (!sum.Equals(hash, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("工具包校验失败。");
                    break;
                }
                catch (Exception ex) when (!token.IsCancellationRequested && url != urls[^1])
                {
                    log.Report("下载失败，切换来源 · " + ex.Message);
                }
            }
            token.ThrowIfCancellationRequested();
            log.Report($"已校验 {folder}，正在解压…");
            ZipFile.ExtractToDirectory(zip, staging);
            if (!Directory.Exists(target)) Directory.Move(Path.Combine(staging, folder), target);
        }
        finally { Directory.Delete(staging, true); }
    }

    public static async Task Build(string folder, IProgress<string> log, CancellationToken token)
    {
        string? home = Environment.GetEnvironmentVariable("JAVA_HOME");
        if (string.IsNullOrEmpty(home) || !File.Exists(Path.Combine(home, "bin", "javac.exe")) ||
            !File.Exists(Path.Combine(home, "release")) || !File.ReadLines(Path.Combine(home, "release")).Any(s => s.StartsWith("JAVA_VERSION=\"21.")))
        {
            await Install(JdkFolder, JavaHash, [
                "https://download.visualstudio.microsoft.com/download/pr/8655481c-e073-4a0f-9299-24a100f77097/b06c72832c1cb5c16bd85a1fba2c309d/microsoft-jdk-21.0.13.1-windows-x64.zip"
            ], log, token);
            home = Path.Combine(Tools, JdkFolder);
        }
        await Install(GradleFolder, GradleHash, [
            "https://downloads.gradle.org/distributions/gradle-8.12.1-bin.zip",
            "https://services.gradle.org/distributions/gradle-8.12.1-bin.zip"
        ], log, token);
        var info = new ProcessStartInfo(Path.Combine(home, "bin", "java.exe"))
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        info.Environment["JAVA_HOME"] = home;
        info.Environment["GRADLE_USER_HOME"] = Path.Combine(Tools, "cache");
        foreach (var arg in new[] {"-Dfile.encoding=UTF-8","-cp",Path.Combine(Tools,GradleFolder,"lib","gradle-launcher-8.12.1.jar"),
            "org.gradle.launcher.GradleMain","build","--console=plain","--no-daemon","--max-workers=4"})
            info.ArgumentList.Add(arg);
        using var process = new Process { StartInfo = info };
        void Line(object sender, DataReceivedEventArgs args)
        {
            if (!string.IsNullOrWhiteSpace(args.Data)) log.Report(args.Data);
        }
        process.OutputDataReceived += Line;
        process.ErrorDataReceived += Line;
        token.ThrowIfCancellationRequested();
        log.Report("开始构建 JAR…");
        process.Start();
        using var registration = token.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
        });
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        await process.WaitForExitAsync();
        token.ThrowIfCancellationRequested();
        if (process.ExitCode != 0) throw new Exception($"Gradle 退出码 {process.ExitCode}，请查看上方日志。");
    }
}
