# `tapka path`

Print the full path to the active version's package directory. This command works offline and prints the path on its own line.

```text
tapka path <id>
```

In PowerShell, you can pass the result directly to `Set-Location`.

```powershell
tapka path git
Set-Location (tapka path git)
```

Use the package ID from [`tapka list`](list.md). Tapka reports an error if the package isn't installed or its directory is missing.
