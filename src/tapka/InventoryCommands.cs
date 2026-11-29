using Microsoft.Data.Sqlite;
using System.CommandLine;
using System.Text.RegularExpressions;
using Tapka.Terminal;

namespace Tapka;

internal static class InventoryCommands
{
    internal static void Configure(Command command, ITerminal terminal, Action<InstalledPackages, InstallScope, ParseResult> action,
        bool needsPackageFiles = false)
    {
#if TAPKA_TEST_BUILD
        var testRoot = new Option<string>("--root") { Description = "Absolute test installation directory.", Required = true };
        command.Options.Add(testRoot);
#endif
        command.SetAction(async (result, cancellationToken) =>
        {
            try
            {
#if TAPKA_TEST_BUILD
                var scope = InstallScope.Create(result.GetValue(testRoot));
#else
                var scope = InstallScope.Create();
#endif
                if (needsPackageFiles && CleanupJournal.HasPending(scope.Root))
                {
                    using var installLock = await scope.AcquireInstallLockAsync(cancellationToken);
                    using var writable = InstalledPackages.OpenForInstall(scope, cancellationToken);
                    await CleanupJournal.RecoverAsync(scope, writable, terminal.Error.WriteLine, cancellationToken);
                    action(writable, scope, result);
                    return 0;
                }
                using var inventory = await InstalledPackages.OpenForReadAsync(scope, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                action(inventory, scope, result);
                return 0;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return 130;
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException
                or InvalidOperationException or SqliteException or ArgumentException or RegexMatchTimeoutException or System.Text.Json.JsonException)
            {
                terminal.Error.WriteLine($"tapka: {error.Message}");
                return 1;
            }
        });
    }

    internal static string ReadId(ParseResult result, Argument<string> argument) =>
        PackageRepository.ValidateId(result.GetRequiredValue(argument).ToLowerInvariant());

    internal static IOException NotInstalled(string id) => new($"Package '{id}' is not installed.");
    internal static string Installation(InstalledPackage package) => package.Selector is null ? "automatic" : "explicit";
}
