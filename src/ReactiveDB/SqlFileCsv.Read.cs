// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Reads CSV files with independent discovery and execution lifetimes.</summary>
internal static partial class SqlFileCsv
{
    /// <summary>Discovers a layout and optionally supplies a single-use record sequence.</summary>
    /// <param name="stream">Caller-owned input.</param>
    /// <param name="options">Reader settings.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <param name="schemaOnly">Whether to stop after discovery.</param>
    /// <param name="observer">Optional reject observer.</param>
    /// <param name="path">Portable file name.</param>
    /// <param name="rejects">Optional recorder for the reject tables.</param>
    /// <returns>File layout and rows.</returns>
    internal static async ValueTask<SqlFileData> ReadAsync(
        Stream stream,
        SqlFileOptions options,
        CancellationToken token,
        bool schemaOnly = false,
        Action<string, CsvReject>? observer = null,
        string? path = null,
        SqlRejectQuery? rejects = null)
    {
        if (options.DecodedTypes is not null)
        {
            return await OpenAsync(false, options.DecodedTypes).ConfigureAwait(false);
        }

        if (schemaOnly || !NeedsReplay(options))
        {
            return await OpenAsync(schemaOnly, null).ConfigureAwait(false);
        }

        // A long sample or an arbitrary number of rejected rows must not stay in memory.
        var start = stream.Position;
        var layout = await OpenAsync(true, null).ConfigureAwait(false);
        stream.Position = start;
        return await OpenAsync(false, layout.Types).ConfigureAwait(false);

        async ValueTask<SqlFileData> OpenAsync(bool discover, string?[]? known)
        {
            var reader = new Utf8TextReader(stream, false);
            if (!options.AutoDetect)
            {
                return await new Scan(options, observer, path, rejects).OpenAsync(reader, discover, known, token).ConfigureAwait(false);
            }

            // The sample is replayed, so detection also works on a forward-only decoder.
            var sample = await CsvAutoReplayReader.Sample(reader, token).ConfigureAwait(false);
            var detected = Detect(sample.Text, options, token);
            return await new Scan(detected, observer, path, rejects).OpenAsync(new CsvAutoReplayReader(sample, reader), discover, known, token).ConfigureAwait(false);
        }
    }

    /// <summary>Builds the validated syntax of one reader.</summary>
    /// <param name="options">Reader settings.</param>
    /// <returns>CSV syntax.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static CsvOptions Dialect(SqlFileOptions options) =>
        CsvOptions.FromSql(options.Delimiter, options.Quote, options.NullString, options.Escape ?? options.Quote, options.Comment, options.AllowQuotedNulls, options.MaxRecordCharacters);

    /// <summary>Checks whether schema inference needs a second pass over the granted file.</summary>
    /// <param name="options">Reader settings.</param>
    /// <returns>Whether a bounded prefix would be insufficient.</returns>
    private static bool NeedsReplay(SqlFileOptions options) =>
        options.Columns is null && !options.AllVarchar && (options.IgnoreErrors || options.SampleSize is < 0 or > SampleRows);

    /// <summary>Owns the immutable settings for one file.</summary>
    /// <param name="options">Reader options.</param>
    /// <param name="observer">Optional reject observer.</param>
    /// <param name="path">Root-relative file path.</param>
    /// <param name="rejects">Optional recorder for the reject tables.</param>
    private sealed class Scan(SqlFileOptions options, Action<string, CsvReject>? observer, string? path, SqlRejectQuery? rejects)
    {
        /// <summary>Physical end lines retained alongside the bounded replay prefix.</summary>
        private readonly List<long> _lines = [];

        /// <summary>Tracks positions across arbitrary reader boundaries.</summary>
        private readonly Csv.Parser _parser = new(Dialect(options)) { File = path ?? string.Empty };

        /// <summary>Opens a parser and transfers ownership only to a live row stream.</summary>
        /// <param name="reader">Decoded text, owned by this scan.</param>
        /// <param name="schemaOnly">Whether to stop after discovery.</param>
        /// <param name="known">Types from a preceding discovery pass.</param>
        /// <param name="token">Statement cancellation.</param>
        /// <returns>File layout and rows.</returns>
        internal async ValueTask<SqlFileData> OpenAsync(TextReader reader, bool schemaOnly, string?[]? known, CancellationToken token)
        {
            var declared = Declare(out var names, out var types);
            var cursor = Csv.ParseAsync(reader, Dialect(options), token, _parser).GetAsyncEnumerator(token);
            var transferred = false;
            try
            {
                if (!await FirstAsync(cursor, token).ConfigureAwait(false))
                {
                    return new(names, types, Empty());
                }

                var first = cursor.Current;
                names = names.Length == 0 ? Names(first, options.Header) : names;
                if (options.Header)
                {
                    CheckWidth(first, names.Length, _parser);
                }

                List<string?[]> prefix = [];
                if (!options.Header)
                {
                    _ = RetainCharacters(first, 0, options.MaxBufferedCharacters);
                    prefix.Add(first);
                    _lines.Add(_parser.LastLine);
                }

                if (declared is null)
                {
                    types = known ?? await TypesAsync(cursor, first, names, schemaOnly ? null : prefix, token).ConfigureAwait(false);
                }

                if (schemaOnly)
                {
                    return new(names, types, Empty());
                }

                var fields = Fields(names, types, declared, options);
                transferred = true;
                return new(names, types, Rows(reader, cursor, prefix, fields, Record(names, types), token));
            }
            finally
            {
                if (!transferred)
                {
                    await cursor.DisposeAsync().ConfigureAwait(false);
                    reader.Dispose();
                }
            }
        }

