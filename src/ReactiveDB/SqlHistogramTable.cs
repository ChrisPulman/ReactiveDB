// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Globalization;
using System.Text.RegularExpressions;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Builds table histograms using the shared aggregate counters.</summary>
internal static class SqlHistogramTable
{
    /// <summary>Source name capture.</summary>
    private const string SourceName = "table";

    /// <summary>Minimum arguments.</summary>
    private const int MinimumArguments = 2;

    /// <summary>Maximum arguments.</summary>
    private const int MaximumArguments = 4;

    /// <summary>Width technique.</summary>
    private const string Width = "equi-width";

    /// <summary>Counter name.</summary>
    private const string Counter = "count";

    /// <summary>Bar width cap.</summary>
    private const ulong BarWidth = 80;

    /// <summary>Default boundary count.</summary>
    private const int DefaultBins = 10;

    /// <summary>Maximum boundary count.</summary>
    private const int MaximumBins = 1_000_000;

    /// <summary>Boundary output names.</summary>
    private static readonly string[] ValueNames = ["bin", Counter];

    /// <summary>Visualization output names.</summary>
    private static readonly string[] VisualNames = ["bin", Counter, "bar"];

    /// <summary>Matches complete bare or quoted identifiers.</summary>
    private static readonly Regex IdentifierPattern = new(
        @"\A(?:'(?<name>[\p{L}\p{Nd}_]+)'|(?<name>[\p{L}\p{Nd}_]+))\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Matches complete quoted technique names.</summary>
    private static readonly Regex TechniquePattern = new(
        @"\A'(?<technique>auto|sample|equi-height|equi-width|equi-width-nice)'\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Dispatches a generated source.</summary>
    /// <param name="statement">Selection.</param>
    /// <param name="bind">Scoped binder.</param>
    /// <param name="queries">Subqueries.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Source.</returns>
    internal static SqlResult Source(Match statement, Func<Match, SqlResult> bind, SqlSubqueries? queries, CancellationToken token)
    {
        if (Applies(statement))
        {
            return Bind(statement, bind, queries, token);
        }

        return queries?.Table(statement.Groups[SourceName].Value) is { } application
            ? SqlApplicationLateral.Bind(application, statement, statement, queries, token)
            : SqlSeries.Bind(statement, false, statement, token, queries);
    }

    /// <summary>Recognizes supported table sources.</summary>
    /// <param name="statement">Parsed selection.</param>
    /// <returns>Whether this source is a histogram.</returns>
    internal static bool Applies(Match statement) => statement.Groups["args"].Success
        && statement.Groups[SourceName].Value.ToUpperInvariant() is "HISTOGRAM" or "HISTOGRAM_VALUES";

    /// <summary>Binds source names using the enclosing query scope.</summary>
    /// <param name="statement">Selection.</param>
    /// <param name="bind">Scoped source resolver.</param>
    /// <param name="queries">Subqueries.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Deferred histogram projection.</returns>
    /// <exception cref="FormatException">Invalid arguments.</exception>
    internal static SqlResult Bind(Match statement, Func<Match, SqlResult> bind, SqlSubqueries? queries, CancellationToken token)
    {
        var args = SqlGrammar.Split(statement.Groups["args"].Value);
        if (args.Length is < MinimumArguments or > MaximumArguments || statement.Groups["right"].Success || statement.Groups["column"].Success || statement.Groups["ordinality"].Success)
        {
            throw new FormatException("Invalid histogram table arguments.");
        }

        var source = Identifier(args[0]);
        var column = Identifier(args[1]);
        var count = Count(args);

        var technique = Technique(args);

        var input = bind(SqlGrammar.Parse($"SELECT {column} FROM {source}"));
        return new SqlDeferred(cancellation => Resolve(input, statement, queries, count, technique, column, cancellation), token).Result;
    }

    /// <summary>Validates the requested technique.</summary>
    /// <param name="args">Arguments.</param>
    /// <returns>Technique.</returns>
    /// <exception cref="FormatException">Unknown technique.</exception>
    private static string Technique(string[] args)
    {
        if (args.Length < MaximumArguments)
        {
            return "auto";
        }

        var match = TechniquePattern.Match(args[3].Trim());
        if (!match.Success)
        {
            throw new FormatException("Invalid histogram technique.");
        }

        var technique = match.Groups["technique"].Value.ToLowerInvariant();
        return technique;
    }

    /// <summary>Validates requested bin counts.</summary>
    /// <param name="args">Arguments.</param>
    /// <returns>Count.</returns>
    /// <exception cref="FormatException">Invalid count.</exception>
    private static int Count(string[] args)
    {
        var count = args.Length > MinimumArguments && int.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : DefaultBins;
        if ((args.Length > MinimumArguments && !int.TryParse(args[2], CultureInfo.InvariantCulture, out _)) || count is <= 0 or > MaximumBins)
        {
            throw new FormatException("Invalid histogram bin count.");
        }

        return count;
    }

    /// <summary>Collects observations and binds the projected bins.</summary>
    /// <param name="input">Scoped source.</param>
    /// <param name="statement">Projection.</param>
    /// <param name="queries">Subqueries.</param>
    /// <param name="count">Bin count.</param>
    /// <param name="technique">Technique.</param>
    /// <param name="column">Observation column.</param>
    /// <param name="cancellation">Cancellation.</param>
    /// <returns>Bound projection.</returns>
    private static async ValueTask<SqlResult> Resolve(SqlResult input, Match statement, SqlSubqueries? queries, int count, string technique, string column, CancellationToken cancellation)
    {
        var data = new List<object>();
        await using var cursor = input.Rows.GetAsyncEnumerator(cancellation);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            cancellation.ThrowIfCancellationRequested();
            if (cursor.Current[column] is { } value)
            {
                data.Add(value);
            }
        }

        if (technique == "equi-height")
        {
            data.Sort(SqlComparison.Compare);
        }

        var boundaries = Boundaries(data, count, technique, cancellation);
        var state = data.Count == 0 ? null : new SqlHistogram(data[0], boundaries, Exact(data[0], technique));
        foreach (var value in data)
        {
            cancellation.ThrowIfCancellationRequested();
            state!.Add(value);
        }

        var visual = statement.Groups[SourceName].Value.Equals("histogram", StringComparison.OrdinalIgnoreCase);
        var names = visual ? VisualNames : ValueNames;
        var columns = new Dictionary<string, Func<Row, object?>>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            columns[name] = row => row[name];
        }

        var qualified = new Dictionary<string, Func<Row, object?>>(columns, StringComparer.OrdinalIgnoreCase);
        SqlProjection.Qualify(statement, columns, qualified);
        return SqlExtensions.Bind(Rows(state?.Result(), visual, cancellation).ToAsyncEnumerable(), statement, qualified, cancellation, names, queries);
    }

