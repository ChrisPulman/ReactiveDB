// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB.Tests;

/// <summary>Checks which staged files an open removes after a process was terminated.</summary>
public sealed class LeftoverFilesTests
{
    /// <summary>Generated identifier.</summary>
    private const string Id = "0123456789abcdef0123456789abcdef";

    /// <summary>Database file name.</summary>
    private const string Name = "app.dbrx";

    /// <summary>Segment of a later version.</summary>
    private const string Segment = $"{Number}.wal";

    /// <summary>Number of a later version.</summary>
    private const string Number = "00000000000000000009";

    /// <summary>Content of an incomplete file.</summary>
    private const string Content = "staged";

    /// <summary>Files with exact generated names are removed. Every other file stays.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OpenRemovesOnlyItsStagedFiles()
    {
        using var root = new TransferRoot();
        var path = await CreateAsync(root);
        string[] removed = [$"{Name}.{Id}.tmp", $"{Name}.{Id}.backup.tmp", Path.Combine($"{Name}.wal", $"{Segment}.{Id}.tmp")];
        string[] kept =
        [
            $"{Name}.tmp",
            $"{Name}.{Id[1..].ToUpperInvariant()}F.tmp",
            $"{Name}.{Id[1..]}.tmp",
            $"{Name}.{Id}.copy",
            $"{Name}-{Id}.tmp",
            $"other.dbrx.{Id}.tmp",
            Path.Combine($"{Name}.wal", $"{Segment}.tmp"),
            Path.Combine($"{Name}.wal", $"a{Segment[1..]}.{Id}.tmp"),
            Path.Combine($"{Name}.wal", $"{Number}.log.{Id}.tmp"),
            Path.Combine($"{Name}.wal", $"{Segment[1..]}.{Id}.tmp"),
            Path.Combine($"{Name}.wal", "x.tmp"),
        ];
        foreach (var file in (string[])[.. removed, .. kept])
        {
            await File.WriteAllTextAsync(root.Combine(file), Content);
        }

        var directory = Directory.CreateDirectory(root.Combine($"{Name}.{Id[..^1]}0.tmp"));
        _ = await DatabaseIntegrity.CheckAsync(path, new(), CancellationToken.None);
        await Assert.That(Array.TrueForAll(removed, file => File.Exists(root.Combine(file)))).IsTrue();
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            await Assert.That((await database.Current.QuerySql("SELECT id FROM t", CancellationToken.None).SingleAsync())["id"]).IsEqualTo(1);
        }

