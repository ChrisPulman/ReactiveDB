// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB.UI.Data.Files;

/// <summary>Runs queries that read files in one directory.</summary>
internal static class FileQuery
{
    /// <summary>Option with the number of objects that decide the columns.</summary>
    internal const string SampleOption = "sample_size";

    /// <summary>Text functions whose options are detected when the query leaves them out.</summary>
    private const string DetectingFunction = "read_csv_auto";

    /// <summary>Size of a file up to which all of its objects decide the columns. Reading it twice takes no noticeable time.</summary>
    private const long SmallJson = 8L * 1024 * 1024;

    /// <summary>Usual ratio between JSON and its compressed form.</summary>
    private const int JsonRatio = 8;

    /// <summary>Objects that decide the columns of larger files.</summary>
    private const int LargeSample = 10_000;

    /// <summary>Runs a query. The delimiter and header of text files are detected unless the query names them.</summary>
    /// <param name="snapshot">Database state whose tables the query can join.</param>
    /// <param name="sql">One query.</param>
    /// <param name="folder">Directory that holds the files.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Rows.</returns>
    /// <exception cref="FormatException">A text file does not have the expected fields.</exception>
    internal static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> RunAsync(
        DatabaseSnapshot snapshot,
        string sql,
        string folder,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var calls = FileCall.Find(sql);
        var (isFast, direct) = calls is [{ IsSingle: true } call] ? await ParquetQuery.TryStartAsync(sql, call, folder, cancellationToken).ConfigureAwait(false) : default;
        await using var owned = direct;
        for (var isValid = direct is not null; isValid; isValid = await direct!.MoveNextAsync().ConfigureAwait(false))
        {
            yield return direct!.Current;
        }

        if (isFast)
        {
            yield break;
        }

        var complete = await CompleteAsync(snapshot, sql, calls, folder, cancellationToken).ConfigureAwait(false);
        await using var rows = snapshot.QueryFilesSqlAsync(complete, folder, cancellationToken).GetAsyncEnumerator(cancellationToken);
        var readsText = calls.Exists(static item => item.Function.Contains("csv", StringComparison.OrdinalIgnoreCase));
        var compressed = calls.Find(IsCompressed) is { } first ? await FileAsync(snapshot, first, folder, cancellationToken).ConfigureAwait(false) : null;
        while (await MoveAsync(rows, readsText, compressed).ConfigureAwait(false))
        {
            yield return rows.Current;
        }
    }

    /// <summary>Adds the detected options of text files to a query.</summary>
    /// <param name="snapshot">Database state used to resolve patterns.</param>
    /// <param name="sql">One query.</param>
    /// <param name="calls">Its file functions.</param>
    /// <param name="folder">Directory that holds the files.</param>
    /// <param name="cancellationToken">Stops reading the files.</param>
    /// <returns>The complete query.</returns>
    /// <exception cref="NotSupportedException">A file has an encoding or compression that queries cannot read.</exception>
    internal static async ValueTask<string> CompleteAsync(DatabaseSnapshot snapshot, string sql, List<FileCall> calls, string folder, CancellationToken cancellationToken)
    {
        var output = new StringBuilder(sql);
        for (var index = calls.Count - 1; index >= 0; index--)
        {
            var call = calls[index];
            var isDetecting = call is { Path: not null } && call.Function.Equals(DetectingFunction, StringComparison.OrdinalIgnoreCase);
            var file = isDetecting || IsCompressed(call) || IsSampled(call) ? await FileAsync(snapshot, call, folder, cancellationToken).ConfigureAwait(false) : null;
            if (file is null)
            {
                continue;
            }

            _ = output.Insert(call.End, Limits(call, file));
            if (isDetecting)
            {
                _ = output.Insert(call.End, Missing(call, await DetectAsync(call, file, cancellationToken).ConfigureAwait(false)));
            }
        }

        return output.ToString();
    }

    /// <summary>Writes the limits that a call does not name.</summary>
    /// <param name="call">File function.</param>
    /// <param name="file">Full path of its first file.</param>
    /// <returns>Options with a comma in front of each, or an empty string.</returns>
    private static string Limits(FileCall call, string file)
    {
        var decoded = IsCompressed(call) && !call.Options.Contains("max_decoded_bytes")
            ? string.Create(CultureInfo.InvariantCulture, $", max_decoded_bytes = {FileLimits.DecodedBytes(file)}")
            : string.Empty;
        return IsSampled(call) ? string.Create(CultureInfo.InvariantCulture, $"{decoded}, {SampleOption} = {Sample(call, file)}") : decoded;
    }

    /// <summary>Reports whether a call finds the columns of JSON objects itself. The engine looks at few objects unless the query tells the number.</summary>
    /// <param name="call">File function.</param>
    /// <returns>Whether the number is missing.</returns>
    private static bool IsSampled(FileCall call) => call.Path is not null
        && call.Function.Contains("json", StringComparison.OrdinalIgnoreCase)
        && !call.Function.EndsWith("_objects", StringComparison.OrdinalIgnoreCase)
        && !call.Options.Contains(SampleOption);

