using System.CommandLine;
using Tapka.Terminal;

namespace Tapka;

internal static class UpdateCommand
{
    public static Command DeclareCommand(ITerminal terminal)
    {
        var update = new Command("update", "Refresh local package catalogs.");

        TapkaCli.Configure(update, terminal, async (_, scope, _, cache, source, _, _, token) =>
        {
            using var installLock = await scope.AcquireInstallLockAsync(token);
            var sources = new HashSet<string>(StringComparer.Ordinal) { source ?? PackageRepository.DefaultSource };
            if (source is null && InstalledPackages.Exists(scope))
            {
                using var inventory = await InstalledPackages.OpenForReadAsync(scope, token);
                foreach (var entry in inventory.List())
                {
                    if (entry.Repository is not null) sources.Add(entry.Repository);
                }
            }
            foreach (var origin in sources) await cache.OpenAsync(origin, force: true, token);
        });

        return update;
    }
}
