// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using ReactiveDB.UI.Updates;

namespace ReactiveDB.UI.Tests;

/// <summary>Exercises recovery after actual helper process termination.</summary>
public sealed class ReplacementTests
{
    /// <summary>New release library.</summary>
    private const string Added = "added.dll";

    /// <summary>Commit operation.</summary>
    private const string ConfirmOperation = "confirm";

    /// <summary>Fixture UserFile value.</summary>
    private const string UserFile = "user.dbrx";

    /// <summary>Fixture Database value.</summary>
    private const string Database = "database";

    /// <summary>Fixture ApplyOperation value.</summary>
    private const string ApplyOperation = "apply";

    /// <summary>Fixture RuntimeId value.</summary>
    private const string RuntimeId = "win-x64";

    /// <summary>Original library contents.</summary>
    private const string ObsoleteContents = "obsolete";

    /// <summary>Fixture Obsolete value.</summary>
    private const string Obsolete = "obsolete.dll";

    /// <summary>Fixture Installation value.</summary>
    private const string Installation = "installation";

    /// <summary>The payload executable.</summary>
    private const string Executable = "ReactiveDB.UI.exe";

    /// <summary>The child process configuration prefix.</summary>
    private const string Prefix = "REACTIVEDB_REPLACEMENT_TEST_";