    /// <summary>Selects how many objects decide the columns, so that a member of a late object is found without a noticeable delay.</summary>
    /// <param name="call">JSON function.</param>
    /// <param name="file">Full path of its first file.</param>
    /// <returns>Number of objects of each file, or minus one for all of them.</returns>
    private static int Sample(FileCall call, string file) =>
        !call.IsPattern && new FileInfo(file).Length <= (IsCompressed(call) ? SmallJson / JsonRatio : SmallJson) ? -1 : LargeSample;

    /// <summary>Reports whether a call reads compressed text or JSON.</summary>
    /// <param name="call">File function.</param>
    /// <returns>Whether the size of the decompressed data has a limit.</returns>
    private static bool IsCompressed(FileCall call) => call.Path is { } path && FileCompression.Method(path) is not null
        && (call.Function.Contains("csv", StringComparison.OrdinalIgnoreCase) || call.Function.Contains("json", StringComparison.OrdinalIgnoreCase));

    /// <summary>Detects the options of a text file.</summary>
    /// <param name="call">Text function.</param>
    /// <param name="file">Full path of its first file.</param>
    /// <param name="cancellationToken">Stops reading the file.</param>
    /// <returns>The options.</returns>
    /// <exception cref="NotSupportedException">The file has an encoding or compression that queries cannot read.</exception>
    private static async ValueTask<TextOptions> DetectAsync(FileCall call, string file, CancellationToken cancellationToken)
    {
        var options = FileCompression.IsReadInPlace(file) ? (await TextSniffer.DetectAsync(file, cancellationToken).ConfigureAwait(false)).Options : null;
        if (options is { Encoding: TextEncoding.Utf8 })
        {
            return options;
        }

        var reason = options is null ? "is compressed in a way that" : "is not UTF-8 text, so";
        throw new NotSupportedException($"'{call.Path}' {reason} a query cannot read it directly. Open the file as a source of its own instead.");
    }

    /// <summary>Writes the detected options that a call leaves out.</summary>
    /// <param name="call">Text function.</param>
    /// <param name="options">Detected options.</param>
    /// <returns>Further arguments.</returns>
    private static string Missing(FileCall call, TextOptions options)
    {
        var hasDelimiter = call.Options.Contains("delim") || call.Options.Contains("sep") || call.Options.Contains("delimiter");
        var hasHeader = call.Options.Contains("header") || call.Options.Contains("skip") || call.Options.Contains("columns");
        var missing = options with { Delimiter = hasDelimiter ? ',' : options.Delimiter, HasHeader = hasHeader || options.HasHeader };
        return missing.Arguments(TextOptions.Default);
    }

    /// <summary>Finds the first file that a call reads.</summary>
    /// <param name="snapshot">Database state that runs the search.</param>
    /// <param name="call">File function.</param>
    /// <param name="folder">Directory that holds the files.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Its full path, or null when the query itself must report what is wrong.</returns>
    private static async ValueTask<string?> FileAsync(DatabaseSnapshot snapshot, FileCall call, string folder, CancellationToken cancellationToken)
    {
        var path = call.Path;
        if (call.IsPattern)
        {
            path = null;
            try
            {
                var sql = $"SELECT file FROM glob({SqlName.Literal(call.Path!)}) LIMIT 1";
                await foreach (var row in snapshot.QueryFilesSqlAsync(sql, folder, cancellationToken).ConfigureAwait(false))
                {
                    path = row["file"] as string;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException)
            {
                return null;
            }
        }

        return path is null ? null : Local(path, folder);
    }

    /// <summary>Resolves a file inside a directory.</summary>
    /// <param name="path">Path in a query.</param>
    /// <param name="folder">Directory that holds the files.</param>
    /// <returns>The full path, or null when it is missing or outside the directory.</returns>
    private static string? Local(string path, string folder)
    {
        try
        {
            var full = new TableFiles(folder, string.Empty).Resolve(path);
            return File.Exists(full) ? full : null;
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Reads the next row and explains errors in text files.</summary>
    /// <param name="rows">Query.</param>
    /// <param name="readsText">Whether a text file is read.</param>
    /// <param name="compressed">Full path of a compressed file, or null.</param>
    /// <returns>Whether a row was read.</returns>
    /// <exception cref="FormatException">A text file does not have the expected fields.</exception>
    private static async ValueTask<bool> MoveAsync(IAsyncEnumerator<IReadOnlyDictionary<string, object?>> rows, bool readsText, string? compressed)
    {
        try
        {
            return compressed is null ? await rows.MoveNextAsync().ConfigureAwait(false) : await FileLimits.MoveAsync(rows, compressed).ConfigureAwait(false);
        }
        catch (Exception error) when (readsText && error is FormatException or DecoderFallbackException)
        {
            throw Explain(error);
        }
    }

    /// <summary>Tells what to change when a text file cannot be read.</summary>
    /// <param name="error">Reported error.</param>
    /// <returns>The explained error.</returns>
    private static FormatException Explain(Exception error) => new(
        error is DecoderFallbackException
            ? "The file is not UTF-8 text. Open it as a source of its own and choose its encoding."
            : $"{error.Message} If a text file is the cause, check its delimiter, quote and header, or add ignore_errors = true to leave out lines that do not fit.",
        error);
}
