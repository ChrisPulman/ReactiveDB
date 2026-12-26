// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>One validated date or timestamp layout with a parser that concurrent scans can share.</summary>
internal sealed class SqlDateLayout
{
    /// <summary>Parser that caches the translated layout.</summary>
    private readonly SqlDateParse _parser = new();

    /// <summary>Layout in SQL notation.</summary>
    private readonly string _format;

    /// <summary>Initializes a new instance of the <see cref="SqlDateLayout"/> class.</summary>
    /// <param name="format">Layout in SQL notation.</param>
    /// <exception cref="FormatException">The layout is empty or invalid.</exception>
    internal SqlDateLayout(string format)
    {
        if (format.Length == 0)
        {
            throw new FormatException("A date or timestamp format cannot be empty.");
        }

        _format = format;
        Type = SqlDateParse.DeclaredType(format);

        // Reading translates the layout, so an invalid field fails here instead of at the first record.
        _ = Read(string.Empty);
    }

    /// <summary>Gets the timestamp type that the layout produces.</summary>
    internal string Type { get; }

    /// <summary>Reads one value.</summary>
    /// <param name="text">Field text.</param>
    /// <returns>Timestamp, or null when the text does not match the layout.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal object? Read(string text) => _parser.TryRead(text, _format);
}
