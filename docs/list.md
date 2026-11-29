# `tapka list`

List installed packages, including dependencies and installation tools. The `tapka ls` alias works the same way. This command works offline.

```text
tapka list [<query>] [--root-only]
tapka ls [<query>] [--root-only]
```

```powershell
tapka list
tapka list dotnet
tapka ls '^dotnet-runtime(-[0-9]+)?$'
tapka list --root-only
tapka list dotnet --root-only
```

The results are sorted by package ID and show the active version, the saved version choice (`SELECTOR`), and whether the package was installed explicitly or automatically. A `-` in `SELECTOR` means no version choice was saved.

The query is a case-insensitive .NET regular expression matched against package IDs. `dotnet` matches anywhere in the ID, while `^dotnet-runtime$` matches that ID exactly. Use `--root-only` to show only packages installed explicitly. If no packages match, Tapka prints nothing. An invalid regular expression is reported as an error.

Use [`tapka info`](info.md) to see details for a package from the list.
