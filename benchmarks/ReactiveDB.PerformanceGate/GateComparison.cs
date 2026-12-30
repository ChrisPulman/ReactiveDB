// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.PerformanceGate;

/// <summary>Compares independent process medians against the agreed relative limits.</summary>
internal static class GateComparison
{
    /// <summary>The header that starts every measurement round.</summary>
    internal const string Header = "workload\toperations\telapsed_ns\tallocated_bytes";

    /// <summary>Largest allowed candidate-to-main median time ratio.</summary>
    private const decimal TimeLimit = 1.15M;

    /// <summary>Largest allowed candidate-to-main median allocation ratio.</summary>
    private const decimal AllocationLimit = 1.10M;

    /// <summary>Tokens per compare option: the name and its file.</summary>
    private const int OptionWidth = 2;

    /// <summary>Converts nanoseconds per operation to operations per second.</summary>
    private const decimal NanosecondsPerSecond = 1_000_000_000M;

    /// <summary>Selects the cases one measurement run times.</summary>
    /// <param name="expected">Batch size of every known case.</param>
    /// <param name="cases">Requested case names, or none for every case.</param>
    /// <returns>The selected case names.</returns>
    /// <exception cref="ArgumentException">A requested case is unknown.</exception>
    internal static HashSet<string> Select(IReadOnlyDictionary<string, int> expected, string[] cases)
    {
        if (cases.Length == 0)
        {
            return [.. expected.Keys];
        }

        foreach (var name in cases)
        {
            if (!expected.ContainsKey(name))
            {
                throw new ArgumentException($"Unknown performance case {name}.", nameof(cases));
            }
        }

        return [.. cases];
    }

    /// <summary>Writes the comparison table and reports whether every case stays within budget.</summary>
    /// <param name="baseline">Measurements linked against main.</param>
    /// <param name="candidate">Measurements linked against the candidate.</param>
    /// <param name="rounds">Independent process starts per revision.</param>
    /// <param name="samples">Samples per case per process.</param>
    /// <param name="expected">Batch size of every known case.</param>
    /// <param name="output">Destination for the Markdown table.</param>
    /// <param name="options">Optional <c>--failed &lt;file&gt;</c> to list failing cases and <c>--only &lt;file&gt;</c> to compare only the listed cases.</param>
    /// <returns>0 when every case passes, otherwise 1.</returns>
    /// <exception cref="ArgumentException">An option is unknown or has no file.</exception>
    internal static int Run(string baseline, string candidate, int rounds, int samples, IReadOnlyDictionary<string, int> expected, TextWriter output, string[] options)
    {
        string? failedPath = null;
        string? onlyPath = null;
        for (var index = 0; index < options.Length; index += OptionWidth)
        {
            var value = index + 1 < options.Length ? options[index + 1] : throw new ArgumentException($"Missing file for {options[index]}.", nameof(options));
            _ = options[index] switch
            {
                "--failed" => failedPath = value,
                "--only" => onlyPath = value,
                _ => throw new ArgumentException($"Unknown compare option {options[index]}.", nameof(options)),
            };
        }

        var only = onlyPath is null ? null : Select(expected, File.ReadAllLines(onlyPath));
        var cases = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (key, batch) in expected)
        {
            if (only?.Contains(key) != false)
            {
                cases.Add(key, batch);
            }
        }

        var failed = new List<string>();
        var result = Compare(Read(baseline, rounds, samples, cases), Read(candidate, rounds, samples, cases), cases, output, failed);
        if (failedPath is not null)
        {
            File.WriteAllText(failedPath, string.Join('\n', failed));
        }

