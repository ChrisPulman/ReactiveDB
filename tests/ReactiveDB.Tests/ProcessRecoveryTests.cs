// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB.Tests;

/// <summary>Verifies recovery after a process exits inside an uncommitted transaction.</summary>
public sealed class ProcessRecoveryTests
{
    /// <summary>Restores committed WAL entries and discards the staged transaction.</summary>
    /// <param name="terminate">Whether to terminate the process before the callback can commit.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RecoverAfterExit(bool terminate)
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "recovery.dbrx");
            var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardInput = true };
            start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "ReactiveDB.RecoveryProbe.dll"));
            start.ArgumentList.Add(path);
            using var process = Process.Start(start)!;
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            try
            {
                var signal = await process.StandardOutput.ReadLineAsync(timeout.Token);
                await Assert.That(signal).IsEqualTo("staged");
                if (!terminate)
                {
                    process.StandardInput.Close();
                    await process.WaitForExitAsync(timeout.Token);
                }
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill();
                }

                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(1));
            }

            await WaitForLeaseReleaseAsync(path, timeout.Token);
            await using var recovered = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            var rows = await recovered.Current.QuerySql("SELECT id FROM entries ORDER BY id", CancellationToken.None).ToArrayAsync();
            const int bothRows = 2;
            await Assert.That(rows.Length).IsEqualTo(terminate ? 1 : bothRows);
            await Assert.That(rows[0]["id"]).IsEqualTo(1);
            if (!terminate)
            {
                await Assert.That(rows[1]["id"]).IsEqualTo(bothRows);
            }

            await Assert.That(await recovered.ExecuteSqlAsync("INSERT INTO entries VALUES (3)", CancellationToken.None)).IsEqualTo(1L);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Terminates a process at different moments of continuous key rotations and recovers every acknowledged commit.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RecoverAfterExitDuringKeyRotation()
    {
        const int cycles = 6;
        const int delayStep = 7;
        const byte seed = 7;
        var directory = Directory.CreateTempSubdirectory();
        var key = new byte[DatabaseKeyRing.KeySize];
        Array.Fill(key, seed);
        using var ring = new DatabaseKeyRing("probe", key);
        try
        {
            var path = Path.Combine(directory.FullName, "rotation.dbrx");
            var acknowledged = 0;
            for (var cycle = 0; cycle < cycles; cycle++)
            {
                acknowledged += await TerminateRotationAsync(path, cycle + 1, TimeSpan.FromMilliseconds(cycle * delayStep));
                await using var recovered = await DatabaseFile.OpenAsync(path, new(), new DatabaseFileOptions { KeyProvider = ring }, CancellationToken.None);
                var rows = await recovered.Current.QuerySql("SELECT id FROM entries", CancellationToken.None).CountAsync();
                await Assert.That(rows).IsGreaterThanOrEqualTo(acknowledged);
                await recovered.RotateDataKeyAsync(CancellationToken.None);
                await Assert.That(recovered.EncryptionStatus!.Value.RotationPending).IsFalse();
                acknowledged = rows;
            }
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Starts the rotation probe and terminates it after some commits and a short delay.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="commits">Acknowledged commits to wait for.</param>
    /// <param name="delay">Additional time inside the next rotation.</param>
    /// <returns>Acknowledged commits.</returns>
    private static async Task<int> TerminateRotationAsync(string path, int commits, TimeSpan delay)
    {
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardInput = true };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "ReactiveDB.RecoveryProbe.dll"));
        start.ArgumentList.Add(path);
        start.ArgumentList.Add("rotate");
        using var process = Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        try
        {
            for (var commit = 0; commit < commits; commit++)
            {
                await Assert.That(await process.StandardOutput.ReadLineAsync(timeout.Token)).IsEqualTo("acknowledged");
            }

            await Task.Delay(delay, timeout.Token);
            await Assert.That(process.HasExited).IsFalse();
        }
        finally
        {
            process.Kill();
            await process.WaitForExitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(1));
        }

        await WaitForLeaseReleaseAsync(path, timeout.Token);
        return commits;
    }

    /// <summary>Waits for the operating system to release the terminated process's exclusive handle.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="token">Overall test deadline.</param>
    /// <returns>Completion when the existing lock is available again.</returns>
    private static async Task WaitForLeaseReleaseAsync(string path, CancellationToken token)
    {
        const int pollMilliseconds = 20;
        while (true)
        {
            try
            {
                using var lease = File.OpenHandle($"{path}.lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                return;
            }
            catch (IOException) when (!token.IsCancellationRequested)
            {
                await Task.Delay(pollMilliseconds, token);
            }
        }
    }
}
