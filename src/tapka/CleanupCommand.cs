using System.CommandLine;
using Tapka.Terminal;

namespace Tapka;

internal static class CleanupCommand
{
    public static Command DeclareCommand(ITerminal terminal)
    {
        var dryRun = new Option<bool>("--dry-run") { Description = "Show what would be removed." };
        var cleanup = new Command("cleanup", "Remove unused package versions and orphaned dependencies.") { dryRun };

        TapkaCli.ConfigureRemoval(cleanup, terminal, (removal, result, token) =>
            removal.RunAsync(result.GetValue(dryRun), token));

        return cleanup;
    }
}
