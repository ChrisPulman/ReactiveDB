// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Security.AccessControl;
using System.Security.Principal;
using ReactiveDB.UI.Platform;
using ReactiveDB.UI.Updates;

namespace ReactiveDB.UI.Tests.Updates;

/// <summary>Exercises the cooperation of the updater with Windows Installer in temporary folders and an in-memory registry.</summary>
public sealed class InstallerRequestTests
{
    /// <summary>The program.</summary>
    private const string Program = "ReactiveDB.UI.exe";

    /// <summary>A library of the package.</summary>
    private const string Library = "library.dll";

    /// <summary>A file that only an update has added.</summary>
    private const string Added = "added.dll";

    /// <summary>A file in a new folder that only an update has added.</summary>
    private const string Nested = "data/nested.txt";

    /// <summary>A database that the user has put into the installation folder.</summary>
    private const string Database = "mine.dbrx";

    /// <summary>The inventory of the updater.</summary>
    private const string Inventory = ".reactivedb-files";

    /// <summary>The folder for local data.</summary>
    private const string Local = "local";

    /// <summary>Matches the transaction folder and its owner beside the installation.</summary>
    private const string Transaction = "installation.reactivedb-update*";

    /// <summary>The runtime identifier.</summary>
    private const string Rid = "win-x64";

    /// <summary>The version of the update.</summary>
    private const string Version = "2.0.0";

    /// <summary>The version of the package.</summary>
    private const string Previous = "1.0.0";

    /// <summary>The state directory of the updater.</summary>
    private const string State = "state";

    /// <summary>A folder with another copy.</summary>
    private const string Elsewhere = "elsewhere";

    /// <summary>The program that the installer writes.</summary>
    private const string PackageText = "installed";

    /// <summary>The program that an update writes.</summary>
    private const string UpdateText = "updated";

    /// <summary>The original user database contents.</summary>
    private const string DatabaseContent = "database";

    /// <summary>The third-party licence notices delivered with a release.</summary>
    private const string Notices = "THIRD-PARTY-NOTICES.txt";

    /// <summary>The project's licence delivered with a release.</summary>
    private const string License = "LICENSE";

