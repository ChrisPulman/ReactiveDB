// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using ReactiveDB.Paged;
using ReactiveDB.PowerLoss;

namespace ReactiveDB.Tests;

/// <summary>Terminates the writer of a column file at random moments and checks every acknowledged row.</summary>
public sealed class PagedProcessRecoveryTests
{
    /// <summary>Schema width.</summary>
    private const int Columns = 2;

    /// <summary>Page cache budget.</summary>
    private const long CacheBytes = 65_536;

    /// <summary>Each interruption keeps all acknowledged rows and at most the one complete batch that was being committed.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RecoverAfterExitDuringAppends()
    {
        const int cycles = 12;
        const int seed = 803;
        var random = new SeededSequence(seed);
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "paged.dbrx");
            var rows = 0L;
            for (var cycle = 0; cycle < cycles; cycle++)
            {
                var (acknowledged, staged) = await TerminateAsync(path, random);
                await using var recovered = await PagedDatabase.OpenAsync(path, Columns, CacheBytes, CancellationToken.None);
                var count = recovered.Current.Count;
                await Assert.That(count == acknowledged || count == staged).IsTrue();
                await Assert.That(count).IsGreaterThan(rows);
                rows = 0;
                await foreach (var row in recovered.Current.ScanAsync(CancellationToken.None))
                {
                    if (row[0] != rows || row[1] != ~rows)
                    {
                        Assert.Fail($"Row {rows} of cycle {cycle} is wrong.");
                    }

                    rows++;
                }

                await Assert.That(rows).IsEqualTo(count);
            }
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Terminates the writer after a random number of commits and a random amount of further work.</summary>
    /// <param name="path">Column file.</param>
    /// <param name="random">Seeded source.</param>
    /// <returns>Row counts of the last acknowledged and the last started commit.</returns>
    private static async Task<(long Acknowledged, long Staged)> TerminateAsync(string path, SeededSequence random)
    {
        const int mostCommits = 6;
        const int mostSpins = 400_000;
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardInput = true };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "ReactiveDB.RecoveryProbe.dll"));
        start.ArgumentList.Add(path);
        start.ArgumentList.Add("paged");
        start.ArgumentList.Add(random.Next(0, int.MaxValue).ToString(CultureInfo.InvariantCulture));
        using var process = Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TestHangGuard.Duration);
        var progress = new Dictionary<string, long>(StringComparer.Ordinal);
        try
        {
            var commits = random.Next(1, mostCommits);
            while (commits > 0)
            {
                var line = await process.StandardOutput.ReadLineAsync(timeout.Token);
                await Assert.That(line).IsNotNull();
                commits -= Record(progress, line!) == "acknowledged" ? 1 : 0;
            }

            Thread.SpinWait(random.Next(0, mostSpins));
            await Assert.That(process.HasExited).IsFalse();
        }
        finally
        {
            process.Kill();
            await process.WaitForExitAsync(CancellationToken.None).WaitAsync(TestHangGuard.Duration);
        }

        // The writer can have acknowledged further commits before it was terminated. Its last line can be incomplete.
        var rest = await process.StandardOutput.ReadToEndAsync(timeout.Token);
        foreach (var line in rest[..(rest.LastIndexOf('\n') + 1)].Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            _ = Record(progress, line);
        }

        await WaitForReleaseAsync(path, timeout.Token);
        return (progress["acknowledged"], progress["staged"]);
    }

    /// <summary>Records one message of the writer.</summary>
    /// <param name="progress">Latest row count by kind.</param>
    /// <param name="line">Kind and row count.</param>
    /// <returns>Kind of the message.</returns>
    private static string Record(Dictionary<string, long> progress, string line)
    {
        var separator = line.IndexOf(' ', StringComparison.Ordinal);
        var kind = line[..separator];
        progress[kind] = long.Parse(line.AsSpan(separator + 1), CultureInfo.InvariantCulture);
        return kind;
    }

    /// <summary>Waits until the operating system has released the file of the terminated process.</summary>
    /// <param name="path">Column file.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>Completion.</returns>
    private static async Task WaitForReleaseAsync(string path, CancellationToken token)
    {
        while (true)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                File.OpenHandle(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None).Dispose();
                return;
            }
            catch (IOException)
            {
                await Task.Yield();
            }
        }
    }
}
