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
    /// <param name="position">Parser and replay positions.</param>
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
        (Csv.Parser Parser, List<long> Lines) position,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var accepted = 0L;
        var retained = prefix is null ? 0 : RetainedCharacters(prefix, options.MaxBufferedCharacters);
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
            if (prefix is not null)
            {
                retained = RetainCharacters(cursor.Current, retained, options.MaxBufferedCharacters);
                prefix.Add(cursor.Current);
                position.Lines.Add(position.Parser.LastLine);
            }

            accepted += sample.Observe(cursor.Current);
        }

        return sample.Resolve();
    }

    /// <summary>Checks the decoded text in an existing replay prefix.</summary>
    /// <param name="prefix">Retained rows.</param>
    /// <param name="limit">Character budget.</param>
    /// <returns>Retained characters.</returns>
    private static long RetainedCharacters(List<string?[]> prefix, long limit)
    {
        var retained = 0L;
        foreach (var row in prefix)
        {
            retained = RetainCharacters(row, retained, limit);
        }

        return retained;
    }

    /// <summary>Charges a row before retaining its decoded field strings.</summary>
    /// <param name="row">Candidate row.</param>
    /// <param name="retained">Previously retained characters.</param>
    /// <param name="limit">Maximum characters.</param>
    /// <returns>Updated retained count.</returns>
    /// <exception cref="IOException">The decoded prefix exceeds the budget.</exception>
    private static long RetainCharacters(string?[] row, long retained, long limit)
    {
        foreach (var field in row)
        {
            var length = field?.Length ?? 0;
            if (length > limit - retained)
            {
                throw new IOException("CSV schema replay character budget exceeded.");
            }

            retained += length;
        }

        return retained;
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
    /// <param name="parser">Current record when reading a file.</param>
    private sealed class TypeSample(SqlFileOptions options, bool[] forced, Csv.Parser? parser = null)
    {
        /// <summary>Inference state by column.</summary>
        private readonly Candidate[] _columns = CreateColumns(options, forced.Length);

        /// <summary>Normalizes and adds one accepted row.</summary>
        /// <param name="source">Unnormalized record.</param>
        /// <returns>One for an accepted row, or zero when skipped.</returns>
        internal int Observe(string?[] source)
        {
            var position = parser is null ? (string.Empty, 0L, 0L) : (parser.File, parser.Completed, parser.LastLine);
            var row = Normalize(source, _columns.Length, options, position);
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
                columns[index] = new(options.DateFormat, options.TimestampFormat, options.TimestampFormat is not null, options.AutoTypeCandidates);
            }

            return columns;
        }
    }

    /// <summary>Remaining types of one sampled column.</summary>
    /// <param name="dates">Configured date layout.</param>
    /// <param name="timestamps">Configured timestamp layout.</param>
    /// <param name="replacesDefault">Whether the default timestamp layouts are off.</param>
    /// <param name="candidates">Optional restricted inference candidates.</param>
    private sealed class Candidate(SqlDateLayout? dates, SqlDateLayout? timestamps, bool replacesDefault, string[]? candidates)
    {
        /// <summary>Configured candidates still compatible with all sampled values.</summary>
        private readonly List<string>? _remaining = candidates is null ? null : [.. candidates];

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
            if (_remaining is not null)
            {
                for (var index = _remaining.Count - 1; index >= 0; index--)
                {
                    if (!Accepts(_remaining[index], text))
                    {
                        _remaining.RemoveAt(index);
                    }
                }
            }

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

            if (_remaining is not null)
            {
                return _remaining.Count == 0 ? Varchar : _remaining[0];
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

        /// <summary>Checks one configured candidate without lossy numeric conversions.</summary>
        /// <param name="type">Candidate SQL type.</param>
        /// <param name="text">Sampled field.</param>
        /// <returns>Whether the candidate can represent the field.</returns>
        private bool Accepts(string type, string text) => type switch
        {
            "BOOLEAN" => bool.TryParse(text, out _),
            Bigint => long.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out _),
            Double => TryDouble(text, out _),
            DateType => _date is null
                ? DateOnly.TryParseExact(text, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _)
                : _date.Read(text) is not null,
            "TIME" => Time(text, out _),
            TimestampType => _timestamp is null ? Timestamp(text, out _) : _timestamp.Read(text) is not null,
            _ => true,
        };
    }
}
