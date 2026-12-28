// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Tar;
using System.IO.Compression;
using System.Text;
using ReactiveDB.UI.Updates;

namespace ReactiveDB.UI.Tests.Updates;

/// <summary>Checks the complete signed bundle across replacement and recovery.</summary>
public sealed class BundleReplacementTests
{
    /// <summary>Archive wrapper.</summary>
    private const string Bundle = "ReactiveDB.app";

    /// <summary>Bundle runtime.</summary>
    private const string Runtime = "osx-arm64";

    /// <summary>Executable path.</summary>
    private const string Program = "Contents/MacOS/ReactiveDB.UI";

    /// <summary>Confirmation leaves exactly the release tree and saves the previous tree, including later local changes.</summary>
    /// <param name="forceJournal">Whether portable switching is forced.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ConfirmPreservesPreviousTreesOutsideSignedBundle(bool forceJournal)
    {
        using var directory = new TemporaryDirectory();
        var root = Directory.CreateDirectory(directory.File(Bundle)).FullName;
        Write(root, Program, "unmanaged executable");
        Write(root, "Contents/obsolete", "obsolete");
        Write(root, "local.db", "user data");
        _ = Directory.CreateDirectory(Path.Combine(root, "old-empty"));
        var oldTree = Tree(root);
        var first = Package(directory, "first.tar.gz", "first");
        var firstTree = ExtractTree(directory, first, "first-expected");

        Replacement.Apply(root, first, Runtime, null, forceJournal);
        await Assert.That(Tree(root)).IsEquivalentTo(firstTree);
        await Assert.That(Replacement.Recover(root)).IsFalse();
        await Assert.That(Tree(root)).IsEquivalentTo(firstTree);
        Replacement.Confirm(root);
        await Assert.That(Tree(root)).IsEquivalentTo(firstTree);
        await Assert.That(File.Exists($"{root}.reactivedb-files")).IsTrue();
        await Assert.That(Replacement.Pending(root)).IsFalse();
        var saved = SavedTrees(root);
        await Assert.That(saved.Length).IsEqualTo(1);
        await Assert.That(Tree(saved[0])).IsEquivalentTo(oldTree);

        Write(root, "Contents/Resources/local.db", "changed user data");
        _ = Directory.CreateDirectory(Path.Combine(root, "local-empty"));
        var modifiedTree = Tree(root);
        var second = Package(directory, "second.tar.gz", "second");
        var secondTree = ExtractTree(directory, second, "second-expected");
        Replacement.Apply(root, second, Runtime, null, forceJournal);
        await Assert.That(Tree(root)).IsEquivalentTo(secondTree);
        Replacement.Confirm(root);
        await Assert.That(Tree(root)).IsEquivalentTo(secondTree);
        var after = Array.FindAll(SavedTrees(root), path => path != saved[0]);
        await Assert.That(after.Length).IsEqualTo(1);
        await Assert.That(Tree(after[0])).IsEquivalentTo(modifiedTree);
    }

    /// <summary>Explicit rollback and failed first launch restore the old bundle and save new local changes.</summary>
    /// <param name="forceJournal">Whether portable switching is forced.</param>
    /// <param name="recover">Whether to use automatic recovery instead of explicit rollback.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task RollbackRestoresCompleteTree(bool forceJournal, bool recover)
    {
        using var directory = new TemporaryDirectory();
        var root = Directory.CreateDirectory(directory.File(Bundle)).FullName;
        Write(root, Program, "old executable");
        Write(root, "Contents/_CodeSignature/CodeResources", "old signature");
        Write(root, "Contents/CodeResources", "old ticket");
        Write(root, "Contents/obsolete", "old file");
        _ = Directory.CreateDirectory(Path.Combine(root, "old-empty"));
        var oldTree = Tree(root);
        var package = Package(directory, "rollback.tar.gz", "new");
        var releaseTree = ExtractTree(directory, package, "rollback-expected");

        Replacement.Apply(root, package, Runtime, null, forceJournal);
        await Assert.That(Tree(root)).IsEquivalentTo(releaseTree);
        await Assert.That(Replacement.Recover(root)).IsFalse();
        Write(root, "Contents/Resources/local.db", "created during launch");
        _ = Directory.CreateDirectory(Path.Combine(root, "launch-empty"));
        var modifiedTree = Tree(root);
        if (recover)
        {
            await Assert.That(Replacement.Recover(root)).IsTrue();
        }
        else
        {
            Replacement.Rollback(root);
        }

        await Assert.That(Tree(root)).IsEquivalentTo(oldTree);
        await Assert.That(Replacement.Pending(root)).IsFalse();
        await Assert.That(Replacement.Recover(root)).IsFalse();
        var saved = SavedTrees(root);
        await Assert.That(saved.Length).IsEqualTo(1);
        await Assert.That(Tree(saved[0])).IsEquivalentTo(modifiedTree);
    }