    /// <summary>Replacing the cache entry after authentication cannot change the installed bytes.</summary>
    /// <returns>The assertion completion.</returns>
    [Test]
    public async Task ChangedCacheEntryIsRejectedBeforeSwitch()
    {
        using var directory = new TemporaryDirectory();
        var root = Prepare(directory, ApplyOperation, true);
        var package = NewPackage(directory);
        var other = Package(directory, "other.zip", (Executable, "tampered"));
        File.Move(other.Archive, package.Archive, overwrite: true);
        await Assert.That(() => Replacement.Apply(root, package, RuntimeId)).Throws<IOException>();
        Replacement.Rollback(root);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, Executable))).IsEqualTo("old");
    }

    /// <summary>Every checkpoint is tested, including both directory switching implementations.</summary>
    /// <param name="operation">The interrupted operation.</param>
    /// <param name="forceJournal">Whether to force directory journal switching.</param>
    /// <returns>The assertion completion.</returns>
    [Test]
    [Arguments(ApplyOperation, false)]
    [Arguments(ApplyOperation, true)]
    [Arguments("rollback", false)]
    [Arguments("rollback", true)]
    [Arguments(ConfirmOperation, false)]
    [Arguments(ConfirmOperation, true)]
    [Arguments("recover", false)]
    [Arguments("recover", true)]
    public async Task KilledHelperRecoversEveryCheckpoint(string operation, bool forceJournal)
    {
        using var discovery = new TemporaryDirectory();
        var discoveryRoot = Prepare(discovery, operation, forceJournal);
        var checkpoints = new List<string>();
        Run(operation, discoveryRoot, NewPackage(discovery), forceJournal, checkpoints.Add);
        await Assert.That(checkpoints.Count).IsGreaterThan(0);
        for (var checkpoint = 0; checkpoint < checkpoints.Count; checkpoint++)
        {
            using var directory = new TemporaryDirectory();
            var root = Prepare(directory, operation, forceJournal);
            var package = NewPackage(directory);
            await KillAtCheckpoint(root, package, operation, forceJournal, checkpoint);
            await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, Executable))).IsIn("old", "new");
            _ = Replacement.Recover(root);
            _ = Replacement.Recover(root);
            _ = Replacement.Recover(root);
            await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, Executable))).IsEqualTo(operation == ConfirmOperation ? "new" : "old");
            await Assert.That(File.Exists(Path.Combine(root, Obsolete))).IsEqualTo(operation != ConfirmOperation);
            await Assert.That(File.Exists(Path.Combine(root, Added))).IsEqualTo(operation == ConfirmOperation);
            await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, UserFile))).IsEqualTo(Database);
            await Assert.That(Replacement.Pending(root)).IsFalse();
            await Assert.That(Directory.Exists($"{root}.reactivedb-update")).IsFalse();
        }
    }

    /// <summary>Runs only in a fresh helper process, killed without stack unwinding.</summary>
    /// <returns>The assertion completion when not launched as a helper.</returns>
    [Test]
    public async Task ReplacementCrashWorker()
    {
        var root = Environment.GetEnvironmentVariable($"{Prefix}ROOT");
        if (root is null)
        {
            await Assert.That(root).IsNull();
            return;
        }

        var operation = Environment.GetEnvironmentVariable($"{Prefix}OPERATION")!;
        var archive = Environment.GetEnvironmentVariable($"{Prefix}ARCHIVE")!;
        var target = int.Parse(Environment.GetEnvironmentVariable($"{Prefix}CHECKPOINT")!, System.Globalization.CultureInfo.InvariantCulture);
        var forceJournal = bool.Parse(Environment.GetEnvironmentVariable($"{Prefix}JOURNAL")!);
        var ordinal = 0;
        Run(operation, root, new("2.0.0", archive, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(await File.ReadAllBytesAsync(archive)))), forceJournal, _ =>
        {
            ordinal++;
            if (ordinal == target + 1)
            {
                File.WriteAllText(Environment.GetEnvironmentVariable($"{Prefix}WITNESS")!, ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture));
                Process.GetCurrentProcess().Kill();
            }
        });
        await Assert.That(ordinal).IsEqualTo(-1);
    }

    /// <summary>Updates work through linked parents, while a linked installation is refused.</summary>
    /// <param name="forceJournal">Whether to force directory journal switching.</param>
    /// <returns>The assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task LinkedParentAllowsUpdatesButLinkedInstallationIsRefused(bool forceJournal)
    {
        using var directory = new TemporaryDirectory();
        var parent = Directory.CreateDirectory(directory.File("real-parent")).FullName;
        var root = Directory.CreateDirectory(Path.Combine(parent, Installation)).FullName;
        var alternateRoot = root;
        if (!OperatingSystem.IsWindows())
        {
            var linkedParent = directory.File("linked-parent");
            _ = Directory.CreateSymbolicLink(linkedParent, parent);
            alternateRoot = Path.Combine(linkedParent, Installation);
        }

        await File.WriteAllTextAsync(Path.Combine(root, Executable), "old");
        Replacement.Apply(alternateRoot, Package(directory, "linked-old.zip", (Executable, "old")), RuntimeId, null, forceJournal);
        Replacement.Confirm(root);
        await File.WriteAllTextAsync(Path.Combine(root, UserFile), Database);

        Replacement.Apply(alternateRoot, NewPackage(directory, "linked-new.zip"), RuntimeId, null, forceJournal);
        await Assert.That(Replacement.Pending(root)).IsTrue();
        Replacement.Confirm(root);
        await Assert.That(Replacement.Pending(alternateRoot)).IsFalse();
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, Executable))).IsEqualTo("new");
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, UserFile))).IsEqualTo(Database);

        Replacement.Apply(root, Package(directory, "linked-later.zip", (Executable, "later")), RuntimeId, null, forceJournal);
        await Assert.That(Replacement.Pending(alternateRoot)).IsTrue();
        Replacement.Rollback(alternateRoot);
        await Assert.That(Replacement.Pending(root)).IsFalse();

        if (!OperatingSystem.IsWindows())
        {
            var linkedInstallation = directory.File("linked-installation");
            _ = Directory.CreateSymbolicLink(linkedInstallation, root);
            var package = Package(directory, "linked-refused.zip", (Executable, "refused"));
            await Assert.That(() => Replacement.Apply(linkedInstallation, package, RuntimeId, null, forceJournal)).Throws<IOException>();
        }

        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, Executable))).IsEqualTo("new");
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, UserFile))).IsEqualTo(Database);
    }

    /// <summary>Owned obsolete payload disappears while unrelated files survive confirmation.</summary>
    /// <returns>The assertion completion.</returns>
    [Test]
    public async Task ObsoleteOwnedFilesAreRemovedAndUserFilesSurvive()
    {
        using var directory = new TemporaryDirectory();
        var root = Prepare(directory, ApplyOperation, true);
        Replacement.Apply(root, NewPackage(directory), RuntimeId, null, true);
        await Assert.That(File.Exists(Path.Combine(root, Obsolete))).IsFalse();
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, UserFile))).IsEqualTo(Database);
        Replacement.Confirm(root);
        _ = Replacement.Recover(root);
        await Assert.That(Replacement.Pending(root)).IsFalse();
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, Executable))).IsEqualTo("new");
    }

    /// <summary>Rollback restores ownership and keeps files written during the new launch.</summary>
    /// <returns>The assertion completion.</returns>
    [Test]
    public async Task RollbackRestoresObsoleteOwnedFilesAndPreservesNewUserFiles()
    {
        using var directory = new TemporaryDirectory();
        var root = Prepare(directory, "rollback", true);
        await File.WriteAllTextAsync(Path.Combine(root, "new.dbrx"), "new database");
        await File.WriteAllTextAsync(Path.Combine(root, UserFile), "edited database");
        Replacement.Rollback(root);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, Obsolete))).IsEqualTo(ObsoleteContents);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, "new.dbrx"))).IsEqualTo("new database");
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, UserFile))).IsEqualTo("edited database");
        await Assert.That(File.Exists(Path.Combine(root, Added))).IsFalse();
        Replacement.Apply(root, NewPackage(directory, "second.zip"), RuntimeId, null, true);
        await Assert.That(File.Exists(Path.Combine(root, Obsolete))).IsFalse();
        Replacement.Confirm(root);
    }

    /// <summary>A first managed update overlays matching paths and retains unrelated files.</summary>
    /// <returns>The assertion completion.</returns>
    [Test]
    public async Task FirstInstallOverlaysExistingPayloadPaths()
    {
        using var directory = new TemporaryDirectory();
        var root = Directory.CreateDirectory(directory.File(Installation)).FullName;
        await File.WriteAllTextAsync(Path.Combine(root, Executable), "unmanaged");
        await File.WriteAllTextAsync(Path.Combine(root, UserFile), Database);
        Replacement.Apply(root, NewPackage(directory), RuntimeId, null, true);
        Replacement.Confirm(root);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, Executable))).IsEqualTo("new");
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, UserFile))).IsEqualTo(Database);
    }

    /// <summary>Locally modified assets survive removal and new release names cannot clobber user files.</summary>
    /// <returns>The assertion completion.</returns>
    [Test]
    public async Task LocalChangesSurviveUpdates()
    {
        using var directory = new TemporaryDirectory();
        var root = Prepare(directory, ApplyOperation, true);
        var package = NewPackage(directory);
        var collision = Path.Combine(root, Added);
        await File.WriteAllTextAsync(collision, Database);
        await File.WriteAllTextAsync(Path.Combine(root, Obsolete), Database);
        await Assert.That(() => Replacement.Apply(root, package, RuntimeId)).Throws<IOException>();
        _ = Replacement.Recover(root);
        await Assert.That(await File.ReadAllTextAsync(collision)).IsEqualTo(Database);
        File.Delete(collision);
        Replacement.Apply(root, package, RuntimeId);
        Replacement.Confirm(root);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, Obsolete))).IsEqualTo(Database);
    }

    /// <summary>Failure before the last rename restores libraries, including when Windows locks the image.</summary>
    /// <returns>The assertion completion.</returns>
    [Test]
    public async Task ExecutableFailureRollsBackLibraries()
    {
        using var directory = new TemporaryDirectory();
        var root = Prepare(directory, ApplyOperation, true);
        var package = NewPackage(directory);
        if (OperatingSystem.IsWindows())
        {
            await using var locked = new FileStream(Path.Combine(root, Executable), FileMode.Open, FileAccess.Read, FileShare.Read);
            await Assert.That(() => Replacement.Apply(root, package, RuntimeId)).Throws<IOException>();
        }
        else
        {
            // Unix permits renaming an open executable. Remove its staged copy after journal publication.
            void RemoveStagedExecutable(string step)
            {
                if (step == "journal")
                {
                    File.Delete(Path.Combine($"{root}.reactivedb-update", "payload", "ReactiveDB", Executable));
                }
            }

            await Assert.That(() => Replacement.Apply(root, package, RuntimeId, RemoveStagedExecutable, true)).Throws<IOException>();
        }

        await Assert.That(File.Exists(Path.Combine(root, Added))).IsTrue();
        _ = Replacement.Recover(root);
        await Assert.That(File.Exists(Path.Combine(root, Added))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(root, Obsolete))).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, Executable))).IsEqualTo("old");
    }

    /// <summary>An inaccessible payload cannot leave an unrecoverable transaction.</summary>
    /// <returns>The assertion completion.</returns>
    [Test]
    public async Task InaccessiblePayloadPreservesInstallation()
    {
        using var directory = new TemporaryDirectory();
        var root = Prepare(directory, ApplyOperation, true);
        var package = NewPackage(directory);
        if (OperatingSystem.IsWindows())
        {
            await using var locked = new FileStream(Path.Combine(root, Executable), FileMode.Open, FileAccess.Read, FileShare.None);
            await Assert.That(() => Replacement.Apply(root, package, RuntimeId, null, true)).Throws<IOException>();
        }
        else
        {
            // A link above the immediate parent must not redirect a journal write outside the installation.
            var outside = Directory.CreateDirectory(directory.File("outside")).FullName;
            _ = Directory.CreateSymbolicLink(Path.Combine(root, "nested"), outside);
            var nested = Package(directory, "nested.zip", (Executable, "new"), ("nested/sub/file", "data"));
            await Assert.That(() => Replacement.Apply(root, nested, RuntimeId, null, true)).Throws<IOException>();
            await Assert.That(Directory.GetFileSystemEntries(outside)).IsEmpty();
        }

        _ = Replacement.Recover(root);
        _ = Replacement.Recover(root);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, Executable))).IsEqualTo("old");
        await Assert.That(Replacement.Pending(root)).IsFalse();
    }

    /// <summary>Recovery does not take ownership of unrelated sibling data.</summary>
    /// <returns>The assertion completion.</returns>
    [Test]
    public async Task UnownedStagingIsUntouched()
    {
        using var directory = new TemporaryDirectory();
        var root = directory.File(Installation);
        var other = Directory.CreateDirectory($"{root}.reactivedb-update").FullName;
        await File.WriteAllTextAsync(Path.Combine(other, "user"), "keep");
        await Assert.That(Replacement.Recover(root)).IsFalse();
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(other, "user"))).IsEqualTo("keep");
    }

    /// <summary>Storage failure after publication restores files using preallocated decision markers.</summary>
    /// <returns>The assertion completion.</returns>
    [Test]
    public async Task StorageFailureUsesPreallocatedRollbackDecisions()
    {
        using var directory = new TemporaryDirectory();
        var root = Prepare(directory, ApplyOperation, true);
        var work = $"{root}.reactivedb-update";
        static void FailAfterPublication(string step)
        {
            if (step.StartsWith("installed ", StringComparison.Ordinal))
            {
                throw new IOException("No space left on device.");
            }
        }

        await Assert.That(() => Replacement.Apply(root, NewPackage(directory), RuntimeId, FailAfterPublication, true)).Throws<IOException>();
        await Assert.That(File.Exists(Path.Combine(work, "rolling-back.reserve"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(work, "committed.reserve"))).IsTrue();
        var decisions = new List<string>();
        Replacement.Rollback(root, step =>
        {
            if (step is "rolling-back" or "rolled-back")
            {
                decisions.Add(step);
            }
        });
        await Assert.That(decisions).IsEquivalentTo(["rolling-back", "rolled-back"]);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, Executable))).IsEqualTo("old");
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, Obsolete))).IsEqualTo(ObsoleteContents);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, UserFile))).IsEqualTo(Database);
        await Assert.That(Replacement.Pending(root)).IsFalse();
    }

    /// <summary>Creates the old managed installation and optional switched new version.</summary>
    /// <param name="directory">The test directory.</param>
    /// <param name="operation">The operation being tested.</param>
    /// <param name="forceJournal">The switching implementation.</param>
    /// <returns>The installation path.</returns>
    private static string Prepare(TemporaryDirectory directory, string operation, bool forceJournal)
    {
        var root = Directory.CreateDirectory(directory.File(Installation)).FullName;
        File.WriteAllText(Path.Combine(root, Executable), "old");
        Replacement.Apply(root, Package(directory, "old.zip", (Executable, "old"), (Obsolete, ObsoleteContents)), RuntimeId, null, forceJournal);
        Replacement.Confirm(root);
        File.WriteAllText(Path.Combine(root, UserFile), Database);
        if (operation != ApplyOperation)
        {
            Replacement.Apply(root, NewPackage(directory, "prepared.zip"), RuntimeId, null, forceJournal);
            if (operation == "recover")
            {
                _ = Replacement.Recover(root);
            }
        }

        return root;
    }

    /// <summary>Invokes the selected public transaction operation.</summary>
    /// <param name="operation">The operation name.</param>
    /// <param name="root">The installation path.</param>
    /// <param name="package">The replacement payload.</param>
    /// <param name="forceJournal">The switching implementation.</param>
    /// <param name="checkpoint">The interruption callback.</param>
    /// <exception cref="ArgumentOutOfRangeException">Unknown operation.</exception>
    private static void Run(string operation, string root, UpdatePackage package, bool forceJournal, Action<string> checkpoint)
    {
        switch (operation)
        {
            case ApplyOperation:
            {
                Replacement.Apply(root, package, RuntimeId, checkpoint, forceJournal);
                break;
            }

            case "rollback":
            {
                Replacement.Rollback(root, checkpoint);
                break;
            }

            case ConfirmOperation:
            {
                Replacement.Confirm(root, checkpoint);
                break;
            }

            case "recover":
            {
                _ = Replacement.Recover(root, checkpoint);
                break;
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(operation));
        }
    }

    /// <summary>Starts the filtered test executable and requires termination at its requested checkpoint.</summary>
    /// <param name="root">The installation path.</param>
    /// <param name="package">The release archive.</param>
    /// <param name="operation">The operation name.</param>
    /// <param name="forceJournal">The switching implementation.</param>
    /// <param name="checkpoint">The callback ordinal.</param>
    /// <returns>The process completion.</returns>
    /// <exception cref="IOException">Worker could not be launched.</exception>
    private static async Task KillAtCheckpoint(string root, UpdatePackage package, string operation, bool forceJournal, int checkpoint)
    {
        var host = Environment.ProcessPath ?? throw new IOException("Cannot locate the test host.");
        var start = new ProcessStartInfo(host) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        if (string.Equals(Path.GetFileNameWithoutExtension(host), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            start.ArgumentList.Add(typeof(ReplacementTests).Assembly.Location);
        }

        // Run as an independent test process, outside the parent's MTP session.
        foreach (var name in new List<string>(start.Environment.Keys))
        {
            if (name.StartsWith("TESTINGPLATFORM_", StringComparison.OrdinalIgnoreCase) || name.StartsWith("TUNIT_", StringComparison.OrdinalIgnoreCase))
            {
                _ = start.Environment.Remove(name);
            }
        }

        start.ArgumentList.Add("--treenode-filter");
        start.ArgumentList.Add("/*/*/ReplacementTests/ReplacementCrashWorker");
        var witness = Path.Combine(Path.GetDirectoryName(root)!, "killed-checkpoint");
        start.Environment[$"{Prefix}WITNESS"] = witness;
        start.Environment[$"{Prefix}ROOT"] = root;
        start.Environment[$"{Prefix}ARCHIVE"] = package.Archive;
        start.Environment[$"{Prefix}OPERATION"] = operation;
        start.Environment[$"{Prefix}JOURNAL"] = forceJournal.ToString();
        start.Environment[$"{Prefix}CHECKPOINT"] = checkpoint.ToString(System.Globalization.CultureInfo.InvariantCulture);
        using var process = Process.Start(start) ?? throw new IOException("Could not launch replacement crash worker.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var cancellation = new CancellationTokenSource(TestHangGuard.Duration);
        try
        {
            await process.WaitForExitAsync(cancellation.Token);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(true);
                await process.WaitForExitAsync();
            }
        }

        var diagnostics = $"Worker output {await output} {await error}";
        await Assert.That(File.Exists(witness)).IsTrue().Because(diagnostics);
        await Assert.That(process.HasExited).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(witness)).IsEqualTo((checkpoint + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>Creates the incoming release archive.</summary>
    /// <param name="directory">The test directory.</param>
    /// <param name="name">The archive name.</param>
    /// <returns>The release package.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static UpdatePackage NewPackage(TemporaryDirectory directory, string name = "new.zip") => Package(directory, name, (Executable, "new"), (Added, "added"));

    /// <summary>Creates a release archive from named files.</summary>
    /// <param name="directory">The test directory.</param>
    /// <param name="name">The archive name.</param>
    /// <param name="files">The payload entries.</param>
    /// <returns>The release package.</returns>
    private static UpdatePackage Package(TemporaryDirectory directory, string name, params (string Name, string Content)[] files)
    {
        var archive = directory.File(name);
        using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create))
        {
            foreach (var file in files)
            {
                using var writer = new StreamWriter(zip.CreateEntry($"ReactiveDB/{file.Name}").Open());
                writer.Write(file.Content);
            }
        }

        return new("2.0.0", archive, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(archive))));
    }
}
