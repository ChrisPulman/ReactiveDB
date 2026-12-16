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
