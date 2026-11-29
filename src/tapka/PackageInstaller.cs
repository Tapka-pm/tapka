using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using Tapka.Progress;
using Tapka.Terminal;

namespace Tapka;

internal sealed class PackageInstaller(InstallScope scope, PackageRepository repository, HttpClient http, ITerminal terminal, string? systemPowerShell,
    CatalogCache? catalog = null, bool refreshCatalog = false,
    Func<string, ITerminal, CancellationToken, Task>? installMsi = null)
{
    public Task InstallAsync(string id, string version, string architecture, CancellationToken cancellationToken,
        bool verifyTapka = false, bool trackLatest = false) =>
        ApplyAsync([id], version, architecture, cancellationToken, verifyTapka, trackLatest, null);

    public Task UpgradeAsync(string[] ids, string architecture, CancellationToken cancellationToken, string? sourceOverride = null) =>
        ApplyAsync(ids, null, architecture, cancellationToken, false, false, sourceOverride);

    private async Task ApplyAsync(string[] ids, string? version, string architecture, CancellationToken cancellationToken,
        bool verifyTapka, bool trackLatest, string? sourceOverride)
    {
        using var installLock = await scope.AcquireInstallLockAsync(cancellationToken);
        using var inventory = InstalledPackages.OpenForInstall(scope, cancellationToken);
        if (CleanupJournal.HasPending(scope.Root))
            await CleanupJournal.RecoverAsync(scope, inventory, terminal.Error.WriteLine, cancellationToken);
        Directory.CreateDirectory(scope.PackagesDirectory);
        var upgrade = version is null;
        var installed = inventory.List().ToDictionary(package => package.Id);
        if (upgrade)
        {
            ids = ids.Length == 0 ? installed.Keys.Order(StringComparer.Ordinal).ToArray() : ids.Distinct().ToArray();
            foreach (var id in ids)
            {
                if (!installed.ContainsKey(id)) throw new IOException($"Package '{id}' is not installed.");
            }
        }

        var deps = ids.ToDictionary(id => id, id => new Dep { Name = id }, StringComparer.Ordinal);
        var updated = 0;
        await Dep.RunAsync(terminal, ids.Select(id => deps[id]).ToArray(), ApplyPackagesAsync, cancellationToken);
        if (upgrade)
            terminal.Out.WriteLine(updated == 0 ? "All selected packages are up to date." : $"Updated {updated} package(s).");

        async Task ApplyPackagesAsync(ITerminal output)
        {
            var currentManifests = inventory.ReadManifests(installed.Keys);
            var manifests = new Dictionary<string, PackageManifest>(currentManifests);
            var selected = new Dictionary<string, InstalledPackage>(installed);
            var shims = new PackageShims(scope.Root);
            var plan = new List<(PackageRelease Release, PackageRepository Repository)>();
            var installationTools = new List<(InstalledPackage Package, InstalledPackage Tool)>();
            var downloads = new HashSet<string>();
            var visiting = new HashSet<string>();
            var resolved = new HashSet<string>();
            var repositories = new Dictionary<string, PackageRepository>(StringComparer.Ordinal);

            string PackageDirectory(InstalledPackage package) => Path.Combine(scope.Root, package.PackagePath);

            async Task<PackageRepository> ReadRepositoryAsync(string source)
            {
                if (!repositories.TryGetValue(source, out var result))
                {
                    result = catalog is null
                        ? new PackageRepository(http, source)
                        : await catalog.OpenAsync(source, refreshCatalog, cancellationToken, output);
                    repositories.Add(source, result);
                }
                return result;
            }

            (string? Path, InstalledPackage? Package) ExistingPowerShell()
            {
                if (selected.TryGetValue("powershell", out var package) &&
                    manifests["powershell"].Commands.TryGetValue("pwsh.exe", out var target))
                {
                    var path = Path.Combine(PackageDirectory(package), target);
                    if (File.Exists(path)) return (path, package);
                }
                return (systemPowerShell, null);
            }

            var powerShell = ExistingPowerShell();

            async Task ResolveAsync(string id, string? requestedVersion, string? parentSource, Dep? parent = null)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var alreadyResolved = resolved.Contains(id);
                if (!alreadyResolved && !visiting.Add(id)) throw new IOException($"Dependency cycle at package '{id}'.");

                if (!deps.TryGetValue(id, out var dep))
                {
                    dep = new Dep { Name = id };
                    deps.Add(id, dep);
                }
                parent?.Add(dep);
                if (alreadyResolved) return;
                dep.SetStatus(DepStatus.Awaiting, detail: "Resolving");

                var previous = installed.GetValueOrDefault(id);
                var source = upgrade
                    ? sourceOverride ?? previous?.Repository ?? (previous is null ? parentSource : null) ?? repository.Source
                    : repository.Source;
                if (previous is { IsPinned: true } && (upgrade || inventory.Hooks(id)?.VersionScript is null) &&
                    (requestedVersion is null || !refreshCatalog && requestedVersion == previous.Version))
                {
                    var manifest = currentManifests[id];
                    CheckInstalled(previous, manifest);
                    dep.Name = $"{id} {previous.Version}";
                    dep.SetStatus(DepStatus.Installed, detail: "Pinned");
                    foreach (var dependency in manifest.Dependencies)
                    {
                        await ResolveAsync(dependency.Id, null, source, dep);
                    }
                }
                else
                {
                    var origin = await ReadRepositoryAsync(source);
                    var release = await origin.ResolveAsync(id, requestedVersion ?? previous?.Selector ?? "latest",
                        architecture, cancellationToken);
                    dep.Name = $"{id} {release.Version}";
                    var manifest = new PackageManifest(release.Dependencies, release.Commands);
                    var existing = previous?.Version == release.Version ? previous : inventory.FindVersion(id, release.Version);
                    var relativePath = Path.Combine("packages", id, release.Version);
                    if (existing is not null)
                    {
                        if (existing.Version != release.Version ||
                            existing.Architecture is not null && existing.Architecture != architecture ||
                            existing.Repository is not null && existing.Repository != origin.Source &&
                                (release.Checksum is null || !string.Equals(existing.Checksum, release.Checksum, StringComparison.OrdinalIgnoreCase)))
                        {
                            throw new IOException($"The saved installation of '{id}' {release.Version} conflicts with the requested release.");
                        }
                        CheckInstalled(existing, manifest);
                    }
                    else if (Directory.Exists(Path.Combine(scope.Root, relativePath)) || File.Exists(Path.Combine(scope.Root, relativePath)))
                    {
                        throw new IOException($"Package directory '{relativePath}' already exists without a registered installation.");
                    }
                    else
                    {
                        downloads.Add(id);
                    }

                    var selector = requestedVersion is null ? previous?.Selector :
                        trackLatest && previous is not { IsPinned: true } ? previous?.Selector ?? "latest" : requestedVersion;
                    var now = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
                    var package = existing ?? new InstalledPackage(id, release.Version, selector, architecture, origin.Source,
                        release.DownloadUrl.AbsoluteUri, release.Checksum, now, now, relativePath);
                    selected[id] = package with
                    {
                        Selector = selector,
                        InstalledAt = previous is null ? now : previous.InstalledAt,
                        VersionChangedAt = previous?.Version == package.Version ? previous.VersionChangedAt : now
                    };
                    manifests[id] = manifest;

                    foreach (var dependency in release.Dependencies)
                    {
                        await ResolveAsync(dependency.Id, null, origin.Source, dep);
                    }

                    if (downloads.Contains(id))
                    {
                        if (PackageArchive.Needs7Zip(release.Archive))
                            await ResolveAsync(PackageArchive.ExtractorPackage, null, origin.Source, dep);
                        if (PackageArchive.NeedsBootstrap(release))
                            await ResolveAsync(PackageArchive.BootstrapPackage, null, origin.Source, dep);
                    }
                    if (release.NeedsPowerShell && powerShell.Path is null &&
                        (downloads.Contains(id) || release.IsMsi || release.Uninstall is not null))
                    {
                        if (visiting.Contains("powershell"))
                            throw new IOException($"Installing '{id}' requires an existing PowerShell 7 installation.");
                        await ResolveAsync("powershell", null, origin.Source, dep);
                        if (!manifests["powershell"].Commands.ContainsKey("pwsh.exe"))
                            throw new IOException("The PowerShell package must provide 'pwsh.exe' to run installation scripts.");
                    }
                    plan.Add((release, origin));
                    dep.SetStatus(DepStatus.Awaiting);
                }

                visiting.Remove(id);
                resolved.Add(id);
            }

            void CheckInstalled(InstalledPackage package, PackageManifest manifest)
            {
                var directory = PackageDirectory(package);
                if (!Directory.Exists(directory) ||
                    !manifest.Commands.Values.All(command => File.Exists(Path.Combine(directory, command))) ||
                    !PackageArchive.HasToolFiles(directory, package.Id, manifest.Commands))
                {
                    throw new IOException($"Saved installation of '{package.Id}' {package.Version} at '{directory}' is incomplete.");
                }
            }

            foreach (var id in ids) await ResolveAsync(id, version, null);
            cancellationToken.ThrowIfCancellationRequested();

            var explicitIds = selected.Values.Where(package => package.Selector is not null).Select(package => package.Id);
            var publicCommands = PackageShims.PublicCommands(manifests, explicitIds);
            var dependencyCommands = manifests.Keys.ToDictionary(id => id, id => PackageShims.DependencyCommands(manifests, id));
            PackageShims.CheckUnmanagedCommands(shims.PublicDirectory, publicCommands.Keys);

            InstalledPackage[] ChangedPackages() => plan.Select(entry => selected[entry.Release.Id]).Where(package =>
                installed.GetValueOrDefault(package.Id) != package ||
                !SameManifest(currentManifests[package.Id], manifests[package.Id])).ToArray();
            var changes = ChangedPackages();
            var hooks = new Dictionary<string, PackageHooks?>();
            var msiResults = new Dictionary<string, string>();
            var installedMsis = 0;
            var generation = Guid.NewGuid().ToString("N");
            var publishShims = changes.Length > 0 || (!upgrade && !shims.HasPublicGeneration(publicCommands.Keys));
            using var transaction = new InstallTransaction(scope.Root, output.Error.WriteLine);
            if (publishShims)
            {
                foreach (var (id, commands) in dependencyCommands)
                    shims.WriteDependencies(generation, id, commands, dependencyCommands, selected, transaction);
            }

            string? GetTool(InstalledPackage? tool) => tool is null ? null :
                PackageArchive.GetTool(PackageDirectory(tool), tool.Id, manifests[tool.Id].Commands);
            foreach (var (release, origin) in plan)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var dep = deps[release.Id];
                var package = selected[release.Id];
                var previousHooks = inventory.Hooks(release.Id);
                var uninstall = release.Uninstall is null ? null : await origin.ReadScriptAsync(release.Id, release.Uninstall, cancellationToken);
                if (release.IsMsi)
                {
                    var staging = transaction.CreateStagingDirectory(release.Id);
                    var result = await ApplyMsiAsync(release, origin, staging, powerShell.Path!, previousHooks,
                        installed.GetValueOrDefault(release.Id)?.Version, uninstall,
                        upgrade && installed.ContainsKey(release.Id), dep, output, cancellationToken);
                    if (result.Hooks is null)
                    {
                        selected[release.Id] = installed[release.Id];
                        manifests[release.Id] = currentManifests[release.Id];
                        msiResults[release.Id] = "Removed in Windows";
                        continue;
                    }
                    hooks[release.Id] = result.Hooks;
                    if (result.Installed) installedMsis++;
                    msiResults[release.Id] = result.Installed ? "MSI installed" : $"Already installed ({result.Hooks.ObservedVersion})";
                    if (downloads.Contains(release.Id))
                    {
                        transaction.PublishPackage(Directory.CreateDirectory(Path.Combine(staging, "receipt")).FullName, PackageDirectory(package));
                        if (powerShell.Package is { } tool) installationTools.Add((package, tool));
                    }
                }
                else if (downloads.Contains(release.Id))
                {
                    var extractor = PackageArchive.Needs7Zip(release.Archive) ? selected[PackageArchive.ExtractorPackage] : null;
                    var bootstrap = PackageArchive.NeedsBootstrap(release) ? selected[PackageArchive.BootstrapPackage] : null;
                    var staged = await StagePackageAsync(release, origin, transaction.CreateStagingDirectory(release.Id),
                        dependencyCommands[release.Id].Count == 0 ? null : shims.DependencyDirectory(generation, release.Id),
                        powerShell.Path, GetTool(bootstrap), GetTool(extractor), dep, output, cancellationToken);
                    transaction.PublishPackage(staged, PackageDirectory(package));
                    foreach (var tool in new[] { extractor, bootstrap, release.NeedsPowerShell ? powerShell.Package : null })
                    {
                        if (tool is not null) installationTools.Add((package, tool));
                    }
                    dep.SetStatus(DepStatus.Installing, detail: "Awaiting commit");
                }
                if (!release.IsMsi && (uninstall is not null || previousHooks is not null))
                    hooks[release.Id] = uninstall is null ? null : new PackageHooks(PackageDirectory(package), null, null, uninstall);
                if (release.Id == "powershell") powerShell = ExistingPowerShell();
            }
            changes = ChangedPackages();

            if (verifyTapka || selected.ContainsKey("tapka") && changes.Any(package => package.Id is "tapka" or "dotnet-runtime-11"))
            {
                if (!manifests["tapka"].Commands.TryGetValue("tapka.exe", out var command))
                    throw new IOException("The Tapka package must provide 'tapka.exe'.");
                var tapka = PackageShims.GetTarget(manifests, "tapka", command);
                var (executable, prefix, runtime) = shims.Settings(generation, tapka, dependencyCommands, selected);
                var start = new ProcessStartInfo(Path.Combine(scope.Root, executable));
                if (runtime.Length != 0)
                {
                    start.Environment["DOTNET_ROOT"] = Path.Combine(scope.Root, runtime);
                    start.Environment["DOTNET_ROOT_X64"] = Path.Combine(scope.Root, runtime);
                    start.Environment["DOTNET_ROOT_ARM64"] = Path.Combine(scope.Root, runtime);
                }
                if (publishShims && prefix.Length != 0)
                    start.Environment["PATH"] = Path.Combine(scope.Root, prefix) + ";" + start.Environment["PATH"];
                start.ArgumentList.Add("--help");
                await InstallProcess.RunAsync(start, "installed tapka", output, cancellationToken,
                    async (process, token) => { await process.StandardOutput.ReadToEndAsync(token); }, TimeSpan.FromSeconds(30), output.Out.WriteLine);
            }

            if (publishShims)
            {
                using var publication = await shims.LockPublicationAsync(cancellationToken);
                List<string> warnings;
                try
                {
                    shims.PreparePublic(generation, publicCommands, dependencyCommands, selected, transaction);
                    shims.WriteGenerationPackages(generation, selected, manifests, transaction);
                    using var database = inventory.BeginWrite();
                    foreach (var package in changes)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        inventory.Save(package, manifests[package.Id], database);
                    }
                    inventory.SaveInstallationTools(installationTools, database);
                    foreach (var (id, saved) in hooks) inventory.SaveHooks(id, saved, database);
                    warnings = publicCommands.Count == 0 ? [] : scope.RegisterShims(shims.PublicDirectory,
                        changes.Where(package => package.Selector is not null).SelectMany(package => manifests[package.Id].Commands.Keys), transaction);
                    cancellationToken.ThrowIfCancellationRequested();
                    shims.Activate(generation, transaction);
                    database.Commit();
                    transaction.Commit();
                }
                catch
                {
                    // A new launcher cannot read the candidate paths until the registry has committed.
                    transaction.Dispose();
                    throw;
                }
                foreach (var warning in warnings) output.Error.WriteLine(warning);
            }
            else if (hooks.Count != 0)
            {
                using var database = inventory.BeginWrite();
                foreach (var (id, saved) in hooks) inventory.SaveHooks(id, saved, database);
                database.Commit();
                transaction.Commit();
            }
            foreach (var (release, _) in plan)
            {
                var previous = installed.GetValueOrDefault(release.Id)?.Version;
                var detail = downloads.Contains(release.Id)
                    ? previous is null ? null : $"Updated {previous} -> {release.Version}"
                    : "Already installed";
                deps[release.Id].SetStatus(DepStatus.Installed, detail: msiResults.TryGetValue(release.Id, out var status) ? status : detail);
            }
            shims.RemoveRetired(publicCommands.Keys);
            if (upgrade)
                updated = changes.Count(package => !msiResults.ContainsKey(package.Id) && installed.GetValueOrDefault(package.Id)?.Version != package.Version)
                    + installedMsis;
        }
    }

    private static bool SameManifest(PackageManifest left, PackageManifest right) =>
        SameEntries(left.Commands, right.Commands) && left.Dependencies.Length == right.Dependencies.Length &&
        left.Dependencies.All(a => right.Dependencies.Any(b => a.Id == b.Id && SameEntries(a.Rename, b.Rename)));

    private static bool SameEntries(Dictionary<string, string> left, Dictionary<string, string> right) =>
        left.Count == right.Count && left.All(entry => right.TryGetValue(entry.Key, out var value) && value == entry.Value);

    private async Task<string> StagePackageAsync(PackageRelease release, PackageRepository origin, string staging, string? dependencies,
        string? powerShell, string? bootstrap, string? extractor, Dep dep, ITerminal output, CancellationToken cancellationToken)
    {
        var installerDirectory = Directory.CreateDirectory(Path.Combine(staging, "download")).FullName;
        var installer = Path.Combine(installerDirectory, PackageRepository.GetDownloadFilename(release.DownloadUrl));
        var stagedPackage = Directory.CreateDirectory(Path.Combine(staging, "package")).FullName;
        await DownloadAsync(release, installer, dep, cancellationToken);

        void WriteDiagnostic(string line) => output.Out.WriteLine($"{release.Id}: {line}");

        if (release.Archive is { } archive)
        {
            dep.SetStatus(DepStatus.Installing, detail: "Extracting");
            await PackageArchive.ExtractAsync(archive, installer, stagedPackage, extractor, output, cancellationToken, WriteDiagnostic);
        }
        if (release.Script is not null)
        {
            dep.SetStatus(DepStatus.Installing, detail: "Running install script");
            var script = Path.Combine(staging, "install.ps1");
            await File.WriteAllBytesAsync(script, await origin.ReadScriptAsync(release.Id, release.Script, cancellationToken), cancellationToken);
            await RunScriptAsync(powerShell ?? throw new IOException("An existing PowerShell 7 installation is required."),
                script, installer, stagedPackage, dependencies, bootstrap, output, cancellationToken, WriteDiagnostic);
        }

        dep.SetStatus(DepStatus.Installing, detail: "Checking package files");
        foreach (var (command, target) in release.Commands)
        {
            if (!File.Exists(Path.Combine(stagedPackage, target)))
            {
                throw new IOException($"Package '{release.Id}' did not provide '{target}' for '{command}'.");
            }
        }

        if (!PackageArchive.HasToolFiles(stagedPackage, release.Id, release.Commands))
        {
            throw new IOException($"Package '{release.Id}' did not provide the required extractor files.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        return stagedPackage;
    }

    private async Task DownloadAsync(PackageRelease release, string installer, Dep dep, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromMinutes(5));
        dep.SetStatus(DepStatus.Downloading);
        try
        {
            using var response = await http.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            response.EnsureSuccessStatusCode();
            await using (var output = new FileStream(installer, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await using var source = await response.Content.ReadAsStreamAsync(deadline.Token);
                var total = response.Content.Headers.ContentLength;
                var buffer = new byte[81920];
                long downloaded = 0;
                int count;
                while ((count = await source.ReadAsync(buffer, deadline.Token)) != 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, count), deadline.Token);
                    downloaded += count;
                    dep.SetStatus(DepStatus.Downloading,
                        total is > 0 ? Math.Min(1, (double)downloaded / total.Value) : null, $"{downloaded:N0} bytes");
                }
            }

            if (release.Checksum is { } checksum)
            {
                dep.SetStatus(DepStatus.Downloading, detail: "Verifying checksum");
                await using var input = File.OpenRead(installer);
                var sha256 = checksum.Length == 64;
                var hash = Convert.ToHexString(sha256 ? await SHA256.HashDataAsync(input, deadline.Token)
                    : await SHA512.HashDataAsync(input, deadline.Token));
                if (!hash.Equals(checksum, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"{release.Id} SHA-{(sha256 ? 256 : 512)} mismatch. Expected {checksum}, got {hash}.");
            }
        }
        catch (OperationCanceledException error) when (!cancellationToken.IsCancellationRequested)
        {
            throw new IOException($"{release.Id} download timed out.", error);
        }
        catch (HttpRequestException error)
        {
            throw new IOException($"Could not download '{release.Id}': {error.Message}", error);
        }

        dep.SetStatus(DepStatus.Downloaded);
    }

    private async Task<(PackageHooks? Hooks, bool Installed)> ApplyMsiAsync(PackageRelease release, PackageRepository origin,
        string staging, string shell, PackageHooks? previous, string? previousRelease, byte[]? uninstall, bool skipMissing,
        Dep dep, ITerminal output, CancellationToken token)
    {
        var probe = Path.Combine(staging, "get_version.ps1");
        var bytes = await origin.ReadScriptAsync(release.Id, release.GetVersion!, token);
        await File.WriteAllBytesAsync(probe, bytes, token);
        Task<PackageHooks.Observation?> Observe() =>
            PackageHooks.ProbeAsync(shell, probe, release.Version, previous?.Location, output, token);
        dep.SetStatus(DepStatus.Installing, detail: "Checking installed version");
        var observation = await Observe();
        if (skipMissing && observation is null) return (null, false);
        // MSI can preserve a payload timestamp earlier than its publication on the CDN.
        var alreadyApplied = observation is not null && previousRelease == release.Version &&
            previous?.ObservedVersion == observation.Version &&
            string.Equals(previous.Location, observation.Location, StringComparison.OrdinalIgnoreCase);
        var needsInstall = observation is null || (observation.Older && !alreadyApplied);
        if (needsInstall)
        {
            var msi = Path.Combine(staging, "installer.msi");
            await DownloadAsync(release, msi, dep, token);
            dep.SetStatus(DepStatus.Installing, detail: "Running Windows Installer");
            await (installMsi ?? RunMsiAsync)(msi, output, token);
            observation = await Observe() ?? throw new IOException($"Could not find '{release.Id}' after MSI installation.");
        }
        return (new PackageHooks(observation!.Location, observation.Version, bytes, uninstall), needsInstall);
    }

    private static Task RunMsiAsync(string installer, ITerminal output, CancellationToken token)
    {
#if TAPKA_TEST_BUILD
        throw new IOException("The test client requires an isolated MSI runner.");
#else
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe"));
        foreach (var arg in new[] { "/i", installer, "/norestart" }) start.ArgumentList.Add(arg);
        return InstallProcess.RunAsync(start, "Windows Installer", output, token, timeout: TimeSpan.FromHours(1),
            rebootIsSuccess: true);
#endif
    }

    public static string? FindSystemPowerShell()
    {
        foreach (var entry in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
        {
            var directory = entry.Trim().Trim('"');
            if (Path.IsPathFullyQualified(directory) && File.Exists(Path.Combine(directory, "pwsh.exe")))
            {
                return Path.Combine(directory, "pwsh.exe");
            }
        }

        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var standardLocation = Path.Combine(programFiles, "PowerShell", "7", "pwsh.exe");
        return programFiles.Length > 0 && File.Exists(standardLocation) ? standardLocation : null;
    }

    private static Task RunScriptAsync(string powerShell, string script, string installer, string destination,
        string? dependencies, string? bootstrap, ITerminal output, CancellationToken cancellationToken, Action<string> diagnostic)
    {
        var start = new ProcessStartInfo(powerShell)
        {
            WorkingDirectory = Path.GetDirectoryName(script)!
        };
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script,
            "-Installer", installer, "-Destination", destination })
        {
            start.ArgumentList.Add(argument);
        }

        if (bootstrap is not null)
        {
            // PowerShell may prepend its own directory to PATH during startup.
            start.Environment["TAPKA_7ZR"] = bootstrap;
            var directory = Path.GetDirectoryName(bootstrap)!;
            dependencies = dependencies is null ? directory : $"{directory};{dependencies}";
        }
        if (dependencies is not null)
        {
            var inheritedPath = Environment.GetEnvironmentVariable("PATH");
            start.Environment["PATH"] = string.IsNullOrEmpty(inheritedPath) ? dependencies : $"{dependencies};{inheritedPath}";
        }

        return InstallProcess.RunAsync(start, "PowerShell installation script", output, cancellationToken, diagnostic: diagnostic);
    }
}
