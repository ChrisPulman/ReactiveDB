// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.UI.Updates;

/// <summary>Switches signed releases without writing inside either bundle.</summary>
internal static partial class Replacement
{
    /// <summary>Snapshot of the original bundle published before exchange.</summary>
    private const string BundlePlan = "bundle";

    /// <summary>Staged bundle, then the displaced tree.</summary>
    private const string BundleTree = "bundle-tree";

    /// <summary>Intermediate directory for portable switches.</summary>
    private const string Moving = "moving";

    /// <summary>Publishes the snapshots before switching whole directories.</summary>
    /// <param name="root">Installed application.</param>
    /// <param name="incoming">Extracted release.</param>
    /// <param name="executable">Required executable.</param>
    /// <param name="portable">Exercise portable recovery.</param>
    /// <param name="checkpoint">Interruption observer.</param>
    /// <exception cref="InvalidDataException">Invalid bundle layout.</exception>
    private static void InstallBundle(string root, string incoming, string executable, bool portable, Action<string>? checkpoint)
    {
        if (!File.Exists(Target(root, executable)) || Path.Exists(Path.Combine(incoming, Inventory)) || Path.Exists(Path.Combine(incoming, Token)))
        {
            throw new InvalidDataException("Invalid application bundle or reserved update metadata.");
        }

        var work = Work(root);
        var tree = Path.Combine(work, BundleTree);
        _ = Target(Path.GetDirectoryName(root)!, Path.GetFileName(root) + Inventory);
        Directory.Move(incoming, tree);
        PersistBundle(tree);
        Write(Path.Combine(work, "save-id"), Guid.NewGuid().ToString("N"));
        Write(Path.Combine(work, Inventory), BundleInventory(tree));
        var draft = Path.Combine(work, "draft");
        Write(draft, BundleInventory(root));
        Rename(draft, Path.Combine(work, BundlePlan));
        checkpoint?.Invoke("prepared");
        SwitchBundle(root, portable);
        checkpoint?.Invoke("exchanged");
    }

    /// <summary>Flushes extracted files and directory entries before publication.</summary>
    /// <param name="tree">Freshly extracted, link-free directory.</param>
    private static void PersistBundle(string tree)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        foreach (var path in Directory.EnumerateFiles(tree))
        {
            using var handle = File.OpenHandle(path);
            RandomAccess.FlushToDisk(handle);
        }

        foreach (var child in Directory.EnumerateDirectories(tree))
        {
            PersistBundle(child);
        }

