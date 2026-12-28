// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Infers CSV column types without retaining sampled rows.</summary>
internal static partial class SqlFileCsv
{
    /// <summary>Infers declarations from accepted records at the current parser position.</summary>
    /// <param name="cursor">Parser positioned on the first record after skipped rows.</param>
    /// <param name="first">Current record, used as data when there is no header.</param>
    /// <param name="sample">Inference state for the expected columns.</param>
    /// <param name="options">CSV sampling and width policies.</param>
    /// <param name="prefix">Optional bounded prefix retained for replay.</param>
    /// <param name="token">Inference cancellation.</param>
    /// <returns>Inferred SQL declarations.</returns>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    /// <exception cref="FormatException">A record violates the configured width policy.</exception>
    private static async ValueTask<string?[]> InferStreamAsync(
        IAsyncEnumerator<string?[]> cursor,
        string?[] first,
        TypeSample sample,
        SqlFileOptions options,
        List<string?[]>? prefix,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var accepted = 0L;
        if (!options.Header)
        {
            accepted += sample.Observe(first);
        }

        while (options.SampleSize < 0 || accepted < options.SampleSize)
        {
            token.ThrowIfCancellationRequested();
            if (!await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                break;
            }

            token.ThrowIfCancellationRequested();
            prefix?.Add(cursor.Current);
            accepted += sample.Observe(cursor.Current);
        }

        return sample.Resolve();
    }

    /// <summary>Finds the columns that keep the null marker as text.</summary>
    /// <param name="names">Column names.</param>
    /// <param name="options">CSV null rules.</param>
    /// <returns>One flag for each column.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool[] Forced(string[] names, SqlFileOptions options) =>
        Array.ConvertAll(names, name => options.ForceNotNull.Contains(name, StringComparer.OrdinalIgnoreCase));

    /// <summary>Eliminates column types that a sampled record contradicts.</summary>
    /// <param name="options">CSV width and inference policies.</param>
    /// <param name="forced">Columns that keep the null marker as text.</param>
    private sealed class TypeSample(SqlFileOptions options, bool[] forced)
    {
        /// <summary>Inference state by column.</summary>
        private readonly Candidate[] _columns = CreateColumns(options, forced.Length);

        /// <summary>Normalizes and adds one accepted row.</summary>
        /// <param name="source">Unnormalized record.</param>
        /// <returns>One for an accepted row, or zero when skipped.</returns>
        internal int Observe(string?[] source)
        {
            var row = Normalize(source, _columns.Length, options);
            if (row is null)
            {
                return 0;
            }

            for (var index = 0; index < row.Length; index++)
            {
                // Padding adds missing fields, which stay null even in a column that keeps its null markers.
                var marker = forced[index] && index < source.Length ? options.NullString : null;
                if ((row[index] ?? marker) is { } text)
                {
                    _columns[index].Add(text);
                }
            }

            return 1;
        }

        /// <summary>Selects the type of every column.</summary>
        /// <returns>Inferred declarations.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal string?[] Resolve() => Array.ConvertAll(_columns, static column => column.Select());

        /// <summary>Starts each column with every configured layout.</summary>
        /// <param name="options">Configured layouts.</param>
        /// <param name="width">Number of columns.</param>
        /// <returns>Initial state.</returns>
        private static Candidate[] CreateColumns(SqlFileOptions options, int width)
        {
            var columns = new Candidate[width];
            for (var index = 0; index < width; index++)
            {
                columns[index] = new(options.DateFormat, options.TimestampFormat, options.TimestampFormat is not null);
            }

            return columns;
        }
    }

    /// <summary>Remaining types of one sampled column.</summary>
    /// <param name="dates">Configured date layout.</param>
    /// <param name="timestamps">Configured timestamp layout.</param>
    /// <param name="replacesDefault">Whether the default timestamp layouts are off.</param>
    private sealed class Candidate(SqlDateLayout? dates, SqlDateLayout? timestamps, bool replacesDefault)
    {
        /// <summary>Common type of the default formats, or null before the first value.</summary>
        private string? _type;

        /// <summary>Whether the column has an integer that a double cannot represent.</summary>
        private bool _isWide;

        /// <summary>Date layout that matches every value so far.</summary>
        private SqlDateLayout? _date = dates;

        /// <summary>Timestamp layout that matches every value so far.</summary>
        private SqlDateLayout? _timestamp = timestamps;

        /// <summary>Eliminates the types that a value contradicts.</summary>
        /// <param name="text">Field text.</param>
        internal void Add(string text)
        {
            var type = Merge(_type, Kind(text, ref _isWide));
            _type = type == Double && _isWide ? Varchar : type;
            _date = Matching(_date, text);
            _timestamp = Matching(_timestamp, text);
        }

        /// <summary>Selects the remaining type, preferring the configured layouts.</summary>
        /// <returns>SQL declaration.</returns>
        internal string Select()
        {
            if (_type is null)
            {
                return Varchar;
            }

            if (_date is not null)
            {
                return DateType;
            }

            return _timestamp?.Type ?? (_type == TimestampType && replacesDefault ? Varchar : _type);
        }

        /// <summary>Keeps a layout only while it matches.</summary>
        /// <param name="layout">Remaining layout.</param>
        /// <param name="text">Field text.</param>
        /// <returns>The layout, or null after a contradiction.</returns>
        private static SqlDateLayout? Matching(SqlDateLayout? layout, string text) => layout?.Read(text) is null ? null : layout;
    }
}
