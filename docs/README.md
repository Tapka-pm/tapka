# Tapka user guide

Tapka installs portable apps for your Windows account and manages MSI applications such as Epic Games Launcher.

## Get started

The Tapka installer requires Windows x64 and an internet connection. Run this in Windows PowerShell or PowerShell 7.

```powershell
irm https://raw.githubusercontent.com/Tapka-pm/tapka/master/install.ps1 | iex
tapka --help
```

You can also download `tapka-setup-win-x64.exe`, run it, and open a new terminal before running `tapka --help`. [Tapka releases](https://github.com/Tapka-pm/tapka/releases/latest)

## Commands

| Command | What it does |
| --- | --- |
| [`install`](install.md) | Install a package from a catalog. |
| [`uninstall`](uninstall.md) | Remove an installed package and its public commands. |
| [`update`](update.md) | Refresh the package catalogs. |
| [`upgrade`](upgrade.md) | Upgrade installed packages. |
| [`list`](list.md) | See which packages are installed. |
| [`info`](info.md) | See details about an installed package. |
| [`path`](path.md) | Print an installed package's directory. |
| [`cleanup`](cleanup.md) | Remove unused package versions and dependencies. |

Run `tapka <command> --help` for help with a specific command. Run `tapka --version` to check your Tapka version.
