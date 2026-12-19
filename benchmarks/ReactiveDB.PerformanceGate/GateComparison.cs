// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.PerformanceGate;

/// <summary>Compares pooled main and candidate measurements against the agreed relative limits.</summary>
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
    /// <param name="count">Samples expected per case across all rounds.</param>
    /// <param name="expected">Batch size of every known case.</param>
    /// <param name="output">Destination for the Markdown table.</param>
    /// <param name="options">Optional <c>--failed &lt;file&gt;</c> to list failing cases and <c>--only &lt;file&gt;</c> to compare only the listed cases.</param>
    /// <returns>0 when every case passes, otherwise 1.</returns>
    /// <exception cref="ArgumentException">An option is unknown or has no file.</exception>
    internal static int Run(string baseline, string candidate, int count, IReadOnlyDictionary<string, int> expected, TextWriter output, string[] options)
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
        var result = Compare(Read(baseline, count, cases), Read(candidate, count, cases), cases, output, failed);
        if (failedPath is not null)
        {
            File.WriteAllText(failedPath, string.Join('\n', failed));
        }

        return result;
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
        output.WriteLine("| Workload / size | Main ns/op | PR ns/op | Main op/s | PR op/s | Main B/op | PR B/op | Result |");
        output.WriteLine("| --- | ---: | ---: | ---: | ---: | ---: | ---: | --- |");
        var pass = true;
        foreach (var key in expected.Keys)
        {
            var (mainTime, mainBytes) = Median(previous[key]);
            var (candidateTime, candidateBytes) = Median(current[key]);
            var timeRegression = candidateTime > mainTime * TimeLimit;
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
                + $"| {NanosecondsPerSecond / candidateTime:F1} | {mainBytes:F1} | {candidateBytes:F1} | {result} |");
        }

        return pass ? 0 : 1;
    }

    /// <summary>Reads every round of one measurement file.</summary>
    /// <param name="path">Measurement file.</param>
    /// <param name="count">Samples expected per case.</param>
    /// <param name="expected">Batch size of every expected case.</param>
    /// <returns>Per-operation samples by case.</returns>
    /// <exception cref="InvalidDataException">The file is malformed or has missing or extra samples.</exception>
    private static Dictionary<string, List<(decimal Ns, decimal Bytes)>> Read(string path, int count, IReadOnlyDictionary<string, int> expected)
    {
        using var lines = File.ReadLines(path).GetEnumerator();
        if (!lines.MoveNext() || !string.Equals(lines.Current, Header, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Missing measurement header in {path}.");
        }

        var measurements = new Dictionary<string, List<(decimal Ns, decimal Bytes)>>(StringComparer.Ordinal);
        foreach (var key in expected.Keys)
        {
            measurements.Add(key, []);
        }

        while (lines.MoveNext())
        {
            // Each appended measurement round repeats the header.
            if (string.Equals(lines.Current, Header, StringComparison.Ordinal))
            {
                continue;
            }

            var (key, ns, bytes) = ParseSample(path, lines.Current, expected);
            measurements[key].Add((ns, bytes));
        }

        foreach (var (key, values) in measurements)
        {
            if (values.Count != count)
            {
                throw new InvalidDataException($"Expected {count} samples for {key} in {path}; got {values.Count}.");
            }
        }

        return measurements;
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
        var middle = samples.Count >> 1;
        samples.Sort(static (left, right) => left.Ns.CompareTo(right.Ns));
        var elapsed = samples[middle].Ns;
        samples.Sort(static (left, right) => left.Bytes.CompareTo(right.Bytes));
        return (elapsed, samples[middle].Bytes);
    }
}
