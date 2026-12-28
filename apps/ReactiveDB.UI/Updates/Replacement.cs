// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ReactiveDB.UI.Updates;

/// <summary>Replaces an installation while retaining a recoverable previous tree.</summary>
internal static partial class Replacement
{
    /// <summary>The marker distinguishing the new tree after an interrupted exchange.</summary>
    private const string Token = ".reactivedb-update-token";

    /// <summary>The transaction ownership marker.</summary>
    private const string Owner = ".owner";

    /// <summary>The committed transaction marker.</summary>
    private const string Committed = "committed";

    /// <summary>First launch began.</summary>
    private const string Launched = "launched";

    /// <summary>Rollback began.</summary>
    private const string Restoring = "rolling-back";

    /// <summary>The stream write buffer size.</summary>
    private const int BufferSize = 4096;

    /// <summary>The native current-directory descriptor.</summary>
    private const int CurrentDirectory = -100;

    /// <summary>The native exchange operation flag.</summary>
    private const uint ExchangeFlag = 2;

    /// <summary>Stages and switches an installation. The caller holds the installation lock.</summary>
    /// <param name="root">The root value.</param>
    /// <param name="package">The package value.</param>
    /// <param name="rid">The rid value.</param>
    /// <exception cref="IOException">The filesystem cannot safely complete the operation.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Apply(string root, UpdatePackage package, string rid) => Apply(root, package, rid, null);

    /// <summary>Stages and switches with interruption checkpoints for recovery tests.</summary>
    /// <param name="root">The root value.</param>
    /// <param name="package">The package value.</param>
    /// <param name="rid">The rid value.</param>
    /// <param name="checkpoint">The checkpoint value.</param>
    /// <param name="forceJournal">Exercise the portable fallback even on exchange-capable volumes.</param>
    /// <exception cref="IOException">The filesystem cannot safely complete the operation.</exception>
    internal static void Apply(string root, UpdatePackage package, string rid, Action<string>? checkpoint, bool forceJournal = false)
    {
        root = Validate(root);
        var work = Work(root);
        Reserve(root, work, checkpoint);
        var incoming = Stage(package, rid, work, out var executable);
        checkpoint?.Invoke("extracted");
        if (rid.StartsWith("osx-", StringComparison.Ordinal))
        {
            InstallBundle(root, incoming, executable, forceJournal, checkpoint);
            return;
        }

        var changes = Prepare(root, incoming, executable);
        checkpoint?.Invoke("prepared");
        if (!forceJournal && !OperatingSystem.IsWindows() && TryExchange(root, incoming, changes, checkpoint))
        {
            return;
        }

        InstallFiles(root, incoming, changes, checkpoint);
    }

    /// <summary>Gets whether an owned transaction exists.</summary>
    /// <param name="root">The root value.</param>
    /// <returns>The operation result.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Pending(string root) => Owned(Validate(root));

    /// <summary>Recovers interrupted switching and permits one unconfirmed launch.</summary>
    /// <param name="root">The root value.</param>
    /// <param name="checkpoint">Interruption observer.</param>
    /// <param name="saved">Reports a preserved bundle.</param>
    /// <returns>Whether the caller must restart into the restored installation.</returns>
    internal static bool Recover(string root, Action<string>? checkpoint = null, Action<string>? saved = null)
    {
        root = Validate(root);
        if (!Owned(root))
        {
            return false;
        }

        var work = Work(root);
        if (File.Exists(Path.Combine(work, Committed)))
        {
            FinishTransaction(root, checkpoint, saved);
            return false;
        }

        if (File.Exists(Path.Combine(work, BundlePlan)))
        {
            return RecoverBundle(root, checkpoint, saved);
        }

        if (File.Exists(Path.Combine(work, Journal)))
        {
            var entries = ReadJournal(work);
            if (MustRestore(work) || !Array.TrueForAll(entries, entry => Matches(Target(root, entry.Name), entry.After)))
            {
                var restart = !Matches(Target(root, entries[^1].Name), entries[^1].Before);
                Rollback(root, checkpoint);
                return restart;
            }
        }
        else if (!File.Exists(Path.Combine(root, Token)) || MustRestore(work))
        {
            var restart = File.Exists(Path.Combine(root, Token));
            Rollback(root, checkpoint);
            return restart;
        }

        PublishDecision(root, Launched);
        checkpoint?.Invoke(Launched);
        return false;
    }

