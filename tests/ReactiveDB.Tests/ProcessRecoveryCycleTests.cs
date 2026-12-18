// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB.Tests;

/// <summary>Exercises acknowledged boundaries over repeated process interruptions.</summary>
public sealed class ProcessRecoveryCycleTests
{
    /// <summary>Preserves paired committed records and discards staged pairs across reopen cycles.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RepeatedInterruptionsPreservePairs()
    {
        const int cycles = 4;
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "cycles.dbrx");
            for (var cycle = 1; cycle <= cycles; cycle++)
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
                var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardInput = true };
                start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "ReactiveDB.RecoveryProbe.dll"));
                start.ArgumentList.Add(path);
                start.ArgumentList.Add("cycles");
                start.ArgumentList.Add(cycle.ToString(System.Globalization.CultureInfo.InvariantCulture));
                using var process = Process.Start(start)!;
                try
                {
                    await Assert.That(await process.StandardOutput.ReadLineAsync(deadline.Token)).IsEqualTo("acknowledged");
                    await Assert.That(await process.StandardOutput.ReadLineAsync(deadline.Token)).IsEqualTo("staged");
                }
                finally
                {
                    if (!process.HasExited)
                    {
                        process.Kill();
                    }

                    await process.WaitForExitAsync(deadline.Token);
                }

                await WaitForLeaseAsync(path, deadline.Token);
                await using var recovered = await DatabaseFile.OpenAsync(path, new(), deadline.Token);
                var credits = await recovered.Current.QuerySql("SELECT id FROM credits ORDER BY id", deadline.Token).ToArrayAsync();
                var debits = await recovered.Current.QuerySql("SELECT id FROM debits ORDER BY id", deadline.Token).ToArrayAsync();
                await Assert.That(credits.Length).IsEqualTo(cycle);
                await Assert.That(debits.Length).IsEqualTo(cycle);
                for (var index = 0; index < cycle; index++)
                {
                    await Assert.That(credits[index]["id"]).IsEqualTo(index + 1);
                    await Assert.That(debits[index]["id"]).IsEqualTo(index + 1);
                }
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Waits for process handle release within the cycle deadline.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="token">Cycle deadline.</param>
    /// <returns>Completion.</returns>
    private static async Task WaitForLeaseAsync(string path, CancellationToken token)
    {
        while (true)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                using var lease = File.OpenHandle($"{path}.lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                return;
            }
            catch (IOException)
            {
                await Task.Yield();
            }
        }
    }
}
