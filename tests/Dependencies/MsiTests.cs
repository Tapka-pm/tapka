using System.Text;
using System.Text.Json;
using Tapka;
using Tapka.Terminal;

internal static class MsiTests
{
    public static async Task RunAsync(string shell)
    {
        var root = Directory.CreateTempSubdirectory("tapka msi tests ").FullName;
        var location = Directory.CreateDirectory(Path.Combine(root, "external application")).FullName;
        var stamp = Path.Combine(location, "version");
        var repo = Path.Combine(root, "catalog");
        var recipe = Directory.CreateDirectory(Path.Combine(repo, "packages", "demo")).FullName;
        var scope = InstallScope.Create(Path.Combine(root, "tapka"));
        var downloads = new FixtureDownloads();
        using var http = new HttpClient(downloads);
        var terminal = new SystemTerminal();
        var token = CancellationToken.None;
        var installer = new PackageInstaller(scope, new PackageRepository(http, repo), http, terminal, shell,
            installMsi: async (msi, _, ct) => await File.WriteAllTextAsync(stamp, await File.ReadAllTextAsync(msi, ct), ct));
        var cleanup = new PackageCleanup(scope, terminal);
        const string url = "https://fixtures.tapka.invalid/demo/installer.msi";
        const string first = "20260924.1332.57";
        const string next = "20261106.0.0";
        void Publish(string version)
        {
            var target = new { download = new { url }, install = new { type = "msi", uninstall = "remove.ps1" }, commands = new { } };
            File.WriteAllText(Path.Combine(recipe, "config.json"), JsonSerializer.Serialize(new
            {
                id = "demo", get_version = "probe.ps1", versions = new Dictionary<string, object>
                {
                    ["latest"] = new { type = "alias", to = version },
                    [version] = new { type = "package", dependencies = Array.Empty<string>(), architectures = new { x64 = target } }
                }
            }));
            downloads.Payloads[url] = Encoding.UTF8.GetBytes(version);
            File.WriteAllText(Path.Combine(recipe, "remove.ps1"), $$"""
                param([string]$InstallLocation)
                $ErrorActionPreference = 'Stop'
                if (Test-Path -LiteralPath (Join-Path $InstallLocation 'cancel')) { exit 42 }
                $file = Join-Path $InstallLocation 'version'
                if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
                [IO.File]::WriteAllText((Join-Path $InstallLocation 'removed'), '{{version}}')
                """);
        }
        Task Install() => installer.InstallAsync("demo", "latest", "x64", token);
        Task Upgrade() => installer.UpgradeAsync([], "x64", token);
        async Task Remove()
        {
            if (await cleanup.RunAsync(false, token, "demo") != 0) throw new Exception("Uninstall failed.");
        }
        static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }
        try
        {
            Publish(first);
            File.WriteAllText(Path.Combine(recipe, "probe.ps1"), $$"""
                $env:TAPKA_INSTALL_LOCATION = '{{location.Replace("'", "''")}}'
                $file = Join-Path $env:TAPKA_INSTALL_LOCATION 'version'
                if (Test-Path -LiteralPath $file) { [IO.File]::ReadAllText($file) }
                """);
            await Install();
            Check(downloads.Requests == 1 && File.ReadAllText(stamp) == first, "Fresh install failed.");
            await Install();
            Check(downloads.Requests == 1, "Repeated installation downloaded the MSI.");
            await Remove();

            File.WriteAllText(stamp, "20261105.59.1");
            await Install();
            Check(downloads.Requests == 1, "Adopting a newer application downloaded the MSI.");
            Publish(next);
            await Upgrade();
            Check(downloads.Requests == 2 && File.ReadAllText(stamp) == next, "Upgrade did not install the new MSI.");
            Directory.Move(repo, repo + ".offline");
            var cancel = Path.Combine(location, "cancel");
            File.WriteAllText(cancel, "");
            try { await Remove(); throw new Exception("Expected cancellation."); }
            catch (IOException e) when (e.Message.Contains("42")) { }
            using (var inventory = await InstalledPackages.OpenForReadAsync(scope, token))
                Check(inventory.Find("demo")?.Version == next && inventory.Hooks("demo")?.UninstallScript is not null,
                    "Failed uninstall lost the active package or hook.");
            File.Delete(cancel);
            await Remove();
            Check(!File.Exists(stamp) && File.ReadAllText(Path.Combine(location, "removed")) == next,
                "Offline retry did not use the new uninstall script.");

            Directory.Move(repo + ".offline", repo);
            await Install();
            File.Delete(stamp);
            await Upgrade();
            Check(!File.Exists(stamp), "Upgrade reinstalled an externally removed application.");
            await Remove();
            using var empty = await InstalledPackages.OpenForReadAsync(scope, token);
            Check(empty.Find("demo") is null && empty.Hooks("demo") is null, "External removal left a registration.");
            Console.WriteLine("MSI lifecycle tests passed.");
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
