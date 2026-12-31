// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Collections.ObjectModel;
using System.Text;

namespace ReactiveDB;

/// <summary>Exposes the rooted CSV detector without consuming query rows.</summary>
internal static partial class SqlFileCsv
{
    /// <summary>Inference settings replaced by the discovered schema and dialect.</summary>
    private static readonly FrozenSet<string> SniffReplacedOptions = FrozenSet.ToFrozenSet(
        ["HEADER", "DELIM", "DELIMITER", "SEP", "QUOTE", "ESCAPE", "AUTO_DETECT", "COLUMNS", "NAMES", "TYPES", "ALL_VARCHAR", "AUTO_TYPE_CANDIDATES"],
        StringComparer.Ordinal);

    /// <summary>Discovers the same layout as a rooted CSV reader.</summary>
    /// <param name="stream">Caller-owned UTF-8 input.</param>
    /// <param name="arguments">Validated SQL reader arguments.</param>
    /// <param name="token">Sampling cancellation.</param>
    /// <returns>Frozen dialect and schema.</returns>
    internal static async ValueTask<CsvSniffResult> SniffAsync(Stream stream, string arguments, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var options = SqlFileOptions.Parse(arguments);
        if (!HasDetectionOption(arguments))
        {
            options = options with { AutoDetect = true };
        }

        var reader = new Utf8TextReader(stream, false);
        using (reader)
        {
            var sample = await CsvAutoReplayReader.Sample(reader, token).ConfigureAwait(false);
            var detected = options.AutoDetect ? Detect(sample.Text, options, token) : options;
            using var replay = new CsvAutoReplayReader(sample, reader);
            var layout = await new Scan(detected, null, null, null).OpenAsync(replay, true, null, token).ConfigureAwait(false);
            var columns = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < layout.Names.Length; index++)
            {
                columns.Add(layout.Names[index], layout.Types[index]!);
            }

            return new(
                detected.Delimiter,
                detected.Quote,
                detected.Escape ?? detected.Quote,
                detected.Header,
                new ReadOnlyDictionary<string, string>(columns),
                Invocation(arguments, detected, columns));
        }
    }

    /// <summary>Checks whether a caller explicitly selected the detection policy.</summary>
    /// <param name="arguments">Validated SQL arguments.</param>
    /// <returns>Whether auto_detect is present.</returns>
    private static bool HasDetectionOption(string arguments)
    {
        foreach (var part in SqlGrammar.Split(arguments).AsSpan(1))
        {
            if (part[..part.IndexOf('=')].Trim().TrimEnd(':').Equals("auto_detect", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Fixes inferred settings while retaining explicitly supplied non-inference policies.</summary>
    /// <param name="arguments">Original arguments.</param>
    /// <param name="options">Selected settings.</param>
    /// <param name="columns">Discovered schema.</param>
    /// <returns>Reproducible reader invocation.</returns>
    private static string Invocation(string arguments, SqlFileOptions options, Dictionary<string, string> columns)
    {
        var parts = SqlGrammar.Split(arguments);
        var sql = new StringBuilder("read_csv(").Append(parts[0]);
        foreach (var part in parts.AsSpan(1))
        {
            var key = part[..part.IndexOf('=')].Trim().TrimEnd(':').ToUpperInvariant();
            if (!SniffReplacedOptions.Contains(key))
            {
                _ = sql.Append(", ").Append(part);
            }
        }

        _ = sql.Append(", auto_detect=false, header=").Append(options.Header ? "true" : "false")
            .Append(", delim=").Append(LiteralText(options.Delimiter.ToString()))
            .Append(", quote=").Append(LiteralText(options.Quote.ToString()))
            .Append(", escape=").Append(LiteralText((options.Escape ?? options.Quote).ToString()));
        if (columns.Count != 0)
        {
            _ = sql.Append(", columns={");
            var separator = string.Empty;
            foreach (var (name, type) in columns)
            {
                _ = sql.Append(separator).Append(LiteralText(name)).Append(':').Append(LiteralText(type));
                separator = ", ";
            }

            _ = sql.Append('}');
        }

        return sql.Append(')').ToString();
    }

    /// <summary>Quotes one SQL string literal without interpreting its contents.</summary>
    /// <param name="text">Literal value.</param>
    /// <returns>Escaped SQL literal.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string LiteralText(string text) => $"'{text.Replace("'", "''", StringComparison.Ordinal)}'";
}