        /// <summary>Starts recording the rejects of this file when the query stores them.</summary>
        /// <param name="names">Column names.</param>
        /// <param name="types">Column types.</param>
        /// <returns>Recorder, or null.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private SqlRejectScan? Record(string[] names, string?[] types) => rejects?.Begin(path!, options, names, types);

        /// <summary>Resolves the columns that are known before a record is read.</summary>
        /// <param name="names">Declared names, or empty when the file supplies them.</param>
        /// <param name="types">Declared types, or text for names without a type.</param>
        /// <returns>Explicit converters, or null when types are inferred.</returns>
        private SqlColumn[]? Declare(out string[] names, out string?[] types)
        {
            var declared = Declared(options.Columns, out names, out types);
            if (options.Names is { } supplied)
            {
                names = supplied;
                types = TextTypes(names);
            }

            return declared;
        }

        /// <summary>Assigns text to every column without a declared type.</summary>
        /// <param name="names">Column names.</param>
        /// <returns>Column types.</returns>
        private string?[] TextTypes(string[] names)
        {
            var types = new string?[names.Length];
            Array.Fill(types, Varchar);
            return Override(names, types);
        }

        /// <summary>Replaces the types of selected columns.</summary>
        /// <param name="names">Column names.</param>
        /// <param name="types">Inferred types, updated in place.</param>
        /// <returns>The updated types.</returns>
        private string?[] Override(string[] names, string?[] types)
        {
            if (options.Types is { } overrides)
            {
                for (var index = 0; index < names.Length; index++)
                {
                    types[index] = overrides.TryGetValue(names[index], out var column) ? column.TypeName : types[index];
                }
            }

            return types;
        }

        /// <summary>Consumes the preamble and advances to the header or initial data row.</summary>
        /// <param name="cursor">File parser.</param>
        /// <param name="token">Cancellation signal.</param>
        /// <returns>Whether a record remains.</returns>
        private async ValueTask<bool> FirstAsync(IAsyncEnumerator<string?[]> cursor, CancellationToken token)
        {
            for (var index = 0; index < options.Skip; index++)
            {
                token.ThrowIfCancellationRequested();
                if (!await cursor.MoveNextAsync().ConfigureAwait(false))
                {
                    return false;
                }
            }

            return await cursor.MoveNextAsync().ConfigureAwait(false);
        }

        /// <summary>Resolves inferred columns or assigns text to every field, then applies declared types.</summary>
        /// <param name="cursor">File parser.</param>
        /// <param name="first">First record after the preamble.</param>
        /// <param name="names">Column names.</param>
        /// <param name="prefix">Bounded replay records.</param>
        /// <param name="token">Statement cancellation.</param>
        /// <returns>Column declarations.</returns>
        private async ValueTask<string?[]> TypesAsync(IAsyncEnumerator<string?[]> cursor, string?[] first, string[] names, List<string?[]>? prefix, CancellationToken token)
        {
            if (options.AllVarchar)
            {
                return TextTypes(names);
            }

            var sample = new TypeSample(options, Forced(names, options), _parser);
            return Override(names, await InferStreamAsync(cursor, first, sample, options, prefix, (_parser, _lines), token).ConfigureAwait(false));
        }

        /// <summary>Looks up the physical line for a replayed or live record.</summary>
        /// <param name="index">One-based data index.</param>
        /// <returns>Physical line.</returns>
        private long Line(long index) => index <= _lines.Count ? _lines[(int)index - 1] : _parser.LastLine;

        /// <summary>Reports a skipped row without retaining field contents.</summary>
        /// <param name="reject">Rejected field.</param>
        /// <param name="line">Physical line.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void Report(CsvReject reject, long line) => options.Rejected?.Invoke(FileDiagnostic.CsvError(_parser.File, reject, line));

        /// <summary>Projects buffered records before continuing the live parser.</summary>
        /// <param name="reader">Text reader.</param>
        /// <param name="cursor">File parser.</param>
        /// <param name="prefix">Buffered records.</param>
        /// <param name="fields">Bound column conversions.</param>
        /// <param name="stored">Optional recorder for this file.</param>
        /// <param name="token">Statement and consumer cancellation.</param>
        /// <returns>Accepted records.</returns>
        private async IAsyncEnumerable<object?[]> Rows(
            TextReader reader,
            IAsyncEnumerator<string?[]> cursor,
            List<string?[]> prefix,
            Field[] fields,
            SqlRejectScan? stored,
            [EnumeratorCancellation] CancellationToken token)
        {
            using (reader)
            {
                await using (cursor.ConfigureAwait(false))
                {
                    var index = 0L;
                    var reports = 0L;
                    var record = (long)options.Skip + (options.Header ? 1 : 0);
                    while (index < prefix.Count || await cursor.MoveNextAsync().ConfigureAwait(false))
                    {
                        token.ThrowIfCancellationRequested();
                        var source = index < prefix.Count ? prefix[(int)index] : cursor.Current;
                        index++;
                        record++;
                        var line = Line(index);
                        var values = Project(source, fields, options, out var reject, record, _parser.File, line);
                        if (values is not null)
                        {
                            yield return values;
                            continue;
                        }

                        var isReported = options.RejectsLimit == 0 || reports < options.RejectsLimit;
                        stored?.Add(reject!.Value, isReported, line);
                        if (!isReported)
                        {
                            continue;
                        }

                        observer?.Invoke(path!, reject!.Value);
                        Report(reject!.Value, line);
                        reports++;
                        token.ThrowIfCancellationRequested();
                    }
                }
            }
        }
    }
}
