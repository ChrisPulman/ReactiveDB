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
    /// <returns>File layout and rows.</returns>
    internal static async ValueTask<SqlFileData> ReadAsync(
        Stream stream,
        SqlFileOptions options,
        CancellationToken token,
        bool schemaOnly = false,
        Action<string, CsvReject>? observer = null,
        string? path = null)
    {
        var dialect = Dialect(options);
        var scan = new Scan(options, dialect, observer, path);
        if (options.DecodedTypes is not null)
        {
            return await scan.OpenAsync(stream, false, options.DecodedTypes, token).ConfigureAwait(false);
        }

        if (schemaOnly || !NeedsReplay(options))
        {
            return await scan.OpenAsync(stream, schemaOnly, null, token).ConfigureAwait(false);
        }

        // A long sample or an arbitrary number of rejected rows must not stay in memory.
        var start = stream.Position;
        var layout = await scan.OpenAsync(stream, true, null, token).ConfigureAwait(false);
        stream.Position = start;
        return await scan.OpenAsync(stream, false, layout.Types, token).ConfigureAwait(false);
    }

    /// <summary>Checks whether schema inference needs a second pass over the granted file.</summary>
    /// <param name="options">Reader settings.</param>
    /// <returns>Whether a bounded prefix would be insufficient.</returns>
    private static bool NeedsReplay(SqlFileOptions options) =>
        options.Columns is null && !options.AllVarchar && (options.IgnoreErrors || options.SampleSize is < 0 or > SampleRows);

    /// <summary>Validates delimiter, quote and unquoted null syntax as one dialect.</summary>
    /// <param name="options">Bound file options.</param>
    /// <returns>Parser settings.</returns>
    /// <exception cref="FormatException">Conflicting CSV syntax.</exception>
    private static CsvOptions Dialect(SqlFileOptions options)
    {
        try
        {
            return new(options.Delimiter, options.Quote, options.NullString);
        }
        catch (ArgumentException error)
        {
            throw new FormatException("Invalid CSV delimiter, quote or null marker.", error);
        }
    }

    /// <summary>Owns the immutable settings for one file.</summary>
    /// <param name="options">Reader options.</param>
    /// <param name="dialect">Validated CSV syntax.</param>
    /// <param name="observer">Optional reject observer.</param>
    /// <param name="path">Root-relative file path.</param>
    private sealed class Scan(SqlFileOptions options, CsvOptions dialect, Action<string, CsvReject>? observer, string? path)
    {
        /// <summary>Opens a parser and transfers ownership only to a live row stream.</summary>
        /// <param name="stream">Caller-owned input.</param>
        /// <param name="schemaOnly">Whether to stop after discovery.</param>
        /// <param name="known">Types from a preceding discovery pass.</param>
        /// <param name="token">Statement cancellation.</param>
        /// <returns>File layout and rows.</returns>
        internal async ValueTask<SqlFileData> OpenAsync(Stream stream, bool schemaOnly, string?[]? known, CancellationToken token)
        {
            var declared = Declared(options.Columns, out var declaredNames, out var declaredTypes);
            var reader = new StreamReader(stream, Utf8, false, BufferSize, leaveOpen: true);
            var cursor = Csv.ReadAsync(reader, dialect, token).GetAsyncEnumerator(token);
            var transferred = false;
            try
            {
                if (!await FirstAsync(cursor, token).ConfigureAwait(false))
                {
                    return new(declaredNames, declaredTypes, Empty());
                }

                var first = cursor.Current;
                var names = declared is null ? Names(first, options.Header) : declaredNames;
                if (options.Header)
                {
                    CheckWidth(first, names.Length);
                }

                List<string?[]> prefix = [];
                if (!options.Header)
                {
                    prefix.Add(first);
                }

                var types = declared is null
                    ? known ?? await TypesAsync(cursor, first, names.Length, schemaOnly ? null : prefix, token).ConfigureAwait(false)
                    : declaredTypes;
                if (schemaOnly)
                {
                    return new(names, types, Empty());
                }

                transferred = true;
                return new(names, types, Rows(reader, cursor, prefix, types, declared, token));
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

        /// <summary>Resolves inferred columns or assigns text to every field.</summary>
        /// <param name="cursor">File parser.</param>
        /// <param name="first">First record after the preamble.</param>
        /// <param name="width">Number of columns.</param>
        /// <param name="prefix">Bounded replay records.</param>
        /// <param name="token">Statement cancellation.</param>
        /// <returns>Column declarations.</returns>
        private ValueTask<string?[]> TypesAsync(IAsyncEnumerator<string?[]> cursor, string?[] first, int width, List<string?[]>? prefix, CancellationToken token)
        {
            if (!options.AllVarchar)
            {
                return InferStreamAsync(cursor, first, width, options, prefix, token);
            }

            var types = new string?[width];
            Array.Fill(types, Varchar);
            return new(types);
        }

        /// <summary>Projects buffered records before continuing the live parser.</summary>
        /// <param name="reader">Text reader.</param>
        /// <param name="cursor">File parser.</param>
        /// <param name="prefix">Buffered records.</param>
        /// <param name="types">Bound column types.</param>
        /// <param name="declared">Explicit converters.</param>
        /// <param name="token">Statement and consumer cancellation.</param>
        /// <returns>Accepted records.</returns>
        private async IAsyncEnumerable<object?[]> Rows(
            StreamReader reader,
            IAsyncEnumerator<string?[]> cursor,
            List<string?[]> prefix,
            string?[] types,
            SqlColumn[]? declared,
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
                        var values = Project(source, types, declared, options, out var reject, record);
                        if (values is not null)
                        {
                            yield return values;
                        }
                        else if (observer is not null && (options.RejectsLimit == 0 || reports < options.RejectsLimit))
                        {
                            observer(path!, reject!.Value);
                            reports++;
                            token.ThrowIfCancellationRequested();
                        }
                    }
                }
            }
        }
    }
}
