// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace ReactiveDB.UI.Updates;

/// <summary>Portable file journal for installations without atomic directory exchange.</summary>
internal static partial class Replacement
{
    /// <summary>Bits per hexadecimal digit.</summary>
    private const int BitsPerDigit = 4;

    /// <summary>Inventory of files delivered by the last update.</summary>
    private const string Inventory = ".reactivedb-files";

    /// <summary>Published only after all backups have reached disk.</summary>
    private const string Journal = "journal";

    /// <summary>Represents absence, distinct from the hash of an empty file.</summary>
    private const string Missing = "-";

    /// <summary>Calculates the release delta without treating arbitrary installation files as release assets.</summary>
    /// <param name="root">Installation path.</param>
    /// <param name="incoming">Extracted release.</param>
    /// <param name="executable">Executable relative path.</param>
    /// <returns>Ordered changes, ending with the executable.</returns>
    /// <exception cref="InvalidDataException">The update file or metadata is invalid or inaccessible.</exception>
    private static List<Change> Prepare(string root, string incoming, string executable)
    {
        var files = new Dictionary<string, string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var inventory = new System.Text.StringBuilder();
        foreach (var path in Directory.EnumerateFiles(incoming, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(incoming, path);
            var digest = Hash(path);
            files.Add(relative, digest);
            _ = inventory.AppendLine($"{digest}\t-\t{relative}");
        }

        if (File.Exists(Path.Combine(incoming, Inventory)) || File.Exists(Path.Combine(incoming, Token)))
        {
            throw new InvalidDataException("Release contains reserved update metadata.");
        }

        var changes = new List<Change>();
        var previous = Target(root, Inventory);
        if (File.Exists(previous))
        {
            CheckOwnership(root, previous, files, changes);
        }

        Write(Path.Combine(incoming, Inventory), inventory.ToString());
        files.Add(Inventory, Hash(Path.Combine(incoming, Inventory)));
        executable = executable.Replace('/', Path.DirectorySeparatorChar);
        var main = files[executable];
        _ = files.Remove(executable);
        foreach (var (name, after) in files)
        {
            changes.Add(new(name, Hash(Target(root, name)), after));
        }

        var installed = Hash(Target(root, executable));
        if (installed == Missing)
        {
            throw new InvalidDataException("The installed executable is missing.");
        }

        changes.Add(new(executable, installed, main));
        return changes;
    }

    /// <summary>Removes only unchanged release assets and refuses to overwrite user files.</summary>
    /// <param name="root">Installation.</param>
    /// <param name="previous">Last release inventory.</param>
    /// <param name="files">Incoming files.</param>
    /// <param name="changes">Planned transitions.</param>
    /// <exception cref="IOException">An incoming path would overwrite local changes.</exception>
    private static void CheckOwnership(string root, string previous, Dictionary<string, string> files, List<Change> changes)
    {
        var owned = new HashSet<string>(files.Comparer);
        foreach (var line in File.ReadLines(previous))
        {
            var (name, before, _) = Parse(line);
            if (before == Missing || !Matches(Target(root, name), before))
            {
                continue;
            }

            _ = owned.Add(name);
            if (!files.ContainsKey(name))
            {
                changes.Add(new(name, before, Missing));
            }
        }

        foreach (var name in files.Keys)
        {
            if (!owned.Contains(name) && File.Exists(Target(root, name)))
            {
                throw new IOException($"Update would overwrite a local file. Move '{name}' out of the installation and try again.");
            }
        }
    }

    /// <summary>Persists the entire undo log before the first live file changes.</summary>
    /// <param name="root">Installation directory.</param>
    /// <param name="incoming">Extracted release.</param>
    /// <param name="changes">Ordered file delta.</param>
    /// <param name="checkpoint">Interruption observer.</param>
    private static void InstallFiles(string root, string incoming, List<Change> changes, Action<string>? checkpoint)
    {
        var work = Work(root);
        var plan = new System.Text.StringBuilder();
        foreach (var change in changes)
        {
            _ = plan.AppendLine($"{change.Before}\t{change.After}\t{change.Name}");
            StageFile(root, incoming, change, checkpoint);
        }

        var draft = Path.Combine(work, "draft");
        Write(draft, plan.ToString());
        checkpoint?.Invoke("draft");
        Rename(draft, Path.Combine(work, Journal));
        checkpoint?.Invoke("journal");
        foreach (var change in changes)
        {
            Replace(root, incoming, change.Name, change.Before, change.After);
            checkpoint?.Invoke($"installed {change.Name}");
        }
    }

    /// <summary>Persists both sides of a file transition.</summary>
    /// <param name="root">Installation.</param>
    /// <param name="incoming">Release.</param>
    /// <param name="change">Transition.</param>
    /// <param name="checkpoint">Observer.</param>
    /// <exception cref="IOException">The update file or metadata is invalid or inaccessible.</exception>
    private static void StageFile(string root, string incoming, Change change, Action<string>? checkpoint)
    {
        var backup = Path.Combine(Work(root), "backup");
        if (change.Before != Missing)
        {
            var saved = Target(backup, change.Name);
            EnsureParent(saved);
            File.Copy(Target(root, change.Name), saved);
            Flush(saved);
            if (!Matches(saved, change.Before))
            {
                throw new IOException("An installation file changed during backup.");
            }

            checkpoint?.Invoke($"saved {change.Name}");
        }

        if (change.After == Missing)
        {
            return;
        }

        Flush(Target(incoming, change.Name));
        checkpoint?.Invoke($"staged {change.Name}");
    }

    /// <summary>Replays a single idempotent transition in either direction.</summary>
    /// <param name="root">Installation path.</param>
    /// <param name="source">Staging or backup path.</param>
    /// <param name="name">Relative name.</param>
    /// <param name="before">Expected current hash.</param>
    /// <param name="after">Desired hash.</param>
    /// <exception cref="IOException">The update file or metadata is invalid or inaccessible.</exception>
    private static void Replace(string root, string source, string name, string before, string after)
    {
        var destination = Target(root, name);
        var current = Hash(destination);
        if (current == after)
        {
            return;
        }

        if (current != before)
        {
            throw new IOException($"Update stopped because '{name}' changed.");
        }

        if (after == Missing)
        {
            File.Delete(destination);
            Sync(Path.GetDirectoryName(destination)!);
            return;
        }

        var staged = Target(source, name);
        if (!Matches(staged, after))
        {
            throw new IOException($"Invalid staged file '{name}'.");
        }

        EnsureParent(destination);
        Rename(staged, destination);
    }

    /// <summary>Publishes a single file without a copy or delete fallback.</summary>
    /// <param name="source">Staged file.</param>
    /// <param name="destination">Live path.</param>
    /// <exception cref="IOException">The update file or metadata is invalid or inaccessible.</exception>
    private static void Rename(string source, string destination)
    {
        if (OperatingSystem.IsWindows())
        {
            const uint replaceExistingWriteThrough = 0x9;
            if (MoveFile(source, destination, replaceExistingWriteThrough) == 0)
            {
                throw new IOException($"Could not replace '{destination}'.", new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError()));
            }
        }
        else
        {
            if (RenameFile(source, destination) != 0)
            {
                throw new IOException($"Could not rename '{destination}'.", new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError()));
            }

            Sync(Path.GetDirectoryName(destination)!);
            Sync(Path.GetDirectoryName(source)!);
        }
    }

    /// <summary>Creates and persists new directory components.</summary>
    /// <param name="path">File path.</param>
    private static void EnsureParent(string path)
    {
        var parent = Path.GetDirectoryName(path)!;
        if (Directory.Exists(parent))
        {
            return;
        }

        EnsureParent(parent);
        _ = Directory.CreateDirectory(parent);
        Sync(Path.GetDirectoryName(parent)!);
    }

    /// <summary>Persists file contents and directory entry.</summary>
    /// <param name="path">File path.</param>
    private static void Flush(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        file.Flush(true);
        Sync(Path.GetDirectoryName(path)!);
    }

    /// <summary>Restricts persistent names to ordinary files beneath the transaction root.</summary>
    /// <param name="root">Trusted base path.</param>
    /// <param name="name">Relative path from disk.</param>
    /// <returns>Validated destination.</returns>
    /// <exception cref="InvalidDataException">The update file or metadata is invalid or inaccessible.</exception>
    /// <exception cref="IOException">A link or directory occupies the target file path.</exception>
    private static string Target(string root, string name)
    {
        if (Path.IsPathRooted(name) || name.Contains(':') || Array.Exists(name.Split('/', '\\'), static part => part is "" or "." or ".." || Array.Exists(part.ToCharArray(), char.IsControl)))
        {
            throw new InvalidDataException("Unsafe update path.");
        }

        var path = root;

        // Only ancestors outside the installation or staging tree may be links.
        foreach (var part in name.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            _ = Validate(path);
            path = Path.Combine(path, part);
        }

        if (new FileInfo(path).LinkTarget is not null || Directory.Exists(path))
        {
            throw new IOException("Expected an ordinary update file.");
        }

        return path;
    }

    /// <summary>Reads the immutable transaction plan.</summary>
    /// <param name="work">Transaction directory.</param>
    /// <returns>Ordered transitions.</returns>
    /// <exception cref="InvalidDataException">The update file or metadata is invalid or inaccessible.</exception>
    private static Change[] ReadJournal(string work)
    {
        var changes = Array.ConvertAll(File.ReadAllLines(Target(work, Journal)), Parse);
        if (changes.Length == 0 || changes[^1].After == Missing || changes[^1].Name.Replace('\\', '/') is not ("ReactiveDB.UI.exe" or "ReactiveDB.UI" or "Contents/MacOS/ReactiveDB.UI"))
        {
            throw new InvalidDataException("Incomplete update journal.");
        }

        return changes;
    }

    /// <summary>Reads an inventory or journal record.</summary>
    /// <param name="line">Delimited fields.</param>
    /// <returns>Parsed transition, whose name has the separators of the system.</returns>
    /// <exception cref="InvalidDataException">The update file or metadata is invalid or inaccessible.</exception>
    private static Change Parse(string line)
    {
        if (line.Split('\t') is not [var before, var after, var name] || !ValidHash(before) || !ValidHash(after))
        {
            throw new InvalidDataException("Invalid update inventory.");
        }

        return new(name.Replace('/', Path.DirectorySeparatorChar), before, after);
    }

    /// <summary>Checks a persisted digest.</summary>
    /// <param name="value">Digest or absence marker.</param>
    /// <returns>Whether the field is well formed.</returns>
    private static bool ValidHash(string value) => value == Missing || (value.Length == SHA256.HashSizeInBits / BitsPerDigit && Array.TrueForAll(value.ToCharArray(), char.IsAsciiHexDigit));

    /// <summary>Compares a file digest against a journal entry.</summary>
    /// <param name="path">File path.</param>
    /// <param name="expected">Expected digest.</param>
    /// <returns>Whether the file has the expected contents.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Matches(string path, string expected) =>
        CryptographicOperations.FixedTimeEquals(System.Text.Encoding.ASCII.GetBytes(Hash(path)), System.Text.Encoding.ASCII.GetBytes(expected));

    /// <summary>Hashes an existing file.</summary>
    /// <param name="path">File path.</param>
    /// <returns>SHA-256 or absence marker.</returns>
    private static string Hash(string path)
    {
        if (!File.Exists(path))
        {
            return Missing;
        }

        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    /// <summary>Windows same-volume rename.</summary>
    /// <param name="source">Source file.</param>
    /// <param name="destination">Destination file.</param>
    /// <param name="flags">Move flags.</param>
    /// <returns>Nonzero on success.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll", EntryPoint = "MoveFileExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial int MoveFile(string source, string destination, uint flags);

    /// <summary>Unix same-volume rename.</summary>
    /// <param name="source">Source file.</param>
    /// <param name="destination">Destination file.</param>
    /// <returns>Zero on success.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    [LibraryImport("libc", EntryPoint = "rename", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int RenameFile(string source, string destination);

    /// <summary>One reversible file transition.</summary>
    /// <param name="Name">Relative path.</param>
    /// <param name="Before">Original digest.</param>
    /// <param name="After">Incoming digest.</param>
    private sealed record Change(string Name, string Before, string After);
}
