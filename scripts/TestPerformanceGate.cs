#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
#:package TUnit
#:include ../benchmarks/ReactiveDB.PerformanceGate/GateComparison.cs
#:include DirectoryCleanup.cs
#:include ../benchmarks/ReactiveDB.Benchmarks/EndToEnd/SplitMix64.cs

using ReactiveDB.Benchmarks.EndToEnd;
using ReactiveDB.PerformanceGate;

namespace ReactiveDB.Verification;

/// <summary>Exercises the same TSV reader and decision used by the CI gate.</summary>
public sealed class TestPerformanceGate
{
    /// <summary>Checks unequal mode counts, both limits, and a slow-mode-only regression.</summary>
    /// <param name="fast">Candidate fast time.</param>
    /// <param name="slow">Candidate slow time.</param>
    /// <param name="bytes">Candidate allocation.</param>
    /// <param name="exitCode">Expected command status.</param>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    [Arguments(18_800, 23_800, 100, 0)]
    [Arguments(21_619, 27_369, 110, 0)]
    [Arguments(21_620, 27_370, 110, 0)]
    [Arguments(21_621, 27_370, 110, 1)]
    [Arguments(21_808, 27_608, 100, 1)]
    [Arguments(18_800, 27_608, 100, 1)]
    [Arguments(18_800, 23_800, 111, 1)]
    public async Task CompareAsync(int fast, int slow, int bytes, int exitCode)
    {
        const int BaseFast = 18_800;
        const int BaseSlow = 23_800;
        const int BaseBytes = 100;
        const int BaseFastCount = 11;
        const int HeadFastCount = 5;
        const int Processes = 16;
        const int Samples = 3;
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var baseline = Path.Combine(root.FullName, "base.tsv");
            var candidate = Path.Combine(root.FullName, "head.tsv");
            await File.WriteAllLinesAsync(baseline, Measurements(BaseFast, BaseSlow, BaseBytes, BaseFastCount));
            await File.WriteAllLinesAsync(candidate, Measurements(fast, slow, bytes, HeadFastCount));
            var result = GateComparison.Run(baseline, candidate, Processes, Samples, new Dictionary<string, int> { ["RangeRead/1024"] = 1 }, TextWriter.Null, []);
            await Assert.That(result).IsEqualTo(exitCode);
        }
        finally
        {
            await DirectoryCleanup.DeleteAsync(root);
        }

        static IEnumerable<string> Measurements(int first, int second, int allocation, int fastCount)
        {
            for (var process = 0; process < Processes; process++)
            {
                yield return GateComparison.Header;
                for (var sample = -1; sample <= 1; sample++)
                {
                    yield return $"RangeRead/1024\t1\t{(process < fastCount ? first : second) + sample}\t{allocation}";
                }
            }
        }
    }

    /// <summary>Rejects missing process boundaries even with the right overall sample count.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task MissingProcessAsync()
    {
        const int Rounds = 2;
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(root.FullName, "partial.tsv");
            await File.WriteAllLinesAsync(path, [GateComparison.Header, "case\t1\t1\t0", "case\t1\t1\t0"]);
            var cases = new Dictionary<string, int> { ["case"] = 1 };
            await Assert.That(() => GateComparison.Run(path, path, Rounds, 1, cases, TextWriter.Null, [])).Throws<InvalidDataException>();
        }
        finally
        {
            await DirectoryCleanup.DeleteAsync(root);
        }
    }

    /// <summary>Starts cleanup while an exclusive handle is open and releases it during the retry window.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task CleanupAfterReleaseAsync()
    {
        var root = Directory.CreateTempSubdirectory();
        Task cleanup;
        await using (var handle = File.Create(Path.Combine(root.FullName, "locked.exe")))
        {
            cleanup = DirectoryCleanup.DeleteAsync(root);
        }

        await cleanup;
        await Assert.That(Directory.Exists(root.FullName)).IsFalse();
    }

    /// <summary>Verifies the single-population estimator.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task SteadyRegressionAsync()
    {
        const decimal Regression = 1.16M;
        var result = GateComparison.TimeRatio([1, 1, 1, 1], [Regression, Regression, Regression, Regression]);
        await Assert.That(result.Ratio).IsEqualTo(Regression);
        await Assert.That(result.Split).IsFalse();
    }

    /// <summary>Opposite scheduling stalls must cancel without masking a uniform slowdown.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task OppositeStallsAsync()
    {
        const decimal Stall = 2M;
        const decimal Regression = 1.15M;
        decimal[] baseline = [1, Stall];
        var equal = GateComparison.TimeRatio(baseline, [Stall, 1]);
        var slower = GateComparison.TimeRatio(baseline, [Stall * Regression, Regression]);
        await Assert.That(equal.Ratio).IsEqualTo(1M);
        await Assert.That(slower.Ratio).IsEqualTo(Regression);
    }

    /// <summary>Broad shared drift with isolated stalls cannot establish two compact modes.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ScatteredTimesAsync()
    {
        const decimal First = 100;
        const decimal Second = 130;
        const decimal Third = 170;
        const decimal Fourth = 200;
        const decimal Stall = 1000;
        decimal[] baseline = [First, Second, Third, Fourth, Stall, Stall];
        decimal[] candidate = [First, Second, Third, Fourth, Stall * Stall, Stall * Stall];
        var result = GateComparison.TimeRatio(baseline, candidate);
        await Assert.That(result.Split).IsFalse();
        await Assert.That(result.Ratio).IsEqualTo(1M);
    }

    /// <summary>Estimates per-case classification rates for independently drawn process modes.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task SimulateAsync()
    {
        const int Trials = 10_000;
        const int Seed = 7763;
        const int Processes = 16;
        const int MaximumFalseFailures = 10;
        const int MinimumDetections = 9500;
        const int MinimumSlowDetections = 8500;
        const decimal Limit = 1.15M;
        const decimal Regression = 1.16M;
        const decimal Midpoint = 210M;
        var random = new SplitMix64(Seed);
        var falseFailures = 0;
        var detections = 0;
        var slowOnly = 0;
        for (var trial = 0; trial < Trials; trial++)
        {
            var baseline = Draw();
            var head = Draw();
            falseFailures += Fails(head);
            var both = new decimal[Processes];
            var slow = new decimal[Processes];
            for (var index = 0; index < Processes; index++)
            {
                both[index] = head[index] * Regression;
                slow[index] = head[index] > Midpoint ? both[index] : head[index];
            }

            detections += Fails(both);
            slowOnly += Fails(slow);

            int Fails(decimal[] values) => GateComparison.TimeRatio(baseline, values).Ratio >= Limit ? 1 : 0;
        }

        await Console.Out.WriteLineAsync($"Trials {Trials}, false failures {falseFailures}, detected {detections}, slow only {slowOnly}");
        await Assert.That(falseFailures).IsLessThan(MaximumFalseFailures);
        await Assert.That(detections).IsGreaterThan(MinimumDetections);
        await Assert.That(slowOnly).IsGreaterThan(MinimumSlowDetections);

        decimal[] Draw()
        {
            const int Modes = 2;
            const int JitterSteps = 201;
            const decimal Fast = 188M;
            const decimal Slow = 238M;
            const decimal Minimum = 0.99M;
            const decimal Step = 0.0001M;
            var times = new decimal[Processes];
            for (var index = 0; index < Processes; index++)
            {
                var mode = random.Next(Modes) == 0 ? Fast : Slow;
                times[index] = mode * (Minimum + (random.Next(JitterSteps) * Step));
            }

            return times;
        }
    }
}
