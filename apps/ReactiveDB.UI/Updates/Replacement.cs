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
    private const string Owner = "owner";

    /// <summary>The committed transaction marker.</summary>
    private const string Committed = "committed";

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
    /// <exception cref="IOException">The filesystem cannot safely complete the operation.</exception>
    internal static void Apply(string root, UpdatePackage package, string rid, Action<string>? checkpoint)
    {
        root = Validate(root);
        var work = Work(root);
        if (Directory.Exists(work) || File.Exists(work) || File.Exists(Path.Combine(root, Token)))
        {
            throw new IOException("An update transaction already exists.");
        }

        _ = Directory.CreateDirectory(work);
        Write(Path.Combine(work, Owner), root);
        Sync(Path.GetDirectoryName(root)!);
        checkpoint?.Invoke("owned");
        var tree = Path.Combine(work, "tree");
        Copy(root, tree, false);
        checkpoint?.Invoke("copied");
        Stage(package, rid, work, tree);
        Write(Path.Combine(tree, Token), root);
        checkpoint?.Invoke("prepared");
        Write(Path.Combine(work, "ready"), root);
        checkpoint?.Invoke("ready");
        Switch(root, tree, work, checkpoint);
    }

    /// <summary>Gets whether an owned transaction exists.</summary>
    /// <param name="root">The root value.</param>
    /// <returns>The operation result.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Pending(string root) => Owned(Validate(root));

    /// <summary>Recovers interrupted switching and permits one unconfirmed launch.</summary>
    /// <param name="root">The root value.</param>
    /// <returns>Whether the caller must restart into the restored installation.</returns>
    internal static bool Recover(string root)
    {
        root = Validate(root);
        if (!Owned(root))
        {
            return false;
        }

        var work = Work(root);
        if (File.Exists(Path.Combine(work, Committed)))
        {
            File.Delete(Path.Combine(root, Token));
            CleanupCommitted(work);
            return false;
        }

        if (!File.Exists(Path.Combine(root, Token)))
        {
            var missing = !Directory.Exists(root);
            Rollback(root);
            return missing;
        }

        if (File.Exists(Path.Combine(work, "launched")))
        {
            Rollback(root);
            return true;
        }

        Write(Path.Combine(work, "launched"), root);
        return false;
    }

    /// <summary>Commits after the new UI is shown.</summary>
    /// <param name="root">The root value.</param>
    internal static void Confirm(string root)
    {
        root = Validate(root);
        if (!Owned(root))
        {
            return;
        }

        Write(Path.Combine(Work(root), Committed), root);
        File.Delete(Path.Combine(root, Token));
        CleanupCommitted(Work(root));
    }

    /// <summary>Restores the previous tree and retains newly created user files.</summary>
    /// <param name="root">The root value.</param>
    /// <exception cref="IOException">The filesystem cannot safely complete the operation.</exception>
    internal static void Rollback(string root)
    {
        root = Validate(root);
        if (!Owned(root))
        {
            return;
        }

        var work = Work(root);
        var backup = Path.Combine(work, "backup");
        if (!Directory.Exists(backup) && (File.Exists(Path.Combine(root, Token)) || File.Exists(Path.Combine(work, "rolling-back"))))
        {
            backup = Path.Combine(work, "tree");
        }

        if (Directory.Exists(backup))
        {
            Write(Path.Combine(work, "rolling-back"), root);
            if (Directory.Exists(root))
            {
                var payload = Path.Combine(work, "payload");
                using var directories = Directory.EnumerateDirectories(payload).GetEnumerator();
                if (!directories.MoveNext())
                {
                    throw new IOException("The release payload is missing.");
                }

                CopyUserFiles(root, backup, directories.Current);
                Directory.Move(root, Path.Combine(work, "failed"));
                Sync(work);
                Sync(Path.GetDirectoryName(root)!);
            }

            Directory.Move(backup, root);
            Sync(work);
            Sync(Path.GetDirectoryName(root)!);
            File.Delete(Path.Combine(root, Token));
        }

        Delete(work);
    }

    /// <summary>Switches the prepared tree into the installation path.</summary>
    /// <param name="root">The installation path.</param>
    /// <param name="tree">The prepared tree path.</param>
    /// <param name="work">The owned transaction directory.</param>
    /// <param name="checkpoint">The interruption observer.</param>
    private static void Switch(string root, string tree, string work, Action<string>? checkpoint)
    {
        if (Exchange(root, tree))
        {
            Sync(Work(root));
            Sync(Path.GetDirectoryName(root)!);
            checkpoint?.Invoke("exchanged");
        }
        else
        {
            Directory.Move(root, Path.Combine(work, "backup"));
            Sync(work);
            Sync(Path.GetDirectoryName(root)!);
            checkpoint?.Invoke("removed");
            Directory.Move(tree, root);
            Sync(work);
            Sync(Path.GetDirectoryName(root)!);
            checkpoint?.Invoke("installed");
        }
    }

    /// <summary>Extracts a release and overlays its files onto the staged installation.</summary>
    /// <param name="package">The package value.</param>
    /// <param name="rid">The rid value.</param>
    /// <param name="work">The work value.</param>
    /// <param name="tree">The tree value.</param>
    /// <exception cref="IOException">The filesystem cannot safely complete the operation.</exception>
    private static void Stage(UpdatePackage package, string rid, string work, string tree)
    {
        var payload = Directory.CreateDirectory(Path.Combine(work, "payload")).FullName;
        UpdateArchive.Extract(package.Archive, payload, rid);
        var bundle = "ReactiveDB";
        var executable = "ReactiveDB.UI";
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
        if (!File.Exists(Path.Combine(incoming, executable)))
        {
            throw new IOException("The update does not contain its executable.");
        }

        Copy(incoming, tree, true);
    }

    /// <summary>Validates an absolute directory that is not a link itself.</summary>
    /// <param name="root">The root value.</param>
    /// <returns>The operation result.</returns>
    /// <exception cref="IOException">The filesystem cannot safely complete the operation.</exception>
    private static string Validate(string root)
    {
        if (!Path.IsPathFullyQualified(root) || Path.GetPathRoot(root) == Path.TrimEndingDirectorySeparator(root))
        {
            throw new IOException("An absolute installation directory is required.");
        }

        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));

        // Parents belong to the system or the user and can be links, such as /var on macOS or a moved /home.
        var directory = new DirectoryInfo(root);
        return directory.Exists && (directory.Attributes & FileAttributes.ReparsePoint) != 0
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
        var owner = Path.Combine(work, Owner);
        return File.Exists(owner) && (File.GetAttributes(owner) & FileAttributes.ReparsePoint) == 0 && File.ReadAllText(owner) == root;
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
            else if (!File.Exists(packageEntry))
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
            throw new IOException("Could not open the update directory for synchronization.");
        }

        try
        {
            if (NativeMethods.SyncDirectory(descriptor) != 0)
            {
                throw new IOException("Could not persist the update directory.");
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
    /// <exception cref="IOException">The filesystem cannot safely complete the operation.</exception>
    private static void CleanupCommitted(string work)
    {
        foreach (var entry in Directory.EnumerateFileSystemEntries(work))
        {
            if (Path.GetFileName(entry) is Owner or Committed)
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

        File.Delete(Path.Combine(work, Owner));
        File.Delete(Path.Combine(work, Committed));
        Directory.Delete(work);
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

        /// <summary>Opens a Unix directory for synchronization.</summary>
        /// <param name="path">The path value.</param>
        /// <param name="flags">The flags value.</param>
        /// <returns>The operation result.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [LibraryImport("libc", EntryPoint = "open", StringMarshalling = StringMarshalling.Utf8)]
        internal static partial int OpenDirectory(string path, int flags);

        /// <summary>Flushes directory metadata.</summary>
        /// <param name="descriptor">The descriptor value.</param>
        /// <returns>The operation result.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [LibraryImport("libc", EntryPoint = "fsync")]
        internal static partial int SyncDirectory(int descriptor);

        /// <summary>Closes the directory descriptor.</summary>
        /// <param name="descriptor">The descriptor value.</param>
        /// <returns>The operation result.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [LibraryImport("libc", EntryPoint = "close")]
        internal static partial int CloseDirectory(int descriptor);
    }
}
