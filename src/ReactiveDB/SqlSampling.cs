// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Binds relation and query sampling before filtering and grouping.</summary>
internal static class SqlSampling
{
    /// <summary>Bounds TABLESAMPLE before join keys or a separate USING SAMPLE clause.</summary>
    internal const string Relation = @"(?:[\d.]+(?:\s*(?:ROWS|PERCENT|%))?(?:\s*\([\w,\s]+\))?|\w*\s*\([\w.%\s]+\)(?:\s*REPEATABLE\s*\(\s*\d+\s*\))?)";

    /// <summary>Percentage denominator.</summary>
    private const int Hundred = 100;

    /// <summary>Sample size and optional unit shared by the two SQL spellings.</summary>
    private const string Size = @"(?<size>\d+(?:\.\d+)?)(?:\s*(?<unit>%|PERCENT|ROWS))?";

    /// <summary>Parses either a count with properties or a method with optional repeatability.</summary>
    private static readonly Regex Syntax = new(
        @"\A\s*(?:" + Size + @"(?:\s*\(\s*(?<method>\w+)(?:\s*,\s*(?<seed>\d+))?\s*\))?"
        + @"|(?<method>[a-z]+)?\s*\(\s*" + Size + @"\s*\)(?:\s*REPEATABLE\s*\(\s*(?<seed>\d+)\s*\))?)\s*\z",
        RegexOptions.NonBacktracking | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <summary>Collects a bounded sample for row sampling and typed quantiles.</summary>
    /// <typeparam name="T">Observation type.</typeparam>
    /// <param name="source">Rows to sample.</param>
    /// <param name="count">Maximum retained rows.</param>
    /// <param name="seed">Optional seed.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Uniform sample without replacement.</returns>
    internal static async ValueTask<List<T>> CollectAsync<T>(IAsyncEnumerable<T> source, int count, long? seed, CancellationToken token)
    {
        var random = new SqlSampleRandom(seed);
        var rows = new List<T>();
        long seen = 0;
        await using var cursor = source.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            seen++;
            if (rows.Count < count)
            {
                rows.Add(cursor.Current);
            }
            else
            {
                random.Replace(rows, cursor.Current, seen);
            }
        }

        return rows;
    }

    /// <summary>Tests whether a scan must precede predicate-based lookup.</summary>
    /// <param name="statement">Bound SELECT.</param>
    /// <returns>Whether sampling limits the scan.</returns>
    internal static bool Requested(Match statement) => statement.Groups["sample"].Success || statement.Groups["leftSample"].Success;

    /// <summary>Samples a single source or the combined output of a join.</summary>
    /// <typeparam name="T">Source row.</typeparam>
    /// <param name="source">Unfiltered input.</param>
    /// <param name="statement">Parsed statement.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Selected rows.</returns>
    internal static IAsyncEnumerable<T> Scan<T>(IAsyncEnumerable<T> source, Match statement, CancellationToken token)
    {
        if (!statement.Groups["right"].Success)
        {
            source = Apply(source, statement.Groups["leftSample"], token);
        }

        return Apply(source, statement.Groups["sample"], token);
    }

    /// <summary>Binds a sampling specification without reading input rows.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="source">Unfiltered rows.</param>
    /// <param name="clause">Sample text.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Sampled sequence.</returns>
    /// <exception cref="FormatException">Invalid sample size, method or seed.</exception>
    internal static IAsyncEnumerable<T> Apply<T>(IAsyncEnumerable<T> source, Group clause, CancellationToken token)
    {
        if (!clause.Success)
        {
            return source;
        }

        var match = Syntax.Match(clause.Value);
        if (!match.Success)
        {
            throw new FormatException("Invalid sample specification.");
        }

        var seed = match.Groups["seed"];
        long? repeat = seed.Success ? ReadSeed(seed) : null;
        var method = match.Groups["method"].Value.ToUpperInvariant();
        var unit = match.Groups["unit"].Value;
        var size = match.Groups["size"];
        if (unit.Length != 0 && !unit.Equals("ROWS", StringComparison.OrdinalIgnoreCase))
        {
            return Percentage(source, method, size, repeat, token);
        }

        if (method is not ("" or "RESERVOIR"))
        {
            throw new FormatException("A row count requires reservoir sampling.");
        }

        var count = Nonnegative(size);
        return count == 0 ? AsyncEnumerable.Empty<T>() : Reservoir(source, count, repeat, token);
    }