        Sync(tree);
    }

    /// <summary>Exchanges complete trees. A real Mac must never lose the launch path.</summary>
    /// <param name="root">Installed application.</param>
    /// <param name="portable">Force portable switching for tests.</param>
    /// <exception cref="IOException">The Mac volume does not support exchange.</exception>
    private static void SwitchBundle(string root, bool portable)
    {
        var work = Work(root);
        var tree = Validate(Path.Combine(work, BundleTree));
        if (portable || !Exchange(root, tree))
        {
            if (OperatingSystem.IsMacOS() && !portable)
            {
                throw new IOException("This volume cannot atomically exchange application bundles.");
            }

            var moving = Path.Combine(work, Moving);
            Directory.Move(root, moving);
            Directory.Move(tree, root);
            Directory.Move(moving, tree);
        }

        Sync(work);
        Sync(Path.GetDirectoryName(root)!);
    }

    /// <summary>Allows one launch of the exact incoming tree.</summary>
    /// <param name="root">Installation path.</param>
    /// <param name="checkpoint">Interruption observer.</param>
    /// <param name="saved">Reports the saved path.</param>
    /// <returns>Whether to restart.</returns>
    private static bool RecoverBundle(string root, Action<string>? checkpoint, Action<string>? saved)
    {
        var work = Work(root);
        var switched = BundleSwitched(root);
        if (!switched || MustRestore(work) || BundleInventory(root) != File.ReadAllText(Target(work, Inventory)))
        {
            Rollback(root, checkpoint, saved);
            return switched;
        }

        PublishDecision(root, Launched);
        checkpoint?.Invoke(Launched);
        return false;
    }

    /// <summary>Resolves a crash on either side of a swap without an in-bundle token.</summary>
    /// <param name="root">Installed application.</param>
    /// <returns>Whether the previous tree is in staging.</returns>
    /// <exception cref="IOException">Neither tree matches the original.</exception>
    private static bool BundleSwitched(string root)
    {
        var work = Work(root);
        var moving = Validate(Path.Combine(work, Moving));
        var tree = Validate(Path.Combine(work, BundleTree));
        if (Directory.Exists(moving))
        {
            Directory.Move(moving, Directory.Exists(root) ? tree : root);
        }

        var original = File.ReadAllText(Target(work, BundlePlan));
        if (BundleInventory(root) == original)
        {
            return false;
        }

        return BundleInventory(tree) == original ? true : throw new IOException("The previous application bundle changed.");
    }

    /// <summary>Records directories, file digests and Unix permissions, including empty directories.</summary>
    /// <param name="root">Bundle root.</param>
    /// <returns>Deterministic tree description.</returns>
    private static string BundleInventory(string root)
    {
        var result = new StringBuilder();
        AppendEntries(root, root, result);
        return result.ToString();
    }

    /// <summary>Rejects links before descending into a directory.</summary>
    /// <param name="root">Bundle root.</param>
    /// <param name="directory">Current directory.</param>
    /// <param name="result">Snapshot.</param>
    /// <exception cref="IOException">A link was encountered.</exception>
    private static void AppendEntries(string root, string directory, StringBuilder result)
    {
        foreach (var path in Directory.EnumerateFileSystemEntries(directory).Order(StringComparer.Ordinal))
        {
            var attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new IOException("Application bundles must not contain links.");
            }

            var folder = (attributes & FileAttributes.Directory) != 0;
            var mode = OperatingSystem.IsWindows() ? 0 : (int)File.GetUnixFileMode(path);
            var name = Path.GetRelativePath(root, path).Replace("%", "%25", StringComparison.Ordinal).Replace("\n", "%0A", StringComparison.Ordinal);
            _ = result.AppendLine($"{(folder ? Missing : Hash(path))}\t{mode}\t{name}");
            if (folder)
            {
                AppendEntries(root, path, result);
            }
        }
    }

    /// <summary>Finishes a durable decision before retiring the transaction.</summary>
    /// <param name="root">Installed application.</param>
    /// <param name="checkpoint">Interruption observer.</param>
    /// <param name="saved">Reports the saved path.</param>
    private static void FinishTransaction(string root, Action<string>? checkpoint, Action<string>? saved)
    {
        var work = Work(root);
        var plan = Target(work, BundlePlan);
        if (File.Exists(plan))
        {
            FinishBundle(root, saved);
            File.Delete(plan);
            Sync(work);
        }
        else if (File.Exists(Path.Combine(root, Token)))
        {
            File.Delete(Path.Combine(root, Token));
            Sync(root);
        }

        CleanupCommitted(work, checkpoint);
    }

    /// <summary>Keeps any tree that cannot be proven to be an unchanged release.</summary>
    /// <param name="root">Installed application.</param>
    /// <param name="saved">Reports the saved path.</param>
    private static void FinishBundle(string root, Action<string>? saved)
    {
        var work = Work(root);
        var rollback = File.Exists(Path.Combine(work, Restoring));
        var incoming = Target(work, Inventory);
        var previous = Target(Path.GetDirectoryName(root)!, Path.GetFileName(root) + Inventory);
        var expected = rollback ? incoming : previous;
        var tree = Validate(Path.Combine(work, BundleTree));
        var id = Guid.ParseExact(File.ReadAllText(Target(work, "save-id")), "N");
        var destination = $"{root}.saved-{id:N}";
        if (Directory.Exists(tree) && (!File.Exists(expected) || BundleInventory(tree) != File.ReadAllText(expected)))
        {
            Directory.Move(tree, destination);
            Sync(Path.GetDirectoryName(root)!);
            Sync(work);
        }

        if (Directory.Exists(destination))
        {
            saved?.Invoke(destination);
        }

        if (!rollback && File.Exists(incoming))
        {
            Rename(incoming, previous);
        }
    }
}
