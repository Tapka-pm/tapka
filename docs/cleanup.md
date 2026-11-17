# `tapka cleanup`

Free disk space by removing old package versions and automatically installed packages that are no longer needed. Cleanup works offline.

```text
tapka cleanup [--dry-run]
```

```powershell
tapka cleanup --dry-run
tapka cleanup
```

Use `--dry-run` to preview the versions Tapka would remove and see why others would be kept. Run `tapka cleanup` to remove the unused versions.

Tapka keeps the active versions of explicitly installed packages, Tapka itself, and installation tools such as PowerShell, 7-Zip, and 7zr, along with all the packages they depend on. It also keeps versions and dependencies used by running programs, including programs started before an upgrade.

Tapka reports why it skips versions with files in use or versions it can't safely remove. If a version is in use, close the program using it and try cleanup again. When there's nothing to remove, Tapka prints `No unused packages to remove.`
