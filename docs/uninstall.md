# `tapka uninstall`

```text
tapka uninstall <package>
```

Use the package ID from `tapka list`. For example, `tapka uninstall git` withdraws Git's public commands immediately. The command works offline.

For packages with an uninstall script, Tapka runs the copy saved with the active release and supplies the installation directory as `-InstallLocation`. For example, `tapka uninstall epic-games-store` opens the launcher's Windows Installer removal dialog. Cancelling the dialog or encountering a script error keeps the registration and script for a retry. If the launcher was already removed in Windows, the command clears its Tapka registration.

Programs already running can finish with their original versions and dependencies. Tapka deletes unused versions immediately. Run `tapka cleanup` after those programs exit to delete the deferred files. If Windows kept a public launcher open, new invocations of that launcher report that the command is unavailable.

If another installed package requires Git, Tapka keeps it as an automatic dependency. That package can still use its private Git commands.

To remove dependencies that became unused after uninstalling a package, run [`tapka cleanup`](cleanup.md).
