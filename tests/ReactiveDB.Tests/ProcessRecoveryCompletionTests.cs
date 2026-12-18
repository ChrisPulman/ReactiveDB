// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Verifies durable transactions after the recovery probe exits normally.</summary>
public sealed class ProcessRecoveryCompletionTests
{
    /// <summary>Releases the normal probe and recovers both committed rows.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NormalProbeCompletesAndPersistsRows()
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "normal.dbrx");
            await RunProbeAsync(path, 0);
            await using var recovered = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            var rows = await recovered.Current.QuerySql("SELECT id FROM entries ORDER BY id", CancellationToken.None).ToArrayAsync();
            const int rowCount = 2;
            await Assert.That(rows.Length).IsEqualTo(rowCount);
            await Assert.That(rows[0]["id"]).IsEqualTo(1);
            await Assert.That(rows[1]["id"]).IsEqualTo(rowCount);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Releases cycle barriers and recovers both sides of each transaction.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CycleProbeCompletesAndPersistsPairs()
    {
        const int cycles = 2;
        const int rowsPerCycle = 2;
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "cycles.dbrx");
            for (var cycle = 1; cycle <= cycles; cycle++)
            {
                await RunProbeAsync(path, cycle);
                await using var recovered = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
                var credits = await recovered.Current.QuerySql("SELECT id FROM credits ORDER BY id", CancellationToken.None).ToArrayAsync();
                var debits = await recovered.Current.QuerySql("SELECT id FROM debits ORDER BY id", CancellationToken.None).ToArrayAsync();
                await Assert.That(credits.Length).IsEqualTo(cycle * rowsPerCycle);
                await Assert.That(debits.Length).IsEqualTo(cycle * rowsPerCycle);
                for (var index = 0; index < cycle * rowsPerCycle; index++)
                {
                    var expected = index < cycle ? index - cycle : index - cycle + 1;
                    await Assert.That(credits[index]["id"]).IsEqualTo(expected);
                    await Assert.That(debits[index]["id"]).IsEqualTo(expected);
                }
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Runs the probe through its input barrier and waits for successful exit.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="cycle">Cycle number, or zero for normal mode.</param>
    /// <returns>Completion.</returns>
    private static async Task RunProbeAsync(string path, int cycle)
    {
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardInput = true };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "ReactiveDB.RecoveryProbe.dll"));
        start.ArgumentList.Add(path);
        if (cycle > 0)
        {
            start.ArgumentList.Add("cycles");
            start.ArgumentList.Add(cycle.ToString(CultureInfo.InvariantCulture));
        }

        using var process = Process.Start(start)!;
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        try
        {
            if (cycle > 0)
            {
                await Assert.That(await process.StandardOutput.ReadLineAsync(deadline.Token)).IsEqualTo("acknowledged");
            }

            await Assert.That(await process.StandardOutput.ReadLineAsync(deadline.Token)).IsEqualTo("staged");
            await process.StandardInput.WriteLineAsync("continue");
            process.StandardInput.Close();
#if NET11_0_OR_GREATER
            var status = await process.WaitForExitStatusAsync(deadline.Token);
            await Assert.That(status.ExitCode).IsEqualTo(0);
            await Assert.That(status.Signal).IsNull();
            await Assert.That(status.Canceled).IsFalse();
#else
            await process.WaitForExitAsync(deadline.Token);
            await Assert.That(process.ExitCode).IsEqualTo(0);
#endif
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill();
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(1));
            }
        }
    }
}
