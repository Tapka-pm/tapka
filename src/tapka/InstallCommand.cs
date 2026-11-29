using System.CommandLine;
using Tapka.Terminal;

namespace Tapka;

public static class InstallCommand
{
    public static Command DeclareCommand(ITerminal terminal)
    {
        var package = new Argument<string>("package") { Description = "Package ID or ID@version-or-alias. Defaults to the latest release." };
        var install = new Command("install", "Install a package for the current user.") { package };

        TapkaCli.Configure(install, terminal, async (result, scope, http, cache, source, architecture, powerShell, token) =>
        {
            var reference = result.GetRequiredValue(package).Split('@', 2);
            var selector = reference.Length == 2 ? reference[1] : "latest";
            if (string.IsNullOrWhiteSpace(reference[0]) || string.IsNullOrWhiteSpace(selector))
                throw new ArgumentException("Specify a package ID as <package> or <package>@<version-or-alias>.");
            var repository = new PackageRepository(http, source ?? PackageRepository.DefaultSource);
            var installer = new PackageInstaller(scope, repository, http, terminal, powerShell, cache);
            await installer.InstallAsync(PackageRepository.ValidateId(reference[0].ToLowerInvariant()), selector, architecture, token);
        });

        return install;
    }
}
