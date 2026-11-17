# `tapka upgrade`

Upgrade installed packages according to the version or alias saved when they were installed.

```text
tapka upgrade [<package>...] [--repository <source>]
```

```powershell
tapka upgrade
tapka upgrade git powershell
tapka upgrade tapka
```

With no package IDs, Tapka checks all installed packages, including dependencies, installation tools, and Tapka itself. Give one or more installed package IDs to check just those packages and the dependencies they need. If you name a package that is missing, install it with [`tapka install`](install.md) first.

## How versions are chosen

- A package following an alias such as `latest` or `lts` moves to the release that alias currently points to. That can be an older release if the catalog moves the alias back.
- A package pinned to an exact version keeps that version. Use [`tapka install`](install.md) with a new version or alias to change it. For example, `tapka install tapka@latest` switches a pinned Tapka installation to `latest`.
- Automatically installed packages without a saved version choice follow `latest`.

Tapka uses each installed package's recorded catalog, or the official catalog if no source was recorded. Use `--repository <source>` to look up releases in a specific catalog for this run. The source can be a local catalog directory or an HTTPS catalog base URL. See [update](update.md) for when catalogs refresh.

## After the upgrade

Tapka shows progress and reports how many package versions changed or that all selected packages are up to date. Programs you start after the upgrade use the active versions. Programs that are already running continue using their original versions and dependencies. Use [`tapka cleanup`](cleanup.md) to remove versions that are no longer needed.
