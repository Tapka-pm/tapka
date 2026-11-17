# `tapka info`

Show details about the active version of an installed package. This command works offline.

```text
tapka info <id>
```

```powershell
tapka info git
```

Use the package ID from [`tapka list`](list.md). Tapka reports an error if the package isn't installed.

The output includes the active version, the saved version or alias (`Selector`), whether the package was installed explicitly or automatically, its directory and architecture, its catalog, the download URL and checksum, and when it was first installed or last changed version. A `Selector` of `(none)` means no version choice was saved. Some information may appear as `(unknown)` for older installations.

| Section | What it shows |
| --- | --- |
| `Commands` | The commands the package provides and the files they run. |
| `Dependencies` | Packages it needs, including any alternate names it uses for their commands. |
| `Required by` | Installed packages that depend on it directly. |
| `Installation tools` | The Tapka-managed tools and versions used to install this version. |
| `Used to install` | Active package versions installed using this tool version. |

Use [`tapka path`](path.md) when you only need the directory.