    /// <summary>Determines whether recovery needs a helper outside the running Windows image.</summary>
    /// <param name="root">Installation path.</param>
    /// <returns>Whether this process must exit before restoration.</returns>
    internal static bool RequiresHelper(string root)
    {
        var work = Work(root);
        if (!OperatingSystem.IsWindows() || !Owned(root) || File.Exists(Path.Combine(work, Committed)) || !File.Exists(Path.Combine(work, Journal)))
        {
            return false;
        }

        var entries = ReadJournal(work);
        return !Matches(Target(root, entries[^1].Name), entries[^1].Before)
            && (MustRestore(work) || !Array.TrueForAll(entries, entry => Matches(Target(root, entry.Name), entry.After)));
    }

    /// <summary>Commits after the new UI is shown.</summary>
    /// <param name="root">The root value.</param>
    /// <param name="checkpoint">Interruption observer.</param>
    /// <param name="saved">Reports a preserved bundle.</param>
    internal static void Confirm(string root, Action<string>? checkpoint = null, Action<string>? saved = null)
    {
        root = Validate(root);
        if (!Owned(root))
        {
            return;
        }

        PublishDecision(root, Committed);
        checkpoint?.Invoke("committed");
        FinishTransaction(root, checkpoint, saved);
    }

    /// <summary>Restores the previous tree and retains newly created user files.</summary>
    /// <param name="root">The root value.</param>
    /// <param name="checkpoint">Interruption observer.</param>
    /// <param name="saved">Reports a preserved bundle.</param>
    /// <exception cref="IOException">The filesystem cannot safely complete the operation.</exception>
    internal static void Rollback(string root, Action<string>? checkpoint = null, Action<string>? saved = null)
    {
        root = Validate(root);
        if (!Owned(root))
        {
            return;
        }

        var work = Work(root);
        if (!Directory.Exists(work))
        {
            File.Delete($"{work}{Owner}");
            return;
        }

        if (!File.Exists(Path.Combine(work, Committed)))
        {
            PublishDecision(root, Restoring);
            checkpoint?.Invoke(Restoring);
            RestoreInstallation(root, work, checkpoint);
            PublishDecision(root, Committed);
            checkpoint?.Invoke("rolled-back");
        }

        FinishTransaction(root, checkpoint, saved);
    }

    /// <summary>Compares existing paths across aliases such as /var and /private/var.</summary>
    /// <param name="left">First path.</param>
    /// <param name="right">Second path.</param>
    /// <returns>Whether both paths identify the same location.</returns>
    internal static bool SamePath(string left, string right) =>
        OperatingSystem.IsWindows()
            ? string.Equals(left, right, StringComparison.OrdinalIgnoreCase)
            : left == right || PhysicalPath(left) == PhysicalPath(right);