        await Assert.That(Array.Exists(removed, file => File.Exists(root.Combine(file)))).IsFalse();
        await Assert.That(Array.TrueForAll(kept, file => File.Exists(root.Combine(file)))).IsTrue();
        await Assert.That(directory.Exists).IsTrue();
    }

    /// <summary>A backup to a free name can still run, so its staged file stays until a database exists there.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BackupStagedBesideFreeNameStays()
    {
        using var root = new TransferRoot();
        var staged = root.Combine($"{Name}.{Id}.backup.tmp");
        await File.WriteAllTextAsync(staged, Content);
        await using var database = await DatabaseFile.OpenAsync(root.Combine(Name), new(), CancellationToken.None);
        await Assert.That(File.Exists(staged)).IsTrue();
    }

    /// <summary>A file that a process uses stays and does not prevent the open.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FileInUseStays()
    {
        using var root = new TransferRoot();
        var path = await CreateAsync(root);
        var staged = root.Combine($"{Name}.{Id}.tmp");
        await using (new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            await using var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(File.Exists(staged)).IsTrue();
        }

        await using var next = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await Assert.That(File.Exists(staged)).IsFalse();
    }

    /// <summary>A failed recovery keeps every file as evidence.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FailedRecoveryKeepsStagedFiles()
    {
        using var root = new TransferRoot();
        var path = await CreateAsync(root);
        var staged = root.Combine($"{Name}.{Id}.tmp");
        await File.WriteAllTextAsync(staged, Content);
        await File.WriteAllTextAsync(path, "damaged");
        await Assert.That(async () => await DatabaseFile.OpenAsync(path, new(), CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(File.Exists(staged)).IsTrue();
    }

    /// <summary>A second process cannot open the database, and does not remove files of the first one. The next owner removes them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RefusedOpenRemovesNothing()
    {
        using var root = new TransferRoot();
        var path = root.Combine(Name);
        string[] staged = [$"{path}.{Id}.tmp", $"{path}.{Id}.backup.tmp"];
        using (var process = StartProbe(path))
        {
            using var timeout = new CancellationTokenSource(TestHangGuard.Duration);
            await Assert.That(await process.StandardOutput.ReadLineAsync(timeout.Token)).IsEqualTo("staged");
            foreach (var file in staged)
            {
                await File.WriteAllTextAsync(file, Content, timeout.Token);
            }

            await Assert.That(async () => await DatabaseFile.OpenAsync(path, new(), CancellationToken.None)).Throws<IOException>();
            await Assert.That(async () => await DatabaseIntegrity.CheckAsync(path, new(), CancellationToken.None)).Throws<IOException>();
            await Assert.That(Array.TrueForAll(staged, File.Exists)).IsTrue();
            await FinishAsync(process, timeout.Token);
        }

        await using var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await Assert.That(Array.Exists(staged, File.Exists)).IsFalse();
    }

    /// <summary>Open attempts of another process do not disturb commits, checkpoints and key rotations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OpenAttemptsDoNotDisturbRotation()
    {
        const int commits = 25;
        using var root = new TransferRoot();
        var path = root.Combine(Name);
        using var process = StartProbe(path, "rotate");
        using var timeout = new CancellationTokenSource(TestHangGuard.Duration);
        for (var commit = 0; commit < commits; commit++)
        {
            await Assert.That(await process.StandardOutput.ReadLineAsync(timeout.Token)).IsEqualTo("acknowledged");
            await Assert.That(async () => await DatabaseFile.OpenAsync(path, new(), CancellationToken.None)).Throws<IOException>();
        }

        await FinishAsync(process, timeout.Token);
        await Assert.That(Directory.GetFiles(root.Path, "*.tmp", SearchOption.AllDirectories)).IsEmpty();
    }

    /// <summary>A backup succeeds while other owners open and close its free destination name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BackupSurvivesOpensOfItsDestination()
    {
        const int backups = 20;
        using var root = new TransferRoot();
        await using var database = await DatabaseFile.OpenAsync(await CreateAsync(root), new(), CancellationToken.None);
        for (var index = 0; index < backups; index++)
        {
            var destination = root.Combine($"copy{index}.dbrx");
            var backup = Task.Run(async () => await DatabaseBackup.WriteAsync(database.Current, destination, new(), CancellationToken.None));
            do
            {
                _ = await TryOpenAsync(destination);
            }
            while (!backup.IsCompleted);

            await backup;
            await using var copy = await DatabaseFile.OpenAsync(destination, new(), CancellationToken.None);
            await Assert.That(copy.Current.Version).IsEqualTo(database.Current.Version);
        }
    }

    /// <summary>A leftover file that this account cannot delete does not stop an open, and a later open removes it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProtectedFileDoesNotStopOpen()
    {
        using var root = new TransferRoot();
        var path = await CreateAsync(root);
        var staged = $"{path}.{Id}.tmp";
        await File.WriteAllTextAsync(staged, Content);
        File.SetAttributes(staged, FileAttributes.ReadOnly);
        try
        {
            await using var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That((await database.Current.QuerySql("SELECT id FROM t", CancellationToken.None).SingleAsync())["id"]).IsEqualTo(1);

            // The Unix superuser ignores the permission.
            await Assert.That(File.Exists(staged)).IsEqualTo(OperatingSystem.IsWindows() || !Environment.IsPrivilegedProcess);
        }
        finally
        {
            if (File.Exists(staged))
            {
                File.SetAttributes(staged, FileAttributes.Normal);
            }
        }

        await using (await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            await Assert.That(File.Exists(staged)).IsFalse();
        }
    }

    /// <summary>A link with a generated name is not a staged file, and neither it nor its target is removed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LinksStay()
    {
        using var root = new TransferRoot();
        var path = await CreateAsync(root);
        var target = root.Combine("target.txt");
        await File.WriteAllTextAsync(target, Content);
        var link = $"{path}.{Id}.tmp";
        _ = File.CreateSymbolicLink(link, target);
        await using var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await Assert.That(new FileInfo(link).LinkTarget).IsEqualTo(target);
        await Assert.That(await File.ReadAllTextAsync(target)).IsEqualTo(Content);
    }

    /// <summary>Opens and closes a database. The backup keeps the published file for its flush, and an open at that moment is refused.</summary>
    /// <param name="path">Database path.</param>
    /// <returns>Whether the open succeeded.</returns>
    private static async Task<bool> TryOpenAsync(string path)
    {
        try
        {
            await using var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>Starts the recovery probe as another process.</summary>
    /// <param name="arguments">Database path and mode.</param>
    /// <returns>Running process.</returns>
    private static Process StartProbe(params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardInput = true };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "ReactiveDB.RecoveryProbe.dll"));
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        return Process.Start(start)!;
    }

    /// <summary>Lets the probe close its database and requires success.</summary>
    /// <param name="process">Running probe.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>Completion.</returns>
    private static async Task FinishAsync(Process process, CancellationToken token)
    {
        process.StandardInput.Close();
        _ = await process.StandardOutput.ReadToEndAsync(token);
#if NET11_0_OR_GREATER
        var status = await process.WaitForExitStatusAsync(token);
        await Assert.That(status.ExitCode).IsEqualTo(0);
#else
        await process.WaitForExitAsync(token);
        await Assert.That(process.ExitCode).IsEqualTo(0);
#endif
    }

    /// <summary>Creates a database with a checkpoint, a journal directory and one row.</summary>
    /// <param name="root">Private folder.</param>
    /// <returns>Database path.</returns>
    private static async Task<string> CreateAsync(TransferRoot root)
    {
        var path = root.Combine(Name);
        await using var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER)", CancellationToken.None);
        await database.CheckpointAsync(CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (1)", CancellationToken.None);
        return path;
    }
}