    /// <summary>Checks replay on either side of each irreversible decision.</summary>
    /// <param name="step">Simulated interruption.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("prepared")]
    [Arguments("exchanged")]
    [Arguments("committed")]
    [Arguments("restored")]
    public async Task InterruptedSwitchRecoversWholeTree(string step)
    {
        using var directory = new TemporaryDirectory();
        var root = Directory.CreateDirectory(directory.File(Bundle)).FullName;
        Write(root, Program, "original");
        Write(root, "local.db", "private");
        var original = Tree(root);
        var package = Package(directory, "update.tar.gz", "incoming");
        var incoming = ExtractTree(directory, package, "expected");
        await Assert.That(() =>
        {
            Replacement.Apply(root, package, Runtime, Interrupt);
            if (step == "restored")
            {
                Replacement.Rollback(root, Interrupt);
            }
            else
            {
                Replacement.Confirm(root, Interrupt);
            }
        }).Throws<OperationCanceledException>();

        string? reported = null;
        await Assert.That(Replacement.Recover(root, saved: path => reported = path)).IsFalse();
        if (step == "exchanged")
        {
            await Assert.That(Tree(root)).IsEquivalentTo(incoming);
            await Assert.That(Replacement.Recover(root)).IsTrue();
        }

        await Assert.That(Replacement.Pending(root)).IsFalse();
        await Assert.That(Tree(root)).IsEquivalentTo(step == "committed" ? incoming : original);
        if (step == "committed")
        {
            await Assert.That(reported).IsEqualTo(SavedTrees(root)[0]);
            await Assert.That(Tree(reported!)).IsEquivalentTo(original);
        }

        void Interrupt(string checkpoint)
        {
            if (checkpoint == step)
            {
                throw new OperationCanceledException();
            }
        }
    }

    /// <summary>Finds preserved bundles.</summary>
    /// <param name="root">Installation.</param>
    /// <returns>Sibling paths.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string[] SavedTrees(string root) => Directory.GetDirectories(Path.GetDirectoryName(root)!, $"{Path.GetFileName(root)}.saved-*");

    /// <summary>Captures all names, file bytes and permissions.</summary>
    /// <param name="root">Tree root.</param>
    /// <returns>Sorted entries.</returns>
    private static string[] Tree(string root)
    {
        var entries = new List<string>();
        foreach (var path in Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories))
        {
            var mode = OperatingSystem.IsWindows() ? 0 : (int)File.GetUnixFileMode(path);
            var data = Directory.Exists(path) ? "directory" : Convert.ToHexString(File.ReadAllBytes(path));
            entries.Add($"{Path.GetRelativePath(root, path)} {mode} {data}");
        }

        entries.Sort(StringComparer.Ordinal);
        return [.. entries];
    }

    /// <summary>Adds a local file.</summary>
    /// <param name="root">Tree root.</param>
    /// <param name="name">Relative path.</param>
    /// <param name="content">File text.</param>
    private static void Write(string root, string name, string content)
    {
        var path = Path.Combine(root, name);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    /// <summary>Extracts the comparison tree.</summary>
    /// <param name="directory">Fixture directory.</param>
    /// <param name="package">Release.</param>
    /// <param name="name">Destination.</param>
    /// <returns>Expected entries.</returns>
    private static string[] ExtractTree(TemporaryDirectory directory, UpdatePackage package, string name)
    {
        var staging = Directory.CreateDirectory(directory.File(name)).FullName;
        UpdateArchive.Extract(package.Archive, staging, Runtime);
        return Tree(Path.Combine(staging, Bundle));
    }

    /// <summary>Creates a synthetic signed layout.</summary>
    /// <param name="directory">Fixture directory.</param>
    /// <param name="name">Archive name.</param>
    /// <param name="version">Release identifier.</param>
    /// <returns>Test package.</returns>
    private static UpdatePackage Package(TemporaryDirectory directory, string name, string version)
    {
        var archive = directory.File(name);
        using (var file = File.Create(archive))
        using (var gzip = new GZipStream(file, CompressionMode.Compress))
        using (var tar = new TarWriter(gzip))
        {
            tar.WriteEntry(new PaxTarEntry(TarEntryType.Directory, $"{Bundle}/Contents/Resources/Empty/"));
            Add(tar, Program, $"{version} executable", true);
            Add(tar, "Contents/CodeResources", $"{version} ticket", false);
            Add(tar, "Contents/_CodeSignature/CodeResources", $"{version} signature", false);
            Add(tar, "Contents/Resources/data", $"{version} data", false);
        }

        return new("2.0.0", archive, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(archive))));
    }

    /// <summary>Adds a release file.</summary>
    /// <param name="tar">Archive writer.</param>
    /// <param name="name">Relative path.</param>
    /// <param name="content">File text.</param>
    /// <param name="executable">Set owner execute permission.</param>
    private static void Add(TarWriter tar, string name, string content, bool executable)
    {
        using var data = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var mode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        if (executable)
        {
            mode |= UnixFileMode.UserExecute;
        }

        tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, $"{Bundle}/{name}") { DataStream = data, Mode = mode });
    }
}
