# `tapka install`

Install a package from a Tapka catalog. Portable packages live in your Tapka directory. MSI packages use Windows Installer and may prompt for elevation. The release must have a download for your Windows architecture, x64 or ARM64.

```text
tapka install <package>[@<version-or-alias>] [--repository <source>]
```

| Example | What it installs |
| --- | --- |
| `tapka install git` | The Git release marked `latest`. |
| `tapka install epic-games-store` | Epic Games Launcher on Windows x64. An existing launcher with an equal or newer file timestamp is adopted. |
| `tapka install dotnet-runtime@lts` | The .NET runtime release marked `lts`. |
| `tapka install git@2.56.1.windows.1` | This exact Git release, if it is available in the catalog. |

Tapka saves your version choice for future [upgrades](upgrade.md). An alias follows the release it points to in the catalog. An exact release version pins the package. Run `install` again with a different version or alias to change your choice.

## What happens during installation

Tapka installs dependencies first and verifies each supplied download checksum. For portable packages it extracts an archive, runs a PowerShell setup script, or does both. Supported archive formats are ZIP, TAR, TAR.GZ, 7z, RAR, and TAR.XZ. Tapka can install tools such as PowerShell 7 and 7-Zip automatically when needed.

For MSI packages, Tapka runs the catalog's version script before downloading. Epic's recipe compares the launcher's executable modification time against the MSI publication timestamp, both encoded in UTC as `YYYYMMDD.HHmm.ss` with numeric components. Tapka installs the MSI when needed, then records the observed version and installation directory. If the MSI retains an older file timestamp, Tapka remembers that it already applied this release to that file version.

In an interactive terminal, progress for the package and its dependencies updates in place. With redirected output, Tapka prints the final progress summary. Tapka reuses saved files when the selected version is already installed and usable.

## Run the installed program

Tapka makes the commands provided by an explicitly installed package available on your `PATH`. Open a new terminal before running them. For example, run `git --version` after installing `git`. If another program with the same command name takes precedence on `PATH`, Tapka reports its path.

Commands from automatically installed dependencies are available to the packages that need them. To run a dependency directly from your terminal, explicitly install it, for example with `tapka install 7zip`.

## Choose a catalog

By default, Tapka looks up package IDs and versions in the official catalog. [Tapka package catalog](https://github.com/Tapka-pm/packages)

`--repository <source>` accepts a local Tapka catalog directory or an HTTPS catalog base URL.

```powershell
tapka install git --repository ..\packages
```

A local catalog can still require an internet connection to download the program. Use catalogs you trust, since packages can run setup scripts. See [update](update.md) for when Tapka refreshes catalogs.
