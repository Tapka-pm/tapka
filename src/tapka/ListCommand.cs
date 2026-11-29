using System.CommandLine;
using Tapka.Terminal;

namespace Tapka;

internal static class ListCommand
{
    public static Command DeclareCommand(ITerminal terminal)
    {
        var query = new Argument<string?>("query")
        {
            Arity = ArgumentArity.ZeroOrOne,
            Description = "Filter by a substring of the package ID."
        };
        var explicitOnly = new Option<bool>("--explicit") { Description = "Show only explicitly installed packages." };
        var list = new Command("list", "List installed packages.") { query, explicitOnly };

        InventoryCommands.Configure(list, terminal, (inventory, _, result) =>
        {
            var packages = inventory.List(result.GetValue(query), result.GetValue(explicitOnly));
            if (packages.Count > 0)
            {
                terminal.Out.WriteLine("ID\tVERSION\tSELECTOR\tINSTALLATION");
                foreach (var package in packages)
                {
                    terminal.Out.WriteLine($"{package.Id}\t{package.Version}\t{package.Selector ?? "-"}\t{InventoryCommands.Installation(package)}");
                }
            }
        });

        return list;
    }
}
