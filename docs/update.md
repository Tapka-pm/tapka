# `tapka update`

Refresh Tapka's local copies of package catalogs so future installs and upgrades can see the releases currently offered. To apply those releases to installed packages, run [`tapka upgrade`](upgrade.md).

```text
tapka update [--repository <source>]
```

`tapka update` refreshes the official catalog and any catalogs recorded for your installed packages. Use `--repository` with a local catalog directory or an HTTPS catalog base URL to refresh just that catalog.

```powershell
tapka update
tapka update --repository ..\packages
```

Tapka reports each successful refresh. If a refresh fails, Tapka reports the error and keeps the previous copy of that catalog if one exists.

## Automatic refreshes

`install` and `upgrade` refresh a catalog when they need it and the local copy is missing or at least 24 hours old. Set `TAPKA_NO_AUTO_UPDATE=1` to use the saved copies until you refresh them manually. If a required catalog has no saved copy, run `tapka update` for that catalog first.
