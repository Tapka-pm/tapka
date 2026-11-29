using System.CommandLine;
using System.Text.RegularExpressions;
using Tapka.Terminal;

namespace Tapka;

internal static class ListCommand
{
    public static Command DeclareCommand(ITerminal terminal)
    {
        var query = new Argument<string?>("query")
        {
            Arity = ArgumentArity.ZeroOrOne,
            Description = "Filter package IDs by a case-insensitive regular expression."
        };
        var rootOnly = new Option<bool>("--root-only") { Description = "Show only explicitly installed packages." };
        var list = new Command("list", "List installed packages.") { query, rootOnly };
        list.Aliases.Add("ls");

        InventoryCommands.Configure(list, terminal, (inventory, _, result) =>
        {
            var packages = inventory.List(result.GetValue(rootOnly));
            if (result.GetValue(query) is { } pattern)
            {
                var regex = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
                packages = packages.Where(package => regex.IsMatch(package.Id)).ToArray();
            }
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
