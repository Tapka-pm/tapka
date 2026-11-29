using System.CommandLine;
using Tapka.Terminal;

namespace Tapka;

internal static class InfoCommand
{
    public static Command DeclareCommand(ITerminal terminal)
    {
        var infoId = new Argument<string>("id") { Description = "Installed package ID." };
        var info = new Command("info", "Show details about an installed package.") { infoId };

        InventoryCommands.Configure(info, terminal, (inventory, scope, result) =>
        {
            var id = InventoryCommands.ReadId(result, infoId);
            var (package, manifest, requiredBy, installationTools, usedToInstall) = inventory.Details(id) ?? throw InventoryCommands.NotInstalled(id);
            var hooks = inventory.Hooks(id);
            var directory = hooks?.Location ?? Path.Combine(scope.Root, package.PackagePath);
            terminal.Out.WriteLine($"ID: {id}");
            terminal.Out.WriteLine($"Version: {package.Version}");
            if (hooks?.ObservedVersion is { } observed) terminal.Out.WriteLine($"Observed version: {observed}");
            terminal.Out.WriteLine($"Selector: {package.Selector ?? "(none)"}");
            terminal.Out.WriteLine($"Installation: {InventoryCommands.Installation(package)}");
            terminal.Out.WriteLine($"Path: {directory}");
            terminal.Out.WriteLine($"Architecture: {Known(package.Architecture)}");
            terminal.Out.WriteLine($"Repository: {Known(package.Repository)}");
            terminal.Out.WriteLine($"Download URL: {Known(package.DownloadUrl)}");
            terminal.Out.WriteLine($"Checksum: {Known(package.Checksum)}");
            terminal.Out.WriteLine($"Installed at: {Known(package.InstalledAt)}");
            terminal.Out.WriteLine($"Version changed at: {Known(package.VersionChangedAt)}");
            PrintItems(terminal.Out, "Commands", manifest.Commands.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                .Select(pair => $"{pair.Key} -> {pair.Value}"));
            PrintItems(terminal.Out, "Dependencies", manifest.Dependencies.Select(dependency =>
                dependency.Rename.Count == 0 ? dependency.Id :
                $"{dependency.Id} ({string.Join(", ", dependency.Rename.Select(pair => $"{pair.Key} -> {pair.Value}"))})"));
            PrintItems(terminal.Out, "Required by", requiredBy);
            PrintItems(terminal.Out, "Installation tools", installationTools.Select(tool => $"{tool.Id} {tool.Version}"));
            PrintItems(terminal.Out, "Used to install", usedToInstall.Select(consumer => $"{consumer.Id} {consumer.Version}"));
        });

        return info;
    }

    private static string Known(string? value) => value ?? "(unknown)";

    private static void PrintItems(TextWriter output, string label, IEnumerable<string> items)
    {
        output.WriteLine($"{label}:");
        foreach (var item in items.DefaultIfEmpty("(none)"))
        {
            output.WriteLine($"  {item}");
        }
    }
}
