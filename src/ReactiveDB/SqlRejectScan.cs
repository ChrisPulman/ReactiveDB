// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes one execution pass over a CSV file and records its rejects.</summary>
/// <param name="store">Session store that guards the counters.</param>
/// <param name="queryId">Identifier of the file query.</param>
/// <param name="scanId">Identifier of this pass.</param>
/// <param name="file">Root-relative file name.</param>
/// <param name="options">Reader settings after detection.</param>
/// <param name="names">Column names.</param>
/// <param name="types">Column types.</param>
internal sealed class SqlRejectScan(SqlRejectStore store, long queryId, long scanId, string file, SqlFileOptions options, string[] names, string?[] types)
{
    /// <summary>Gets the query that owns this scan.</summary>
    internal long QueryId => queryId;

    /// <summary>Gets the identifier of this pass.</summary>
    internal long ScanId => scanId;

    /// <summary>Gets the number of characters that the description retains.</summary>
    internal long Characters { get; } = Measure(file, options, names, types);

    /// <summary>Gets or sets the number of stored rejects. The store guards it.</summary>
    internal int Stored { get; set; }

    /// <summary>Gets or sets the number of rejected records. The store guards it.</summary>
    internal long Rejected { get; set; }

    /// <summary>Gets or sets whether this scan converts JSON rows.</summary>
    internal bool IsJson { get; set; }

    /// <summary>Maps a reason to its stable code.</summary>
    /// <param name="reason">Reject reason.</param>
    /// <returns>Culture-independent code.</returns>
    internal static string Code(CsvRejectReason reason) => reason switch
    {
        CsvRejectReason.TooFewFields => "CSV_TOO_FEW_FIELDS",
        CsvRejectReason.TooManyFields => "CSV_TOO_MANY_FIELDS",
        _ => "CSV_CONVERSION",
    };

    /// <summary>Counts a rejected record and stores it when the limit of the reader allows it.</summary>
    /// <param name="reject">Position and reason.</param>
    /// <param name="retain">Whether to store the reject.</param>
    /// <param name="line">Physical end line.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Add(CsvReject reject, bool retain, long? line = null) => store.Add(this, reject, retain, line);

    /// <summary>Returns position data without retaining source text.</summary>
    /// <param name="reject">Rejected record.</param>
    /// <param name="line">Physical end line.</param>
    /// <returns>Shared diagnostic.</returns>
    internal FileDiagnostic Diagnostic(CsvReject reject, long? line) => IsJson
        ? new("JSON_CONVERSION", file, reject.RecordNumber, line, $"$.{names[reject.FieldNumber - 1]}")
        : FileDiagnostic.CsvError(file, reject, line);

    /// <summary>Formats one stored reject as a catalog row.</summary>
    /// <param name="reject">Position and reason.</param>
    /// <returns>Row of the reject table.</returns>
    internal object?[] Describe(CsvReject reject)
    {
        // A record with too many fields has no column at the reported position.
        var index = reject.FieldNumber - 1;
        var isKnown = index < names.Length;
        return
        [
            queryId, scanId, file, reject.RecordNumber, reject.FieldNumber, isKnown ? names[index] : null, isKnown ? types[index] : null,
            IsJson ? "JSON_CONVERSION" : Code(reject.Reason), reject.Reason.ToString(),
        ];
    }

    /// <summary>Formats the file and its reader settings as a catalog row.</summary>
    /// <returns>Row of the scan table.</returns>
    internal object?[] Describe() =>
    [
        queryId, scanId, file, options.Delimiter.ToString(), options.Quote.ToString(), (options.Escape ?? options.Quote).ToString(), options.Comment?.ToString(),
        options.NullString, options.Header, options.Skip, Array.AsReadOnly(names), Array.AsReadOnly(types), Rejected, Stored,
    ];

    /// <summary>Adds the text lengths of a description.</summary>
    /// <param name="file">File name.</param>
    /// <param name="options">Reader settings.</param>
    /// <param name="names">Column names.</param>
    /// <param name="types">Column types.</param>
    /// <returns>Total characters.</returns>
    private static long Measure(string file, SqlFileOptions options, string[] names, string?[] types)
    {
        var total = (long)file.Length + options.NullString.Length;
        for (var index = 0; index < names.Length; index++)
        {
            total += names[index].Length + types[index].AsSpan().Length;
        }

        return total;
    }
}
