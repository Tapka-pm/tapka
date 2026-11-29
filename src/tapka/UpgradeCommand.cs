using System.CommandLine;
using Tapka.Terminal;

namespace Tapka;

internal static class UpgradeCommand
{
    public static Command DeclareCommand(ITerminal terminal)
    {
        var ids = new Argument<string[]>("package") { Arity = ArgumentArity.ZeroOrMore, Description = "Installed package IDs. Omit to upgrade all packages." };
        var upgrade = new Command("upgrade", "Upgrade installed packages using their saved selectors.") { ids };

        TapkaCli.Configure(upgrade, terminal, async (result, scope, http, cache, source, architecture, powerShell, token) =>
        {
            var installer = new PackageInstaller(scope, new PackageRepository(http, PackageRepository.DefaultSource), http, terminal, powerShell, cache);
            var selected = (result.GetValue(ids) ?? []).Select(id => PackageRepository.ValidateId(id.ToLowerInvariant())).ToArray();
            var origin = source is null ? null : new PackageRepository(http, source).Source;
            await installer.UpgradeAsync(selected, architecture, token, origin);
        });

        return upgrade;
    }
}