    /// <summary>Determines whether boundaries represent exact categories.</summary>
    /// <param name="value">First observation.</param>
    /// <param name="technique">Technique.</param>
    /// <returns>Whether to count exact categories.</returns>
    private static bool Exact(object value, string technique) => technique == "sample" || (technique == "auto" && !SqlComparison.IsNumber(value) && !SqlTemporalBins.Supports(value));

    /// <summary>Selects upper boundaries.</summary>
    /// <param name="data">Sorted observations.</param>
    /// <param name="count">Requested bins.</param>
    /// <param name="technique">Binning technique.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Boundaries.</returns>
    private static IList? Boundaries(List<object> data, int count, string technique, CancellationToken token)
    {
        IList? boundaries = null;
        if (data.Count > 0)
        {
            if (Exact(data[0], technique))
            {
                var monitor = SqlTopK.Create(count);
                foreach (var value in data)
                {
                    monitor.Add(value);
                }

                return (IList?)monitor.Result();
            }

            if (technique is Width or "equi-width-nice" || technique == "auto")
            {
                var (minimum, maximum) = Extrema(data, token);
                var generator = SqlEquiBins.Bind<object>([_ => minimum, _ => maximum, _ => count, _ => technique != Width]);
                boundaries = (IList)generator(data)!;
            }
            else
            {
                var selected = new List<object>();
                for (var index = 1; index <= Math.Min(count, data.Count); index++)
                {
                    selected.Add(data[(int)((((long)index * data.Count) - 1) / Math.Min(count, data.Count))]);
                }

                boundaries = selected;
            }
        }

        return boundaries;
    }

    /// <summary>Finds endpoints without sorting width observations.</summary>
    /// <param name="data">Nonempty observations.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Minimum and maximum values.</returns>
    private static (object Minimum, object Maximum) Extrema(List<object> data, CancellationToken token)
    {
        var minimum = data[0];
        var maximum = minimum;
        for (var index = 1; index < data.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            var value = data[index];
            if (SqlComparison.Compare(value, minimum) < 0)
            {
                minimum = value;
            }

            if (SqlComparison.Compare(value, maximum) > 0)
            {
                maximum = value;
            }
        }

        return (minimum, maximum);
    }

    /// <summary>Validates a source or column identifier.</summary>
    /// <param name="text">SQL argument.</param>
    /// <returns>Validated identifier.</returns>
    /// <exception cref="FormatException">Invalid identifier.</exception>
    private static string Identifier(string text)
    {
        var match = IdentifierPattern.Match(text.Trim());
        if (!match.Success)
        {
            throw new FormatException("Expected a histogram source or column identifier.");
        }

        var value = match.Groups["name"].Value;
        if (value.Equals("NULL", StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException("Expected a histogram source or column identifier.");
        }

        return value;
    }

    /// <summary>Streams detached boundary and counter rows.</summary>
    /// <param name="map">Aggregate result.</param>
    /// <param name="visual">Include a bar.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Rows.</returns>
    private static IEnumerable<Row> Rows(SqlMap? map, bool visual, CancellationToken token)
    {
        if (map is null)
        {
            yield break;
        }

        for (var index = 0; index < map.Count; index++)
        {
            var entry = map[index];
            token.ThrowIfCancellationRequested();
            var row = new Dictionary<string, object?> { ["bin"] = entry.Key, [Counter] = entry.Value };
            if (visual)
            {
                row["bar"] = new string('█', (int)Math.Min(BarWidth, (ulong)entry.Value!));
            }

            yield return row;
        }
    }
}
