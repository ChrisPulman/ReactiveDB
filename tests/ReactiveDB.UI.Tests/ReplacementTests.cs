// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using ReactiveDB.UI.Updates;

namespace ReactiveDB.UI.Tests;

/// <summary>Exercises recovery from abrupt interruption at transaction boundaries.</summary>
public sealed class ReplacementTests
{
    /// <summary>The Executable test value.</summary>
    private const string Executable = "ReactiveDB.UI.exe";

    /// <summary>The Installation test value.</summary>
    private const string Installation = "installation";

    /// <summary>The Database test value.</summary>
    private const string Database = "database";

    /// <summary>The NewVersion test value.</summary>
    private const string NewVersion = "new";

    /// <summary>The OldVersion test value.</summary>
    private const string OldVersion = "old";

    /// <summary>The UserFile test value.</summary>
    private const string UserFile = "user.dbrx";

    /// <summary>The package runtime identifier.</summary>
    private const string RuntimeIdentifier = "win-x64";

    /// <summary>The SHA-256 hexadecimal length.</summary>
    private const int HashLength = 64;

    /// <summary>Every persisted boundary is recoverable without removing user files.</summary>
    /// <param name="boundary">The interruption checkpoint.</param>
    /// <returns>The asynchronous assertion completion.</returns>
    /// <exception cref="IOException">Simulates abrupt termination at the checkpoint.</exception>
    [Test]
    [Arguments("owned")]
    [Arguments("copied")]
    [Arguments("prepared")]
    [Arguments("ready")]
    [Arguments("removed")]
    [Arguments("installed")]
    [Arguments("exchanged")]
    public async Task InterruptedTransactionRetainsInstallation(string boundary)
    {
        using var directory = new TemporaryDirectory();
        var root = directory.File(Installation);
        _ = Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, Executable), OldVersion);
        await File.WriteAllTextAsync(Path.Combine(root, UserFile), Database);
        var package = Package(directory);
        try
        {
            Replacement.Apply(root, package, RuntimeIdentifier, step =>
            {
                if (step == boundary)
                {
                    throw new IOException("Simulated process termination");
                }
            });
        }
        catch (IOException)
        {
            // Deliberately do not unwind the transaction: model a terminated helper.
        }

        _ = Replacement.Recover(root);
        _ = Replacement.Recover(root);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, Executable))).IsEqualTo(OldVersion);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, UserFile))).IsEqualTo(Database);
        await Assert.That(Replacement.Pending(root)).IsFalse();
    }

    /// <summary>A shown new UI commits the replacement and retains user data.</summary>
    /// <returns>The asynchronous assertion completion.</returns>
    [Test]
    public async Task ConfirmedUpdateSurvivesRecovery()
    {
        using var directory = new TemporaryDirectory();
        var root = directory.File(Installation);
        _ = Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, Executable), OldVersion);
        await File.WriteAllTextAsync(Path.Combine(root, UserFile), Database);
        Replacement.Apply(root, Package(directory), RuntimeIdentifier);
        await Assert.That(Replacement.Recover(root)).IsFalse();
        Replacement.Confirm(root);
        await Assert.That(Replacement.Recover(root)).IsFalse();
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, Executable))).IsEqualTo(NewVersion);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, UserFile))).IsEqualTo(Database);
    }

    /// <summary>An installation below a linked folder is updated, but a link is never replaced.</summary>
    /// <returns>The asynchronous assertion completion.</returns>
    [Test]
    public async Task LinkedParentIsAccepted()
    {
        using var directory = new TemporaryDirectory();
        var real = Directory.CreateDirectory(directory.File("real")).FullName;

        // Windows needs a special right to create links.
        var linked = OperatingSystem.IsWindows() ? real : Directory.CreateSymbolicLink(directory.File("linked"), real).FullName;
        var root = Directory.CreateDirectory(Path.Combine(linked, Installation)).FullName;
        await File.WriteAllTextAsync(Path.Combine(root, Executable), OldVersion);
        Replacement.Apply(root, Package(directory), RuntimeIdentifier);
        Replacement.Confirm(root);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(real, Installation, Executable))).IsEqualTo(NewVersion);
        if (linked != real)
        {
            await Assert.That(() => Replacement.Pending(linked)).Throws<IOException>();
        }
    }

    /// <summary>Rollback preserves files created during the unconfirmed launch.</summary>
    /// <returns>The asynchronous assertion completion.</returns>
    [Test]
    public async Task RollbackRetainsNewUserFile()
    {
        using var directory = new TemporaryDirectory();
        var root = directory.File(Installation);
        _ = Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, Executable), OldVersion);
        Replacement.Apply(root, Package(directory), RuntimeIdentifier);
        await File.WriteAllTextAsync(Path.Combine(root, "new.dbrx"), Database);
        Replacement.Rollback(root);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, "new.dbrx"))).IsEqualTo(Database);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(root, Executable))).IsEqualTo(OldVersion);
    }

    /// <summary>Recovery leaves an unowned sibling directory untouched.</summary>
    /// <returns>The asynchronous assertion completion.</returns>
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

    /// <summary>Creates a minimal Windows release archive.</summary>
    /// <param name="directory">The temporary test directory.</param>
    /// <returns>The generated update package.</returns>
    private static UpdatePackage Package(TemporaryDirectory directory)
    {
        var archive = directory.File("update.zip");
        using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create))
        {
            using var writer = new StreamWriter(zip.CreateEntry("ReactiveDB/ReactiveDB.UI.exe").Open());
            writer.Write(NewVersion);
        }

        return new("2.0.0", archive, new string('0', HashLength));
    }
}