        return result;
    }

    /// <summary>Compares corresponding speed modes when both revisions resolve two clusters.</summary>
    /// <param name="baseline">Main process medians in launch order.</param>
    /// <param name="candidate">Candidate process medians in launch order.</param>
    /// <returns>The larger within-mode ratio or the median of adjacent-pair ratios, and whether modes matched.</returns>
    internal static (decimal Ratio, bool Split) TimeRatio(decimal[] baseline, decimal[] candidate)
    {
        decimal[] main = [.. baseline];
        decimal[] head = [.. candidate];
        var left = SplitAtGap(main);
        var right = SplitAtGap(head);
        if (left > 0 && right > 0)
        {
            var fast = Middle(head[..right]) / Middle(main[..left]);
            var slow = Middle(head[right..]) / Middle(main[left..]);
            return (Math.Max(fast, slow), true);
        }

        // Keep adjacent starts paired when drift or broad stalls obscure the modes.
        var ratios = new decimal[baseline.Length];
        for (var index = 0; index < ratios.Length; index++)
        {
            ratios[index] = candidate[index] / baseline[index];
        }

        // Interpolate the two middle ratios on the log scale. Swapping the builds
        // must invert the result, even when alternate starts see opposite stalls.
        Array.Sort(ratios);
        var lower = ratios[(ratios.Length - 1) >> 1];
        var upper = ratios[ratios.Length >> 1];

        // Refine the floating-point estimate in decimal so an exact 1.15 stays on the boundary.
        const int PairSize = 2;
        var estimate = (decimal)Math.Sqrt((double)lower * (double)upper);
        return (lower == upper ? lower : (estimate + (lower * (upper / estimate))) / PairSize, false);
    }

    /// <summary>Writes the comparison table for the given cases and collects the failing ones.</summary>
    /// <param name="previous">Main samples by case.</param>
    /// <param name="current">Candidate samples by case.</param>
    /// <param name="expected">Cases to compare.</param>
    /// <param name="output">Destination for the Markdown table.</param>
    /// <param name="failed">Receives failing case names.</param>
    /// <returns>0 when every case passes, otherwise 1.</returns>
    private static int Compare(
        Dictionary<string, List<(decimal Ns, decimal Bytes)>> previous,
        Dictionary<string, List<(decimal Ns, decimal Bytes)>> current,
        IReadOnlyDictionary<string, int> expected,
        TextWriter output,
        List<string> failed)
    {
        output.WriteLine("| Workload / size | Main ns/op | PR ns/op | Main op/s | PR op/s | Main B/op | PR B/op | Time ratio | Result |");
        output.WriteLine("| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- |");
        var pass = true;
        foreach (var key in expected.Keys)
        {
            var (mainTime, mainBytes) = Median(previous[key]);
            var (candidateTime, candidateBytes) = Median(current[key]);
            var (ratio, split) = TimeRatio(Times(previous[key]), Times(current[key]));
            var timeRegression = ratio > TimeLimit;
            var allocationRegression = candidateBytes > mainBytes * AllocationLimit;
            var result = (timeRegression, allocationRegression) switch
            {
                (true, true) => "Time and allocation",
                (true, false) => "Time",
                (false, true) => "Allocation",
                _ => "Pass",
            };
            if (timeRegression || allocationRegression)
            {
                pass = false;
                failed.Add(key);
            }

            output.WriteLine(
                $"| {key} | {mainTime:F1} | {candidateTime:F1} | {NanosecondsPerSecond / mainTime:F1} "
                + $"| {NanosecondsPerSecond / candidateTime:F1} | {mainBytes:F1} | {candidateBytes:F1} | {ratio:F4}{(split ? " (modes)" : string.Empty)} | {result} |");
        }

        return pass ? 0 : 1;
    }

    /// <summary>Reads every round of one measurement file.</summary>
    /// <param name="path">Measurement file.</param>
    /// <param name="rounds">Expected process count.</param>
    /// <param name="samples">Samples per process and case.</param>
    /// <param name="expected">Batch size of every expected case.</param>
    /// <returns>Per-operation samples by case.</returns>
    /// <exception cref="InvalidDataException">The file is malformed or has missing or extra samples.</exception>
    private static Dictionary<string, List<(decimal Ns, decimal Bytes)>> Read(string path, int rounds, int samples, IReadOnlyDictionary<string, int> expected)
    {
        using var lines = File.ReadLines(path).GetEnumerator();
        if (!lines.MoveNext() || !string.Equals(lines.Current, Header, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Missing measurement header in {path}.");
        }

        var measurements = new Dictionary<string, List<(decimal Ns, decimal Bytes)>>(StringComparer.Ordinal);
        var processes = new Dictionary<string, List<(decimal Ns, decimal Bytes)>>(StringComparer.Ordinal);
        foreach (var key in expected.Keys)
        {
            processes.Add(key, []);
            measurements.Add(key, []);
        }

        var round = 0;
        while (lines.MoveNext())
        {
            // Each appended measurement round repeats the header.
            if (string.Equals(lines.Current, Header, StringComparison.Ordinal))
            {
                FinishRound();
                continue;
            }

            var (key, ns, bytes) = ParseSample(path, lines.Current, expected);
            measurements[key].Add((ns, bytes));
        }

        FinishRound();
        if (round != rounds)
        {
            throw new InvalidDataException($"Expected {rounds} processes in {path}; got {round}.");
        }

        return processes;

        void FinishRound()
        {
            round++;
            foreach (var (key, values) in measurements)
            {
                if (values.Count != samples)
                {
                    throw new InvalidDataException($"Expected {samples} samples for {key} in {path} round {round}; got {values.Count}.");
                }

                processes[key].Add(Median(values));
                values.Clear();
            }
        }
    }

    /// <summary>Parses one measurement line into per-operation values.</summary>
    /// <param name="path">Measurement file, for diagnostics.</param>
    /// <param name="line">Tab-separated sample.</param>
    /// <param name="expected">Batch size of every expected case.</param>
    /// <returns>The case and its per-operation time and allocation.</returns>
    /// <exception cref="InvalidDataException">The line is malformed.</exception>
    private static (string Key, decimal Ns, decimal Bytes) ParseSample(string path, string line, IReadOnlyDictionary<string, int> expected)
    {
        const int Columns = 4;
        var fields = line.Split('\t');
        if (fields.Length != Columns || !expected.TryGetValue(fields[0], out var batch)
            || !int.TryParse(fields[1], out var operations) || operations != batch
            || !long.TryParse(fields[2], out var elapsed) || elapsed <= 0
            || !long.TryParse(fields[3], out var bytes) || bytes < 0)
        {
            throw new InvalidDataException($"Invalid measurement in {path}: {line}");
        }

        return (fields[0], (decimal)elapsed / batch, (decimal)bytes / batch);
    }

    /// <summary>Computes the median time and median allocation independently.</summary>
    /// <param name="samples">Samples, reordered in place.</param>
    /// <returns>The median time and allocation per operation.</returns>
    private static (decimal Ns, decimal Bytes) Median(List<(decimal Ns, decimal Bytes)> samples)
    {
        var bytes = new decimal[samples.Count];
        for (var index = 0; index < samples.Count; index++)
        {
            bytes[index] = samples[index].Bytes;
        }

        return (Middle(Times(samples)), Middle(bytes));
    }

    /// <summary>Extracts elapsed times.</summary>
    /// <param name="samples">Samples for one workload.</param>
    /// <returns>Times per operation.</returns>
    private static decimal[] Times(List<(decimal Ns, decimal Bytes)> samples)
    {
        var values = new decimal[samples.Count];
        for (var index = 0; index < samples.Count; index++)
        {
            values[index] = samples[index].Ns;
        }

        return values;
    }

    /// <summary>Finds the largest relative gap with at least two observations on each side.</summary>
    /// <param name="values">Process times to sort.</param>
    /// <returns>The start of the slower cluster or zero for a single population.</returns>
    private static int SplitAtGap(decimal[] values)
    {
        const int MinimumCluster = 2;
        Array.Sort(values);
        const decimal Separation = 1.12M;
        var largest = Separation;
        var split = 0;
        for (var index = MinimumCluster; index <= values.Length - MinimumCluster; index++)
        {
            var gap = values[index] / values[index - 1];
            if (gap <= largest)
            {
                continue;
            }

            largest = gap;
            split = index;
        }

        // A long scheduling tail can have large gaps without representing a second mode.
        return split > 0 && Compact(values.AsSpan(0, split)) && Compact(values.AsSpan(split)) ? split : 0;

        static bool Compact(ReadOnlySpan<decimal> cluster)
        {
            const int Quartiles = 4;
            var trim = cluster.Length / Quartiles;
            return cluster[cluster.Length - 1 - trim] <= cluster[trim] * Separation;
        }
    }

    /// <summary>Computes a sample median, averaging the central pair for even counts.</summary>
    /// <param name="values">Values sorted in place.</param>
    /// <returns>The median.</returns>
    private static decimal Middle(decimal[] values)
    {
        Array.Sort(values);
        const int PairSize = 2;
        return (values[(values.Length - 1) >> 1] + values[values.Length >> 1]) / PairSize;
    }
}
