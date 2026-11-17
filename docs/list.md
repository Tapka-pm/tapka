# `tapka list`

List installed packages, including dependencies and installation tools. This command works offline.

```text
tapka list [<query>] [--explicit]
```

```powershell
tapka list
tapka list dotnet
tapka list --explicit
tapka list dotnet --explicit
```

The results are sorted by package ID and show the active version, the saved version choice (`SELECTOR`), and whether the package was installed explicitly or automatically. A `-` in `SELECTOR` means no version choice was saved.

Use a query such as `dotnet` to match any part of a package ID, ignoring case. Use `--explicit` to show only packages installed explicitly. If no packages match, Tapka prints nothing.

Use [`tapka info`](info.md) to see details for a package from the list.