    /// <summary>Reads a nonnegative repeatability seed.</summary>
    /// <param name="group">Seed token.</param>
    /// <returns>Validated seed.</returns>
    /// <exception cref="FormatException">Invalid seed.</exception>
    private static long ReadSeed(Group group) =>
        long.TryParse(group.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var seed)
            ? seed
            : throw new FormatException("Sample seeds require nonnegative 64-bit integers.");

    /// <summary>Reads an unsigned count supported by the runtime.</summary>
    /// <param name="group">Numeric token.</param>
    /// <returns>Validated number.</returns>
    /// <exception cref="FormatException">Invalid number or overflow.</exception>
    private static int Nonnegative(Group group) =>
        int.TryParse(group.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : throw new FormatException("Sample counts require nonnegative 32-bit integers.");

    /// <summary>Checks probability bounds and dispatches percentage methods.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="source">Rows to sample.</param>
    /// <param name="method">Sampling method.</param>
    /// <param name="size">Percentage token.</param>
    /// <param name="seed">Repeatability seed.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Sampled stream.</returns>
    /// <exception cref="FormatException">Unknown method or percentage outside the valid range.</exception>
    private static IAsyncEnumerable<T> Percentage<T>(IAsyncEnumerable<T> source, string method, Group size, long? seed, CancellationToken token)
    {
        const int chunk = 2048;
        if (!decimal.TryParse(size.ValueSpan, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var percent) || percent > Hundred)
        {
            throw new FormatException("Sample percentage must be between zero and 100.");
        }

        var block = method switch
        {
            "" or "SYSTEM" => chunk,
            "BERNOULLI" => 1,
            "RESERVOIR" => 0,
            _ => throw new FormatException("Unknown sampling method."),
        };
        return percent switch
        {
            0 => AsyncEnumerable.Empty<T>(),
            Hundred => source,
            _ when block == 0 => Fraction(source, percent, seed, token),
            _ => Stream(source, (double)percent / Hundred, block, seed, token),
        };
    }

    /// <summary>Streams independent row or block decisions with constant state.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="source">Rows to sample.</param>
    /// <param name="probability">Inclusion probability.</param>
    /// <param name="block">Number of rows per draw.</param>
    /// <param name="seed">Optional seed.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Sampled rows.</returns>
    private static async IAsyncEnumerable<T> Stream<T>(IAsyncEnumerable<T> source, double probability, int block, long? seed, [EnumeratorCancellation] CancellationToken token = default)
    {
        var random = new SqlSampleRandom(seed);
        var remaining = 0;
        var keep = false;
        await foreach (var item in source.WithCancellation(token).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            if (remaining == 0)
            {
                keep = random.NextDouble() < probability;
                remaining = block;
            }

            remaining--;
            if (keep)
            {
                yield return item;
            }
        }
    }

    /// <summary>Selects a uniform fixed-size subset without preallocating the requested capacity.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="source">Rows to sample.</param>
    /// <param name="count">Maximum selected rows.</param>
    /// <param name="seed">Optional seed.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Reservoir contents.</returns>
    private static async IAsyncEnumerable<T> Reservoir<T>(IAsyncEnumerable<T> source, int count, long? seed, [EnumeratorCancellation] CancellationToken token = default)
    {
        var rows = await CollectAsync(source, count, seed, token).ConfigureAwait(false);
        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            yield return row;
        }
    }

    /// <summary>Draws an exact fraction without replacement after obtaining the cardinality.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="source">Rows to sample.</param>
    /// <param name="percent">Requested percentage.</param>
    /// <param name="seed">Optional seed.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Uniform sample without replacement.</returns>
    private static async IAsyncEnumerable<T> Fraction<T>(IAsyncEnumerable<T> source, decimal percent, long? seed, [EnumeratorCancellation] CancellationToken token = default)
    {
        var rows = await source.ToListAsync(token).ConfigureAwait(false);
        var count = (int)decimal.Round(rows.Count * percent / Hundred, MidpointRounding.AwayFromZero);
        var random = new SqlSampleRandom(seed);
        for (var index = 0; index < count; index++)
        {
            token.ThrowIfCancellationRequested();
            var pick = index + (int)random.Below(rows.Count - index);
            var selected = rows[pick];
            rows[pick] = rows[index];
            yield return selected;
        }
    }
}