    /// <summary>An alpha.2 installation without licence files accepts the beta payload and can restore its original files.</summary>
    /// <param name="managed">Whether an earlier update wrote an inventory.</param>
    /// <param name="confirm">Whether the beta launch succeeds.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task Alpha2UpgradeAddsLicenceFiles(bool managed, bool confirm)
    {
        using var directory = new TemporaryDirectory();
        var root = await InstallAsync(directory);
        if (managed)
        {
            var alpha = Package(directory, "alpha.2.zip") with { Version = "0.1.0-alpha.2" };
            Replacement.Apply(root, alpha, Rid, null, true);
            Replacement.Confirm(root);
        }

        await Assert.That(File.Exists(Path.Combine(root, Notices))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(root, License))).IsFalse();
        var original = await File.ReadAllTextAsync(Path.Combine(root, Program));
        var beta = Package(directory, "beta.1.zip", licences: true) with { Version = "0.1.0-beta.1" };
        Replacement.Apply(root, beta, Rid, null, true);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, Notices))).IsEqualTo("third-party notices");
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, License))).IsEqualTo("project licence");
        if (confirm)
        {
            Replacement.Confirm(root);
            var inventory = await File.ReadAllTextAsync(Path.Combine(root, Inventory));
            await Assert.That(inventory).Contains(Notices);
            await Assert.That(inventory).Contains(License);
        }
        else
        {
            Replacement.Rollback(root);
            await Assert.That(File.Exists(Path.Combine(root, Notices))).IsFalse();
            await Assert.That(File.Exists(Path.Combine(root, License))).IsFalse();
            await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, Program))).IsEqualTo(original);
        }

        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, Database))).IsEqualTo(DatabaseContent);
        await Assert.That(Replacement.Pending(root)).IsFalse();
    }

    /// <summary>Installer cleanup keeps licence files that its package owns and removes files added over an alpha.2 package.</summary>
    /// <param name="packagedLicences">Whether the installer inventory includes the licence files.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InstallerInventoryAcceptsLicenceFiles(bool packagedLicences)
    {
        using var directory = new TemporaryDirectory();
        var root = await InstallAsync(directory);
        var shell = Register(root);
        shell.Write(WindowsPackage.EntryKey, WindowsPackage.DisplayVersion, "0.1.0-alpha.2");
        Replacement.Apply(root, Package(directory, "beta.1.zip", licences: true), Rid, null, true);
        Replacement.Confirm(root);
        if (packagedLicences)
        {
            shell.Write(WindowsPackage.FilesKey, Notices, "1");
            shell.Write(WindowsPackage.FilesKey, License, "1");
        }

        var packaged = WindowsPackage.Find(shell, Path.Combine(root, Program))!.ReadFiles();
        Replacement.Forget(root, packaged);
        await Assert.That(File.Exists(Path.Combine(root, Notices))).IsEqualTo(packagedLicences);
        await Assert.That(File.Exists(Path.Combine(root, License))).IsEqualTo(packagedLicences);
        await Assert.That(File.Exists(Path.Combine(root, Inventory))).IsFalse();
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, Database))).IsEqualTo(DatabaseContent);
    }

    /// <summary>Only the files that the updater added go away. The next update then starts without a stale inventory.</summary>
    /// <param name="confirmed">Whether the update was confirmed before the installer ran.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ForgetsUpdates(bool confirmed)
    {
        using var directory = new TemporaryDirectory();
        var root = await UpdateAsync(directory, confirmed);

        // The installer has written its own files over those of the update.
        await WritePackageAsync(root);
        Replacement.Forget(root, Packaged());

        await Assert.That(Files(root)).IsEquivalentTo([Program, Library, Database]);
        await Assert.That(Directory.GetFileSystemEntries(directory.Path, Transaction)).IsEmpty();
        await Assert.That(Replacement.Pending(root)).IsFalse();

        Replacement.Apply(root, Package(directory, "next.zip"), Rid, null, true);
        Replacement.Confirm(root);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, Program))).IsEqualTo(UpdateText);
    }

    /// <summary>An interrupted switch without an inventory still names the files that it has added.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ForgetsInterruptedUpdate()
    {
        using var directory = new TemporaryDirectory();
        var root = await InstallAsync(directory);
        await Assert.That(() => Replacement.Apply(root, Package(directory, "update.zip"), Rid, static step => ThrowAt(step, $"installed {Added}"), true)).Throws<IOException>();
        File.Delete(Path.Combine(root, Inventory));
        Replacement.Forget(root, Packaged());
        await Assert.That(File.Exists(Path.Combine(root, Added))).IsFalse();
        await Assert.That(Directory.GetFileSystemEntries(directory.Path, Transaction)).IsEmpty();
    }

    /// <summary>Changed files, damaged lines and paths outside the installation are never deleted.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task KeepsWhatUpdatesDidNotAdd()
    {
        using var directory = new TemporaryDirectory();
        var root = await UpdateAsync(directory, confirmed: true);
        var outside = directory.File("outside.txt");
        await File.WriteAllTextAsync(outside, "outside");
        await File.WriteAllTextAsync(Path.Combine(root, Added), "changed by the user");
        var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData("outside"u8));
        await File.AppendAllTextAsync(Path.Combine(root, Inventory), $"damaged\n{digest}\t-\t../outside.txt\n");
        Replacement.Forget(root, Packaged());
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, Added))).IsEqualTo("changed by the user");
        await Assert.That(File.Exists(outside)).IsTrue();
        await Assert.That(File.Exists(Path.Combine(root, Inventory))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(root, "data"))).IsFalse();
    }

    /// <summary>A removal takes back the file type and everything that the application stores for itself.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RemovesOwnTraces()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TemporaryDirectory();
        var root = await UpdateAsync(directory, confirmed: true);
        var executable = Path.Combine(root, Program);
        var data = Directory.CreateDirectory(directory.File(Local)).FullName;
        var storage = UpdateInstallation.GetStorage(data, executable);
        var cache = Directory.CreateDirectory(Path.Combine(storage, Guid.NewGuid().ToString("N"))).FullName;
        _ = Directory.CreateDirectory(Path.Combine(data, "results"));
        var shell = Register(root);
        _ = await new WindowsAssociation(shell, executable, data).RegisterAsync(CancellationToken.None);

        // A helper runs from the state directory until Windows Installer has finished.
        var program = Path.Combine(cache, Program);
        File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), program);
        using var helper = Process.Start(new ProcessStartInfo(program, ["-n", "60", "127.0.0.1"]) { CreateNoWindow = true })!;

        new InstallerRequest(shell, executable, data).Handle(removing: true);

        await Assert.That(helper.HasExited).IsTrue();
        await Assert.That(Directory.Exists(data)).IsFalse();
        await Assert.That(shell.Describe()).IsEquivalentTo(Register(root).Describe());
        await Assert.That(Files(root)).IsEquivalentTo([Program, Library, Database]);
    }

    /// <summary>An installation keeps the file type, and so does the removal of one copy when another copy has registered itself.</summary>
    /// <param name="removing">Whether the package is removed.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task KeepsForeignRegistration(bool removing)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TemporaryDirectory();
        var root = await UpdateAsync(directory, confirmed: true);
        var executable = Path.Combine(root, Program);
        var data = Directory.CreateDirectory(directory.File(Local)).FullName;
        var shell = Register(root);
        _ = await new WindowsAssociation(shell, removing ? directory.File(Program) : executable, data).RegisterAsync(CancellationToken.None);
        var before = shell.Describe();

        new InstallerRequest(shell, executable, data).Handle(removing);

        await Assert.That(shell.Describe()).IsEquivalentTo(before);
        await Assert.That(File.Exists(Path.Combine(root, Inventory))).IsFalse();
        await Assert.That(Directory.GetFiles(data).Length).IsEqualTo(1);
    }

    /// <summary>A copy from a ZIP archive ignores requests, also when an installed copy exists elsewhere.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task IgnoresCopiesWithoutPackage()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TemporaryDirectory();
        var root = await UpdateAsync(directory, confirmed: true);
        var shell = Register(directory.File(Elsewhere));
        new InstallerRequest(shell, Path.Combine(root, Program), directory.File(Local)).Handle(removing: true);
        await Assert.That(File.Exists(Path.Combine(root, Added))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(root, Inventory))).IsTrue();
        await Assert.That(shell.Describe()).IsEquivalentTo(Register(directory.File(Elsewhere)).Describe());
    }

    /// <summary>A packaged file in a folder stays, although the registry and the inventory write its path with different separators.</summary>
    /// <param name="confirmed">Whether the update was confirmed before the installer ran.</param>
    /// <param name="slashes">Whether the lists of the updater have the separators of an archive.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(true, true)]
    [Arguments(false, false)]
    [Arguments(false, true)]
    public async Task KeepsPackagedNestedFiles(bool confirmed, bool slashes)
    {
        using var directory = new TemporaryDirectory();
        var root = await UpdateAsync(directory, confirmed);
        var shell = Register(root);
        shell.Write(WindowsPackage.FilesKey, Nested, "1");
        shell.Write(WindowsPackage.FilesKey, "data/", "1");
        if (slashes)
        {
            foreach (var list in Directory.GetFiles(directory.Path, "*", SearchOption.AllDirectories))
            {
                if (Path.GetFileName(list) is Inventory or "journal")
                {
                    await File.WriteAllTextAsync(list, (await File.ReadAllTextAsync(list)).Replace('\\', '/'));
                }
            }
        }

        Replacement.Forget(root, WindowsPackage.Find(shell, Path.Combine(root, Program))!.ReadFiles());
        await Assert.That(Files(root)).IsEquivalentTo([Program, Library, Database, Path.Combine("data", "nested.txt")]);
    }

    /// <summary>The installer asks for the cleanup, and the application records that it is done.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CompletesCleanup()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TemporaryDirectory();
        var root = await UpdateAsync(directory, confirmed: true);
        var shell = Register(root, pending: true);
        new InstallerRequest(shell, Path.Combine(root, Program), directory.File(Local)).Handle(removing: false);
        await Assert.That(shell.Describe()).IsEquivalentTo(Register(root).Describe());
        await Assert.That(Files(root)).IsEquivalentTo([Program, Library, Database]);
    }

    /// <summary>A cleanup that failed after an upgrade does not keep the application from opening. The next start repeats it, and then updates work again.</summary>
    /// <param name="confirmed">Whether the update was confirmed before the installer ran.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RepeatsFailedCleanup(bool confirmed)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TemporaryDirectory();
        var root = await UpdateAsync(directory, confirmed);
        await WritePackageAsync(root);
        var executable = Path.Combine(root, Program);
        var data = directory.File(Local);
        var storage = Directory.CreateDirectory(UpdateInstallation.GetStorage(data, executable)).FullName;
        var shell = Register(root, pending: true);
        var launcher = new RecordingLauncher();
        await using (new FileStream(Path.Combine(root, Added), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await Assert.That(() => new InstallerRequest(shell, executable, data).Handle(removing: false)).Throws<IOException>();
            using var first = new UpdateInstallation(executable, Previous, Rid, storage, launcher, shell);
            await Assert.That(first.Register([], out var stopped)).IsEqualTo(first);
            await Assert.That(stopped).IsFalse();
            await Assert.That(IsPending(shell)).IsTrue();
        }

        using (var second = new UpdateInstallation(executable, Previous, Rid, storage, launcher, shell))
        {
            await Assert.That(second.Register([], out var stopped)).IsEqualTo(second);
            await Assert.That(stopped).IsFalse();
        }

        await Assert.That(launcher.Started).IsNull();
        await Assert.That(IsPending(shell)).IsFalse();
        await Assert.That(Replacement.Pending(root)).IsFalse();
        await Assert.That(Files(root)).IsEquivalentTo([Program, Library, Database]);
        await Assert.That(await File.ReadAllTextAsync(executable)).IsEqualTo(PackageText);

        Replacement.Apply(root, Package(directory, "next.zip"), Rid, null, true);
        Replacement.Confirm(root);
        await Assert.That(await File.ReadAllTextAsync(executable)).IsEqualTo(UpdateText);
    }

    /// <summary>A second instance leaves the cleanup to a start without other instances, because they can use the files.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LeavesCleanupWhileAnotherInstanceRuns()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TemporaryDirectory();
        var root = await UpdateAsync(directory, confirmed: true);
        var executable = Path.Combine(root, Program);
        var storage = Directory.CreateDirectory(directory.File(State)).FullName;
        var shell = Register(root, pending: true);
        using var installation = new UpdateInstallation(executable, Previous, Rid, storage, new RecordingLauncher(), shell);
        await using (installation.Join())
        {
            await Assert.That(installation.Register([], out _)).IsEqualTo(installation);
        }

        await Assert.That(IsPending(shell)).IsTrue();
        await Assert.That(File.Exists(Path.Combine(root, Added))).IsTrue();
    }

    /// <summary>A helper finishes the cleanup before it installs anything, and never puts older files over those of the installer.</summary>
    /// <param name="confirmed">Whether the update was confirmed before the installer ran.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task CleansUpBeforeUpdate(bool confirmed)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TemporaryDirectory();
        var root = await UpdateAsync(directory, confirmed);
        await WritePackageAsync(root);
        var executable = Path.Combine(root, Program);
        var storage = Directory.CreateDirectory(directory.File(State)).FullName;
        var shell = Register(root, pending: true);
        var launcher = new RecordingLauncher();
        using var installation = new UpdateInstallation(executable, Previous, Rid, storage, launcher, shell) { InstallerLock = CreateLockName() };
        var helper = CreateHelper(installation, executable);
        await using (new FileStream(Path.Combine(root, Added), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await Assert.That(() => installation.Install(helper, installation.Cache, Version, restart: true)).Throws<IOException>();
        }

        await Assert.That(launcher.Started).IsEqualTo(executable);
        await Assert.That(IsPending(shell)).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(executable)).IsEqualTo(PackageText);

        // This test has no signed release, so the update itself stops after the cleanup.
        await Assert.That(() => installation.Install(helper, installation.Cache, Version, restart: false)).Throws<FileNotFoundException>();
        await Assert.That(IsPending(shell)).IsFalse();
        await Assert.That(Files(root)).IsEquivalentTo([Program, Library, Database]);
        await Assert.That(await File.ReadAllTextAsync(executable)).IsEqualTo(PackageText);
    }

    /// <summary>The list of installed applications follows an update of the application itself.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ShowsUpdatedVersion()
    {
        using var directory = new TemporaryDirectory();
        var shell = Register(directory.Path);
        WindowsPackage.Find(shell, directory.File(Program))!.ShowVersion(Version);
        await Assert.That(shell.Read(WindowsPackage.EntryKey, WindowsPackage.DisplayVersion)).IsEqualTo(Version);
        await Assert.That(WindowsPackage.Find(shell, directory.File("other/ReactiveDB.UI.exe"))).IsNull();
        await Assert.That(WindowsPackage.Find(new MemoryShell(), directory.File(Program))).IsNull();
    }

    /// <summary>An installed copy does not change while Windows Installer works, and it opens again when the user asked for that. A copy from an archive does not wait.</summary>
    /// <param name="packaged">Whether Windows Installer has installed this copy.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task WaitsForWindowsInstaller(bool packaged)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TemporaryDirectory();
        var root = await InstallAsync(directory);
        var executable = Path.Combine(root, Program);
        var name = CreateLockName();
        var launcher = new RecordingLauncher();
        var storage = Directory.CreateDirectory(directory.File(State)).FullName;
        var shell = Register(packaged ? root : directory.File(Elsewhere));
        using var installation = new UpdateInstallation(executable, Previous, Rid, storage, launcher, shell) { InstallerLock = name };
        var helper = CreateHelper(installation, executable);
        await Assert.That(installation.IsInstallerRunning()).IsFalse();

        // A mutex belongs to a thread, and the thread of this test could take it twice.
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var installer = new Thread(() =>
        {
            using var mutex = new Mutex(initiallyOwned: true, name);
            held.Set();
            release.Wait();
            mutex.ReleaseMutex();
        });
        installer.Start();
        held.Wait();
        try
        {
            await Assert.That(installation.IsInstallerRunning()).IsEqualTo(packaged);
            var error = await Assert.That(() => installation.Install(helper, installation.Cache, Version, restart: true)).Throws<IOException>();

            // This test has no signed release, so the update of the other copy stops at the next step.
            await Assert.That(error!.Message.Contains("Windows is installing", StringComparison.Ordinal)).IsEqualTo(packaged);
            await Assert.That(error is FileNotFoundException).IsNotEqualTo(packaged);
            await Assert.That(launcher.Started).IsEqualTo(executable);
        }
        finally
        {
            release.Set();
            installer.Join();
        }

        await Assert.That(installation.IsInstallerRunning()).IsFalse();
        await Assert.That(await File.ReadAllTextAsync(executable)).IsEqualTo("original");
    }

    /// <summary>Windows Installer gives everyone access to its lock. An object that nobody can open is not that lock and must not stop updates for ever.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task IgnoresInaccessibleLock()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TemporaryDirectory();
        var name = CreateLockName();
        var security = new MutexSecurity();
        security.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.WorldSid, null), MutexRights.FullControl, AccessControlType.Deny));
        using var foreign = MutexAcl.Create(initiallyOwned: false, name, out _, security);
        await Assert.That(() => Mutex.TryOpenExisting(name, out _)).Throws<UnauthorizedAccessException>();
        var shell = Register(directory.Path);
        using var installation = new UpdateInstallation(directory.File(Program), Previous, Rid, directory.File(State), new RecordingLauncher(), shell) { InstallerLock = name };
        await Assert.That(installation.IsInstallerRunning()).IsFalse();
    }

    /// <summary>When an installer has crashed, the check does not keep its lock from the next installer.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task GivesAbandonedLockBack()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TemporaryDirectory();
        var name = CreateLockName();
        using var mutex = new Mutex(initiallyOwned: false, name);
        Run(() => mutex.WaitOne());
        var shell = Register(directory.Path);
        using var installation = new UpdateInstallation(directory.File(Program), Previous, Rid, directory.File(State), new RecordingLauncher(), shell) { InstallerLock = name };
        var running = true;
        var free = false;
        Run(() =>
        {
            running = installation.IsInstallerRunning();
            Run(() =>
            {
                free = mutex.WaitOne(0);
                if (free)
                {
                    mutex.ReleaseMutex();
                }
            });
        });
        await Assert.That(running).IsFalse();
        await Assert.That(free).IsTrue();
    }

    /// <summary>Runs an action on a thread of its own, because a lock belongs to a thread.</summary>
    /// <param name="action">The action.</param>
    private static void Run(ThreadStart action)
    {
        var thread = new Thread(action);
        thread.Start();
        thread.Join();
    }

    /// <summary>Creates the name of a lock that only one test uses.</summary>
    /// <returns>The name.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string CreateLockName() => $@"Local\reactivedb-ui-{Guid.NewGuid():N}";

    /// <summary>Copies the application like a closing instance does.</summary>
    /// <param name="installation">The installation.</param>
    /// <param name="executable">The application.</param>
    /// <returns>The helper.</returns>
    private static string CreateHelper(UpdateInstallation installation, string executable)
    {
        _ = Directory.CreateDirectory(installation.Cache);
        var helper = Path.Combine(installation.Cache, Program);
        File.Copy(executable, helper);
        return helper;
    }

    /// <summary>Writes the files of the package over those of an update, as the installer does.</summary>
    /// <param name="root">Installation folder.</param>
    /// <returns>Completion of the work.</returns>
    private static async Task WritePackageAsync(string root)
    {
        await File.WriteAllTextAsync(Path.Combine(root, Program), PackageText);
        await File.WriteAllTextAsync(Path.Combine(root, Library), "installed library");
    }

    /// <summary>Reports whether the application still has to clean up after an installation.</summary>
    /// <param name="shell">The registry.</param>
    /// <returns>Whether the value of the installer exists.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsPending(MemoryShell shell) => shell.Read(WindowsPackage.EntryKey, WindowsPackage.CleanupPending) is not null;

    /// <summary>Writes what the installer registers.</summary>
    /// <param name="root">Installation folder.</param>
    /// <param name="pending">Whether the application still has to clean up.</param>
    /// <returns>The registry.</returns>
    private static MemoryShell Register(string root, bool pending = false)
    {
        var shell = new MemoryShell();
        shell.Write(WindowsPackage.EntryKey, WindowsPackage.Location, root + Path.DirectorySeparatorChar);
        shell.Write(WindowsPackage.EntryKey, WindowsPackage.DisplayVersion, Previous);
        shell.Write(WindowsPackage.FilesKey, Program, "1");
        shell.Write(WindowsPackage.FilesKey, Library, "1");
        if (pending)
        {
            shell.Write(WindowsPackage.EntryKey, WindowsPackage.CleanupPending, "1");
        }

        return shell;
    }

    /// <summary>Gets the files of the package.</summary>
    /// <returns>The relative paths.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static HashSet<string> Packaged() => new([Program, Library], StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates an installation like the installer does, with a database of the user.</summary>
    /// <param name="directory">The test directory.</param>
    /// <returns>The installation folder.</returns>
    private static async Task<string> InstallAsync(TemporaryDirectory directory)
    {
        var root = Directory.CreateDirectory(directory.File("installation")).FullName;
        await File.WriteAllTextAsync(Path.Combine(root, Program), "original");
        await File.WriteAllTextAsync(Path.Combine(root, Library), "original library");
        await File.WriteAllTextAsync(Path.Combine(root, Database), DatabaseContent);
        return root;
    }

    /// <summary>Creates an installation that has updated itself.</summary>
    /// <param name="directory">The test directory.</param>
    /// <param name="confirmed">Whether the new version has opened its window.</param>
    /// <returns>The installation folder.</returns>
    private static async Task<string> UpdateAsync(TemporaryDirectory directory, bool confirmed)
    {
        var root = await InstallAsync(directory);
        Replacement.Apply(root, Package(directory, "update.zip"), Rid, null, true);
        if (confirmed)
        {
            Replacement.Confirm(root);
        }

        return root;
    }

    /// <summary>Creates a release with two files that the package does not have.</summary>
    /// <param name="directory">The test directory.</param>
    /// <param name="name">The archive.</param>
    /// <param name="licences">Whether to include the licence files introduced in the beta release.</param>
    /// <returns>The release.</returns>
    private static UpdatePackage Package(TemporaryDirectory directory, string name, bool licences = false)
    {
        var path = directory.File(name);
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (var (entry, content) in (ReadOnlySpan<(string, string)>)[(Program, UpdateText), (Library, "updated library"), (Added, "added"), (Nested, "nested")])
            {
                using var writer = new StreamWriter(archive.CreateEntry($"ReactiveDB/{entry}").Open());
                writer.Write(content);
            }

            if (licences)
            {
                using (var writer = new StreamWriter(archive.CreateEntry($"ReactiveDB/{Notices}").Open()))
                {
                    writer.Write("third-party notices");
                }

                using var licence = new StreamWriter(archive.CreateEntry($"ReactiveDB/{License}").Open());
                licence.Write("project licence");
            }
        }

        return new(Version, path, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))));
    }

    /// <summary>Lists the files of an installation.</summary>
    /// <param name="root">The installation folder.</param>
    /// <returns>The relative paths.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string[] Files(string root) =>
        Array.ConvertAll(Directory.GetFiles(root, "*", SearchOption.AllDirectories), path => Path.GetRelativePath(root, path));

    /// <summary>Interrupts an update.</summary>
    /// <param name="step">The current step.</param>
    /// <param name="last">The step after which the power fails.</param>
    /// <exception cref="IOException">This is the step.</exception>
    private static void ThrowAt(string step, string last)
    {
        if (step == last)
        {
            throw new IOException(step);
        }
    }

    /// <summary>Records a restart without executing a fixture file.</summary>
    private sealed class RecordingLauncher : IUpdateLauncher
    {
        /// <summary>Gets the last launch path.</summary>
        internal string? Started { get; private set; }

        /// <inheritdoc/>
        public void Start(string executable, params string[] arguments) => Started = executable;
    }
}
