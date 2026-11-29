using System.Diagnostics;
using System.Text.Json;
using Tapka.Terminal;

namespace Tapka;

internal sealed record PackageHooks(string Location, string? ObservedVersion, byte[]? VersionScript, byte[]? UninstallScript)
{
    internal static ProcessStartInfo PowerShell(string executable, string directory)
    {
        var start = new ProcessStartInfo(executable) { WorkingDirectory = directory };
        foreach (var argument in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass" })
            start.ArgumentList.Add(argument);
        return start;
    }

    // The recipe writes just its version. Capture the location from the same PowerShell process.
    private const string ProbeCommand = """
        $ErrorActionPreference = 'Stop'
        $catalog = [semver]$env:TAPKA_CATALOG_VERSION
        if ($catalog.ToString() -cne $env:TAPKA_CATALOG_VERSION) { throw 'Expected a SemVer catalog version.' }
        $result = @(& $env:TAPKA_VERSION_SCRIPT)
        if (!$? -or $LASTEXITCODE) { throw "Version script failed ($LASTEXITCODE)." }
        if ($result.Count -eq 0) { return }
        if ($result.Count -ne 1 -or $result[0] -isnot [string]) { throw 'Expected one SemVer string.' }
        $version = [semver]$result[0]
        if ($version.ToString() -cne $result[0]) { throw 'Expected one canonical SemVer string.' }
        ConvertTo-Json -Compress @{version=$result[0]; location=$env:TAPKA_INSTALL_LOCATION; older=($version -lt $catalog)}
        """;

    internal sealed record Observation(string Version, string Location, bool Older);

    internal static async Task<Observation?> ProbeAsync(string shell, string script, string catalogVersion, string? location,
        ITerminal output, CancellationToken token)
    {
        var start = PowerShell(shell, Path.GetDirectoryName(script)!);
        start.Environment["TAPKA_VERSION_SCRIPT"] = script;
        start.Environment["TAPKA_CATALOG_VERSION"] = catalogVersion;
        start.Environment["TAPKA_INSTALL_LOCATION"] = location;
        start.ArgumentList.Add("-Command");
        start.ArgumentList.Add(ProbeCommand);
        string result = "";
        await InstallProcess.RunAsync(start, "version script", output, token, async (process, deadline) =>
            result = await process.StandardOutput.ReadToEndAsync(deadline));
        if (string.IsNullOrWhiteSpace(result)) return null;
        try
        {
            using var document = JsonDocument.Parse(result);
            var root = document.RootElement;
            var path = root.GetProperty("location").GetString();
            if (!Path.IsPathFullyQualified(path ?? ""))
                throw new IOException("The version script must set TAPKA_INSTALL_LOCATION to the full installation directory.");
            return new Observation(root.GetProperty("version").GetString()!, path!, root.GetProperty("older").GetBoolean());
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new IOException("Unexpected output from the version script.", error);
        }
    }

    internal async Task UninstallAsync(string shell, string directory, string catalogVersion, ITerminal output, CancellationToken token)
    {
        if (UninstallScript is null)
        {
            if (VersionScript is null) return;
            var probe = Path.Combine(directory, "get_version.ps1");
            await File.WriteAllBytesAsync(probe, VersionScript, token);
            if (await ProbeAsync(shell, probe, catalogVersion, Location, output, token) is not null)
                throw new IOException("Remove the application in Windows, then run tapka uninstall again.");
            return;
        }
        var script = Path.Combine(directory, "uninstall.ps1");
        await File.WriteAllBytesAsync(script, UninstallScript, token);
        var start = PowerShell(shell, directory);
        foreach (var argument in new[] { "-File", script, "-InstallLocation", Location }) start.ArgumentList.Add(argument);
        await InstallProcess.RunAsync(start, "uninstall script", output, token, timeout: TimeSpan.FromHours(1));
    }
}
