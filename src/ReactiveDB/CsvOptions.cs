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
    {
        ArgumentNullException.ThrowIfNull(nullString);
        if ((char.IsControl(delimiter) && delimiter != '\t') || char.IsSurrogate(delimiter))
        {
            throw new ArgumentOutOfRangeException(nameof(delimiter));
        }

        if (char.IsControl(quote) || char.IsSurrogate(quote) || quote == delimiter)
        {
            throw new ArgumentOutOfRangeException(nameof(quote));
        }

        if (nullString.AsSpan().ContainsAny([delimiter, quote, '\r', '\n']))
        {
            throw new ArgumentException("A null marker cannot contain CSV syntax characters.", nameof(nullString));
        }

        NullString = nullString;
        Delimiter = delimiter;
        Quote = quote;
    }

    /// <summary>Gets the standard comma and double quote dialect.</summary>
    public static CsvOptions Default { get; } = new(',', '"');

    /// <summary>Gets the unquoted text representing null.</summary>
    public string NullString { get; }

    /// <summary>Gets the field separator.</summary>
    public char Delimiter { get; }

    /// <summary>Gets the quoting character, doubled when escaped.</summary>
    public char Quote { get; }
}
