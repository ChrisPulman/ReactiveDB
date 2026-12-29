// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Updates;

/// <summary>Hands an installation back to Windows Installer, which only knows the files of its own package.</summary>
internal static partial class Replacement
{
    /// <summary>Removes the files that updates have added, their inventory and an unfinished transaction. The caller holds the installation lock.</summary>
    /// <param name="root">Installation directory.</param>
    /// <param name="packaged">Relative paths that belong to the package of Windows Installer.</param>
    /// <exception cref="IOException">A file is in use, or the installation contains a link.</exception>
    internal static void Forget(string root, HashSet<string> packaged)
    {
        root = Validate(root);
        var work = Work(root);
        var owned = Owned(root);

        // A partial switch can have added files that no inventory names yet.
        if (owned && File.Exists(Path.Combine(work, Journal)))
        {
            RemoveAdded(root, Path.Combine(work, Journal), packaged, static change => change.After);
        }

        var inventory = Path.Combine(root, Inventory);
        if (File.Exists(inventory))
        {
            RemoveAdded(root, inventory, packaged, static change => change.Before);
            File.Delete(inventory);
        }

        if (!owned)
        {
            return;
        }

        if (!Directory.Exists(work))
        {
            File.Delete($"{work}{Owner}");
            return;
        }

        PublishDecision(root, Committed);
        FinishTransaction(root, null, null);
    }

    /// <summary>Deletes the listed files that are not part of the package and that nobody has changed.</summary>
    /// <param name="root">Installation directory.</param>
    /// <param name="list">Inventory or journal.</param>
    /// <param name="packaged">Relative paths of the package.</param>
    /// <param name="installed">Selects the digest that the update has installed.</param>
    private static void RemoveAdded(string root, string list, HashSet<string> packaged, Func<Change, string> installed)
    {
        foreach (var line in File.ReadLines(list))
        {
            string path;
            try
            {
                var change = Parse(line);
                path = Target(root, change.Name);
                if (packaged.Contains(change.Name) || installed(change) == Missing || !Matches(path, installed(change)))
                {
                    continue;
                }
            }
            catch (InvalidDataException)
            {
                // A damaged line names no file that an update has added. The others still count.
                continue;
            }

            File.Delete(path);
            RemoveEmptyParents(root, path);
        }
    }

    /// <summary>Deletes the folders of an added file when nothing else is in them.</summary>
    /// <param name="root">Installation directory, which stays.</param>
    /// <param name="path">Deleted file.</param>
    private static void RemoveEmptyParents(string root, string path)
    {
        for (var folder = Path.GetDirectoryName(path)!; folder.Length > root.Length; folder = Path.GetDirectoryName(folder)!)
        {
            using (var entries = Directory.EnumerateFileSystemEntries(folder).GetEnumerator())
            {
                if (entries.MoveNext())
                {
                    return;
                }
            }

            Directory.Delete(folder);
        }
    }
}
