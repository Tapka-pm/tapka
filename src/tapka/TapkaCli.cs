using Microsoft.Data.Sqlite;
using System.CommandLine;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Tapka.Terminal;

namespace Tapka;

internal static class TapkaCli
{
    internal static Task<int> RunAsync(string[] args, ITerminal terminal)
    {
        var root = new RootCommand("Portable package manager for Windows.")
        {
            InstallCommand.DeclareCommand(terminal),
            UpdateCommand.DeclareCommand(terminal),
            UpgradeCommand.DeclareCommand(terminal),
            ListCommand.DeclareCommand(terminal),
            InfoCommand.DeclareCommand(terminal),
            PathCommand.DeclareCommand(terminal),
            CleanupCommand.DeclareCommand(terminal),
            UninstallCommand.DeclareCommand(terminal)
        };

        return root.Parse(args).InvokeAsync(new InvocationConfiguration { Output = terminal.Out, Error = terminal.Error });
    }

    internal static void ConfigureRemoval(Command command, ITerminal terminal,
        Func<PackageCleanup, ParseResult, CancellationToken, Task<int>> run)
    {
#if TAPKA_TEST_BUILD
        var testRoot = new Option<string>("--root") { Description = "Absolute test installation directory.", Required = true };
        command.Options.Add(testRoot);
#endif
        command.SetAction(async (result, token) =>
        {
            try
            {
                if (!OperatingSystem.IsWindows()) throw new InvalidOperationException($"{command.Name} requires Windows.");
#if TAPKA_TEST_BUILD
                var scope = InstallScope.Create(result.GetValue(testRoot));
#else
                var scope = InstallScope.Create();
#endif
                return await run(new PackageCleanup(scope, terminal), result, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                terminal.Error.WriteLine($"tapka: {command.Name} cancelled.");
                return 130;
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
                InvalidOperationException or SqliteException or ArgumentException or Win32Exception or System.Text.Json.JsonException)
            {
                terminal.Error.WriteLine($"tapka: {error.Message}");
                return 1;
            }
        });
    }

    public static void Configure(Command command, ITerminal terminal,
        Func<ParseResult, InstallScope, HttpClient, CatalogCache, string?, string, string?, CancellationToken, Task> action)
    {
        var source = new Option<string>("--repository") { Description = "HTTPS base URL or local path to a Tapka package repository." };
        command.Options.Add(source);

#if TAPKA_TEST_BUILD
        var testRoot = new Option<string>("--root") { Description = "Absolute test installation directory.", Required = true };
        var fixturesOption = new Option<string>("--fixture-downloads") { Description = "Directory containing local integration test downloads." };
        command.Options.Add(testRoot);
        command.Options.Add(fixturesOption);
#endif
        command.SetAction(async (result, cancellationToken) =>
        {
            var architecture = RuntimeInformation.OSArchitecture switch
            {
                Architecture.X64 => "x64",
                Architecture.Arm64 => "arm64",
                _ => null
            };
            if (!OperatingSystem.IsWindows() || architecture is null)
            {
                terminal.Error.WriteLine("tapka: installation requires Windows x64 or ARM64.");
                return 1;
            }

            try
            {
#if TAPKA_TEST_BUILD
                var scope = InstallScope.Create(result.GetValue(testRoot));
                var fixtures = result.GetValue(fixturesOption);
                using var http = fixtures is null ? new HttpClient() : new HttpClient(new TestDownloads(fixtures));
                var powerShell = fixtures is null ? PackageInstaller.FindSystemPowerShell() : null;
#else
                var scope = InstallScope.Create();
                using var http = new HttpClient();
                var powerShell = PackageInstaller.FindSystemPowerShell();
#endif
                var cache = new CatalogCache(scope, http, terminal);
                await action(result, scope, http, cache, result.GetValue(source), architecture, powerShell, cancellationToken);
                return 0;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                terminal.Error.WriteLine($"tapka: {command.Name} cancelled.");
                return 130;
            }
            catch (OperationCanceledException)
            {
                terminal.Error.WriteLine("tapka: the repository request timed out.");
                return 1;
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException
                or HttpRequestException or InvalidOperationException or Win32Exception or System.Security.SecurityException
                or ArgumentException or SqliteException)
            {
                terminal.Error.WriteLine($"tapka: {error.Message}");
                return 1;
            }
        });
    }
}
