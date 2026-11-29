using System.CommandLine;
using Tapka.Terminal;

namespace Tapka;

internal static class UninstallCommand
{
    public static Command DeclareCommand(ITerminal terminal)
    {
        var uninstallId = new Argument<string>("package") { Description = "Installed package ID." };
        var uninstall = new Command("uninstall", "Disable a package's public commands and remove unused versions.") { uninstallId };

        TapkaCli.ConfigureRemoval(uninstall, terminal, (removal, result, token) =>
            removal.RunAsync(false, token, PackageRepository.ValidateId(result.GetRequiredValue(uninstallId).ToLowerInvariant())));

        return uninstall;
    }
}