    /// <summary>Resolves an existing Unix path without folding case on case-sensitive volumes.</summary>
    /// <param name="path">Existing path.</param>
    /// <returns>The physical path.</returns>
    /// <exception cref="IOException">Path resolution failed.</exception>
    internal static string PhysicalPath(string path) => OperatingSystem.IsWindows()
        ? Path.GetFullPath(path)
        : NativeMethods.RealPath(path, 0) ?? throw new IOException($"Could not resolve '{path}'.", new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError()));

    /// <summary>Restores the original tree using the recorded switch strategy.</summary>
    /// <param name="root">Installation path.</param>
    /// <param name="work">Transaction path.</param>
    /// <param name="checkpoint">Interruption observer.</param>
    /// <exception cref="IOException">Exchange failed.</exception>
    private static void RestoreInstallation(string root, string work, Action<string>? checkpoint)
    {
        if (File.Exists(Path.Combine(work, BundlePlan)))
        {
            if (BundleSwitched(root))
            {
                SwitchBundle(root, false);
                checkpoint?.Invoke("restored");
            }
        }
        else if (File.Exists(Path.Combine(work, Journal)))
        {
            RestoreFiles(root, work, checkpoint);
        }
        else if (File.Exists(Path.Combine(root, Token)))
        {
            var backup = Path.Combine(work, "tree");
            var payload = Directory.GetDirectories(Path.Combine(work, "payload"))[0];
            CopyUserFiles(root, backup, payload);
            if (!Exchange(root, backup))
            {
                throw new IOException("Could not exchange the previous installation.");
            }

            Sync(work);
            Sync(Path.GetDirectoryName(root)!);
            checkpoint?.Invoke("restored");
        }
    }

    /// <summary>Checks whether first launch or restoration already began.</summary>
    /// <param name="work">Transaction path.</param>
    /// <returns>Whether restoration is required.</returns>
    private static bool MustRestore(string work) => File.Exists(Path.Combine(work, Launched)) || File.Exists(Path.Combine(work, Restoring));

    /// <summary>Publishes ownership before creating staging data.</summary>
    /// <param name="root">Installation path.</param>
    /// <param name="work">Reserved transaction path.</param>
    /// <param name="checkpoint">Interruption observer.</param>
    /// <exception cref="IOException">A transaction already exists.</exception>
    private static void Reserve(string root, string work, Action<string>? checkpoint)
    {
        if (Directory.Exists(work) || File.Exists(work) || File.Exists($"{work}{Owner}") || File.Exists(Path.Combine(root, Token)))
        {
            throw new IOException("An update transaction already exists.");
        }

        var draft = $"{work}.{Guid.NewGuid():N}";
        Write(draft, root);
        Rename(draft, $"{work}{Owner}");
        checkpoint?.Invoke("reserved");
        _ = Directory.CreateDirectory(work);
        Sync(Path.GetDirectoryName(root)!);
        checkpoint?.Invoke("owned");
        Write(Path.Combine(work, $"{Restoring}.reserve"), root);
        Write(Path.Combine(work, $"{Committed}.reserve"), root);
        Write(Path.Combine(work, $"{Launched}.reserve"), root);
    }

    /// <summary>Publishes preallocated decisions without allocating file contents on a full volume.</summary>
    /// <param name="root">Installation path.</param>
    /// <param name="decision">Decision marker.</param>
    private static void PublishDecision(string root, string decision)
    {
        var destination = Path.Combine(Work(root), decision);
        if (File.Exists(destination))
        {
            return;
        }

        var reserve = $"{destination}.reserve";
        if (File.Exists(reserve))
        {
            Rename(reserve, destination);
        }
        else
        {
            Write(destination, root);
        }
    }

    /// <summary>Restores file transitions.</summary>
    /// <param name="root">Installation.</param>
    /// <param name="work">Transaction.</param>
    /// <param name="checkpoint">Observer.</param>
    private static void RestoreFiles(string root, string work, Action<string>? checkpoint)
    {
        foreach (var change in ReadJournal(work))
        {
            Replace(root, Path.Combine(work, "backup"), change.Name, change.After, change.Before);
            checkpoint?.Invoke($"restored {change.Name}");
        }
    }

    /// <summary>Stages and exchanges the installation.</summary>
    /// <param name="root">Installation.</param>
    /// <param name="incoming">Release.</param>
    /// <param name="changes">Transitions.</param>
    /// <param name="checkpoint">Observer.</param>
    /// <returns>Whether exchange succeeded.</returns>
    private static bool TryExchange(string root, string incoming, List<Change> changes, Action<string>? checkpoint)
    {
        var work = Work(root);
        var tree = Path.Combine(work, "tree");
        Copy(root, tree, false);
        foreach (var change in changes)
        {
            if (change.After == Missing)
            {
                File.Delete(Path.Combine(tree, change.Name));
            }
        }

        Copy(incoming, tree, true);
        Write(Path.Combine(tree, Token), root);
        checkpoint?.Invoke("copied");
        if (Exchange(root, tree))
        {
            Sync(work);
            Sync(Path.GetDirectoryName(root)!);
            checkpoint?.Invoke("exchanged");
            return true;
        }

        return false;
    }

    /// <summary>Extracts a release and overlays its files onto the staged installation.</summary>
    /// <param name="package">The package value.</param>
    /// <param name="rid">The rid value.</param>
    /// <param name="work">The work value.</param>
    /// <param name="executable">Relative executable path.</param>
    /// <returns>The incoming directory.</returns>
    /// <exception cref="IOException">The filesystem cannot safely complete the operation.</exception>
    private static string Stage(UpdatePackage package, string rid, string work, out string executable)
    {
        var payload = Directory.CreateDirectory(Path.Combine(work, "payload")).FullName;
        UpdateArchive.Extract(package.Archive, payload, rid, package.Sha256);
        var bundle = "ReactiveDB";
        executable = "ReactiveDB.UI";
        if (rid.StartsWith("osx-", StringComparison.Ordinal))
        {
            bundle = "ReactiveDB.app";
            executable = "Contents/MacOS/ReactiveDB.UI";
        }
        else if (rid.StartsWith("win-", StringComparison.Ordinal))
        {
            executable = "ReactiveDB.UI.exe";
        }

        var incoming = Path.Combine(payload, bundle);
        var program = Path.Combine(incoming, executable);
        if (!File.Exists(program))
        {
            throw new IOException("The update does not contain its executable.");
        }

        if (!OperatingSystem.IsWindows() && !rid.StartsWith("win-", StringComparison.Ordinal)
            && (File.GetUnixFileMode(program) & UnixFileMode.UserExecute) == 0)
        {
            throw new IOException("The update executable is not executable by its owner.");
        }

        return incoming;
    }

    /// <summary>Validates an absolute directory that is not a link itself.</summary>
    /// <param name="root">The root value.</param>
    /// <returns>The operation result.</returns>
    /// <exception cref="IOException">The filesystem cannot safely complete the operation.</exception>
    private static string Validate(string root)
    {
        if (!Path.IsPathFullyQualified(root) || Path.GetPathRoot(root) == Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)))
        {
            throw new IOException("An absolute installation directory is required.");
        }

        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));

        // Parents belong to the system or the user and can be links, such as /var on macOS or a moved /home.
        var directory = new DirectoryInfo(root);
        return directory.LinkTarget is not null || (directory.Exists && (directory.Attributes & FileAttributes.ReparsePoint) != 0)
            ? throw new IOException("An update must not replace a link.")
            : root;
    }

    /// <summary>Gets the installation's reserved sibling transaction directory.</summary>
    /// <param name="root">The root value.</param>
    /// <returns>The operation result.</returns>
    private static string Work(string root) => $"{root}.reactivedb-update";

    /// <summary>Checks ownership before touching a transaction.</summary>
    /// <param name="root">The root value.</param>
    /// <returns>The operation result.</returns>
    private static bool Owned(string root)
    {
        var work = Work(root);
        _ = Validate(work);
        var owner = $"{work}{Owner}";
        if (!File.Exists(owner) || (File.GetAttributes(owner) & FileAttributes.ReparsePoint) != 0)
        {
            return false;
        }

        var recorded = File.ReadAllText(owner);
        return Path.IsPathFullyQualified(recorded) && new DirectoryInfo(recorded).LinkTarget is null
            && SamePath(recorded, root);
    }

    /// <summary>Flushes transaction markers before changing directory names.</summary>
    /// <param name="path">The path value.</param>
    /// <param name="value">The marker contents.</param>
    private static void Write(string path, string value)
    {
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, FileOptions.WriteThrough);
        stream.Write(System.Text.Encoding.UTF8.GetBytes(value));
        stream.Flush(true);
        Sync(Path.GetDirectoryName(path)!);
    }

    /// <summary>Copies ordinary trees without traversing links.</summary>
    /// <param name="source">The source value.</param>
    /// <param name="destination">The destination value.</param>
    /// <param name="overwrite">The overwrite value.</param>
    /// <exception cref="IOException">The filesystem cannot safely complete the operation.</exception>
    private static void Copy(string source, string destination, bool overwrite)
    {
        _ = Validate(source);
        _ = Directory.CreateDirectory(destination);
        foreach (var entry in Directory.EnumerateFileSystemEntries(source))
        {
            if (Path.GetFileName(entry) == Token)
            {
                continue;
            }

            var attributes = File.GetAttributes(entry);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new IOException("Installation trees must not contain links.");
            }

            var target = Path.Combine(destination, Path.GetFileName(entry));
            if ((attributes & FileAttributes.Directory) != 0)
            {
                Copy(entry, target, overwrite);
            }
            else if (overwrite || !File.Exists(target))
            {
                File.Copy(entry, target, overwrite);
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(target, File.GetUnixFileMode(entry));
                }

                using var file = new FileStream(target, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
                file.Flush(true);
            }
        }

        Sync(destination);
    }

    /// <summary>Preserves user changes while excluding release-owned files from rollback.</summary>
    /// <param name="source">The source value.</param>
    /// <param name="destination">The destination value.</param>
    /// <param name="payload">The payload value.</param>
    /// <exception cref="IOException">The filesystem cannot safely complete the operation.</exception>
    private static void CopyUserFiles(string source, string destination, string payload)
    {
        _ = Validate(source);
        _ = Validate(destination);
        _ = Directory.CreateDirectory(destination);
        foreach (var entry in Directory.EnumerateFileSystemEntries(source))
        {
            var name = Path.GetFileName(entry);
            if (name == Token)
            {
                continue;
            }

            if ((File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0)
            {
                throw new IOException("Installation trees must not contain links.");
            }

            var target = Path.Combine(destination, name);
            var packageEntry = Path.Combine(payload, name);
            if (Directory.Exists(entry))
            {
                CopyUserFiles(entry, target, packageEntry);
            }
            else if (!File.Exists(packageEntry) && !Matches(target, Hash(entry)))
            {
                File.Copy(entry, target, true);
                using var file = new FileStream(target, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
                file.Flush(true);
            }
        }

        Sync(destination);
    }

    /// <summary>Persists Unix directory entries after durable file writes and renames.</summary>
    /// <param name="path">The path value.</param>
    /// <exception cref="IOException">The filesystem cannot safely complete the operation.</exception>
    private static void Sync(string path)
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
        {
            return;
        }

        var descriptor = NativeMethods.OpenDirectory(path, 0);
        if (descriptor < 0)
        {
            throw new IOException($"Could not open '{path}' for synchronization.", new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError()));
        }

        try
        {
            if (NativeMethods.SyncDirectory(descriptor) != 0)
            {
                throw new IOException($"Could not persist '{path}'.", new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError()));
            }
        }
        finally
        {
            _ = NativeMethods.CloseDirectory(descriptor);
        }
    }

    /// <summary>Deletes only validated, link-free trees.</summary>
    /// <param name="path">The path value.</param>
    /// <exception cref="IOException">The filesystem cannot safely complete the operation.</exception>
    private static void Delete(string path)
    {
        _ = Validate(path);
        foreach (var entry in Directory.EnumerateFileSystemEntries(path))
        {
            if ((File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0)
            {
                throw new IOException("Transaction trees must not contain links.");
            }

            if (Directory.Exists(entry))
            {
                Delete(entry);
            }
            else
            {
                File.Delete(entry);
            }
        }

        Directory.Delete(path);
    }

    /// <summary>Retains commit and ownership markers until old trees are removed.</summary>
    /// <param name="work">The work value.</param>
    /// <param name="checkpoint">Interruption observer.</param>
    /// <exception cref="IOException">The filesystem cannot safely complete the operation.</exception>
    private static void CleanupCommitted(string work, Action<string>? checkpoint)
    {
        foreach (var entry in Directory.EnumerateFileSystemEntries(work))
        {
            if (Path.GetFileName(entry) == Committed)
            {
                continue;
            }

            if (Directory.Exists(entry))
            {
                Delete(entry);
            }
            else
            {
                if ((File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0)
                {
                    throw new IOException("Transaction trees must not contain links.");
                }

                File.Delete(entry);
            }
        }

        // Persist removal of the undo log before dropping the commit decision.
        Sync(work);
        checkpoint?.Invoke("cleaned");
        File.Delete(Path.Combine(work, Committed));
        Directory.Delete(work);
        Sync(Path.GetDirectoryName(work)!);
        checkpoint?.Invoke("retired");
        File.Delete($"{work}{Owner}");
        Sync(Path.GetDirectoryName(work)!);
    }

    /// <summary>Uses a single directory exchange where the operating system supports it.</summary>
    /// <param name="left">The left value.</param>
    /// <param name="right">The right value.</param>
    /// <returns>The operation result.</returns>
    private static bool Exchange(string left, string right)
    {
        try
        {
            return OperatingSystem.IsLinux()
                ? NativeMethods.RenameAt2(CurrentDirectory, left, CurrentDirectory, right, ExchangeFlag) == 0
                : OperatingSystem.IsMacOS() && NativeMethods.RenameSwap(left, right, ExchangeFlag) == 0;
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
    }

    /// <summary>Native filesystem operations.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Linux atomic directory exchange.</summary>
        /// <param name="oldDirectory">The oldDirectory value.</param>
        /// <param name="oldPath">The oldPath value.</param>
        /// <param name="newDirectory">The newDirectory value.</param>
        /// <param name="newPath">The newPath value.</param>
        /// <param name="flags">The flags value.</param>
        /// <returns>The operation result.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [LibraryImport("libc", EntryPoint = "renameat2", StringMarshalling = StringMarshalling.Utf8)]
        internal static partial int RenameAt2(int oldDirectory, string oldPath, int newDirectory, string newPath, uint flags);

        /// <summary>macOS atomic directory exchange.</summary>
        /// <param name="oldPath">The oldPath value.</param>
        /// <param name="newPath">The newPath value.</param>
        /// <param name="flags">The flags value.</param>
        /// <returns>The operation result.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [LibraryImport("libSystem.B.dylib", EntryPoint = "renamex_np", StringMarshalling = StringMarshalling.Utf8)]
        internal static partial int RenameSwap(string oldPath, string newPath, uint flags);

        /// <summary>Resolves links in every component. The UTF-8 marshaller frees the allocated result.</summary>
        /// <param name="path">Input path.</param>
        /// <param name="buffer">Null to allocate the result.</param>
        /// <returns>The resolved name or null on failure.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [LibraryImport("libc", EntryPoint = "realpath", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
        internal static partial string? RealPath(string path, nint buffer);

        /// <summary>Opens a Unix directory for synchronization.</summary>
        /// <param name="path">The path value.</param>
        /// <param name="flags">The flags value.</param>
        /// <returns>The operation result.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [LibraryImport("libc", EntryPoint = "open", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
        internal static partial int OpenDirectory(string path, int flags);

        /// <summary>Flushes directory metadata.</summary>
        /// <param name="descriptor">The descriptor value.</param>
        /// <returns>The operation result.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [LibraryImport("libc", EntryPoint = "fsync", SetLastError = true)]
        internal static partial int SyncDirectory(int descriptor);

        /// <summary>Closes the directory descriptor.</summary>
        /// <param name="descriptor">The descriptor value.</param>
        /// <returns>The operation result.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [LibraryImport("libc", EntryPoint = "close")]
        internal static partial int CloseDirectory(int descriptor);
    }
}
