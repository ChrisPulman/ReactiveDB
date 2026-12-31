// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Immutable CSV delimiter and quoting configuration.</summary>
[System.Diagnostics.DebuggerDisplay("Delimiter = {Delimiter}, Quote = {Quote}")]
public sealed class CsvOptions
{
    /// <summary>Initializes a new instance of the <see cref="CsvOptions"/> class.</summary>
    /// <param name="delimiter">Field separator.</param>
    /// <param name="quote">Quoting character.</param>
    /// <exception cref="ArgumentOutOfRangeException">A syntax character is invalid.</exception>
    public CsvOptions(char delimiter, char quote)
        : this(delimiter, quote, string.Empty)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="CsvOptions"/> class.</summary>
    /// <param name="delimiter">Field separator.</param>
    /// <param name="quote">Quoting character.</param>
    /// <param name="nullString">Unquoted text representing null.</param>
    /// <exception cref="ArgumentException">A marker contains syntax characters.</exception>
    /// <exception cref="ArgumentNullException">The marker is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A syntax character is invalid.</exception>
    public CsvOptions(char delimiter, char quote, string nullString)
        : this(delimiter, quote, nullString, quote)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="CsvOptions"/> class with explicit escaping.</summary>
    /// <param name="delimiter">Field separator.</param>
    /// <param name="quote">Quoting character.</param>
    /// <param name="nullString">Unquoted text representing null; may include a distinct escape character.</param>
    /// <param name="escape">Escape character within quoted fields, or the quote character for doubled quoting.</param>
    /// <exception cref="ArgumentException">The marker contains delimiter, quote or line break characters.</exception>
    /// <exception cref="ArgumentNullException">The marker is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A syntax character is invalid.</exception>
    public CsvOptions(char delimiter, char quote, string nullString, char escape)
        : this(delimiter, quote, nullString, escape, false, "\n")
    {
    }

    /// <summary>Initializes a new instance of the <see cref="CsvOptions"/> class with output quoting and record termination.</summary>
    /// <param name="delimiter">Field separator.</param>
    /// <param name="quote">Quoting character.</param>
    /// <param name="nullString">Unquoted null spelling.</param>
    /// <param name="escape">Quoted-field escape.</param>
    /// <param name="forceQuote">Whether all non-null values are quoted.</param>
    /// <param name="newLine">LF, CR or CRLF record terminator.</param>
    /// <exception cref="ArgumentException">A marker or record terminator is invalid.</exception>
    /// <exception cref="ArgumentNullException">A marker or record terminator is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A syntax character is invalid.</exception>
    public CsvOptions(char delimiter, char quote, string nullString, char escape, bool forceQuote, string newLine)
    {
        ArgumentNullException.ThrowIfNull(nullString);
        if ((char.IsControl(delimiter) && delimiter != '\t') || char.IsSurrogate(delimiter))
        {
            throw new ArgumentOutOfRangeException(nameof(delimiter));
        }

        if (Invalid(quote, delimiter))
        {
            throw new ArgumentOutOfRangeException(nameof(quote));
        }

        if (Invalid(escape, delimiter))
        {
            throw new ArgumentOutOfRangeException(nameof(escape));
        }

        if (nullString.AsSpan().ContainsAny([delimiter, quote, '\r', '\n']))
        {
            throw new ArgumentException("A null marker cannot contain CSV syntax characters.", nameof(nullString));
        }

        ArgumentNullException.ThrowIfNull(newLine);
        if (newLine is not ("\n" or "\r" or "\r\n"))
        {
            throw new ArgumentException("A record terminator must be LF, CR or CRLF.", nameof(newLine));
        }

        ForceQuote = forceQuote;
        NewLine = newLine;
        NullString = nullString;
        Delimiter = delimiter;
        Quote = quote;
        Escape = escape;
    }

    /// <summary>Gets the standard comma and double quote dialect.</summary>
    public static CsvOptions Default { get; } = new(',', '"');

    /// <summary>Gets whether every non-null output field is quoted.</summary>
    public bool ForceQuote { get; }

    /// <summary>Gets the output record terminator.</summary>
    public string NewLine { get; }

    /// <summary>Gets the unquoted text representing null.</summary>
    public string NullString { get; }

    /// <summary>Gets the field separator.</summary>
    public char Delimiter { get; }

    /// <summary>Gets the quoting character.</summary>
    public char Quote { get; }

    /// <summary>Gets the escape character used inside quoted fields.</summary>
    public char Escape { get; }

    /// <summary>Gets the character that starts a comment outside quoted fields, or null when comments are data.</summary>
    internal char? Comment { get; private init; }

    /// <summary>Gets the host maximum decoded characters in a record.</summary>
    internal int MaxRecordCharacters { get; init; } = int.MaxValue;

    /// <summary>Gets whether quoted null spellings also represent null.</summary>
    internal bool AllowQuotedNulls { get; init; }

    /// <summary>Validates SQL syntax using the same dialect rules as the managed API.</summary>
    /// <param name="delimiter">Field separator.</param>
    /// <param name="quote">Quoting character.</param>
    /// <param name="nullString">Unquoted null marker.</param>
    /// <param name="escape">Escape inside quoted fields.</param>
    /// <param name="comment">Optional character that starts a comment.</param>
    /// <param name="allowQuotedNulls">Whether quoted null spellings represent null.</param>
    /// <param name="maxRecordCharacters">Maximum decoded record size.</param>
    /// <returns>Validated SQL options.</returns>
    /// <exception cref="FormatException">Conflicting dialect options.</exception>
    internal static CsvOptions FromSql(char delimiter, char quote, string nullString, char escape, char? comment = null, bool allowQuotedNulls = false, int maxRecordCharacters = int.MaxValue)
    {
        if (comment is { } mark && (Invalid(mark, delimiter) || mark == quote || mark == escape || nullString.Contains(mark)))
        {
            throw new FormatException("The CSV comment character conflicts with the delimiter, quote, escape or null marker.");
        }

        try
        {
            return new(delimiter, quote, nullString, escape) { Comment = comment, AllowQuotedNulls = allowQuotedNulls, MaxRecordCharacters = maxRecordCharacters };
        }
        catch (ArgumentException error)
        {
            throw new FormatException("Invalid CSV delimiter, quote, escape or null marker.", error);
        }
    }

    /// <summary>Checks whether a quote or escape conflicts with the dialect.</summary>
    /// <param name="value">Candidate character.</param>
    /// <param name="delimiter">Field separator.</param>
    /// <returns>Whether the candidate is invalid.</returns>
    private static bool Invalid(char value, char delimiter) =>
        char.IsControl(value) || char.IsSurrogate(value) || value == delimiter;
}
