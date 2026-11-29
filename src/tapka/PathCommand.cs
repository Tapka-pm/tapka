using System.CommandLine;
using Tapka.Terminal;

namespace Tapka;

internal static class PathCommand
{
    public static Command DeclareCommand(ITerminal terminal)
    {
        var pathId = new Argument<string>("id") { Description = "Installed package ID." };
        var path = new Command("path", "Print the installed package directory.") { pathId };

        InventoryCommands.Configure(path, terminal, (inventory, scope, result) =>
        {
            var id = InventoryCommands.ReadId(result, pathId);
            var package = inventory.Find(id) ?? throw InventoryCommands.NotInstalled(id);
            var directory = inventory.Hooks(id)?.Location ?? Path.Combine(scope.Root, package.PackagePath);
            if (!Directory.Exists(directory))
            {
                throw new IOException($"Package directory '{directory}' is missing.");
            }
            terminal.Out.WriteLine(directory);
        }, needsPackageFiles: true);

        return path;
    }
}
