// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.UI.Data.Files;

/// <summary>How a delimited text file is read.</summary>
internal sealed record TextOptions
{
    /// <summary>Gets the options of an ordinary comma-separated file.</summary>
    internal static TextOptions Default { get; } = new();

    /// <summary>Gets the character between fields.</summary>
    internal char Delimiter { get; init; } = ',';

    /// <summary>Gets the character around fields that contain delimiters.</summary>
    internal char Quote { get; init; } = '"';

    /// <summary>Gets the character before a quote inside a quoted field, or null when the quote is doubled.</summary>
    internal char? Escape { get; init; }

    /// <summary>Gets a value indicating whether the first line holds column names.</summary>
    internal bool HasHeader { get; init; } = true;

    /// <summary>Gets the number of lines ignored at the start.</summary>
    internal int Skip { get; init; }

    /// <summary>Gets the text that stands for a missing value.</summary>
    internal string NullText { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether every column is text.</summary>
    internal bool AllText { get; init; }

    /// <summary>Gets a value indicating whether the types come from the whole file instead of its first rows.</summary>
    internal bool ReadsAllForTypes { get; init; }

    /// <summary>Gets the names and types that the user gave, or an empty list to detect them.</summary>
    internal IReadOnlyList<TextColumn> Columns { get; init; } = [];

    /// <summary>Gets a value indicating whether lines that do not fit the columns are left out.</summary>
    internal bool IgnoreBadRows { get; init; }

    /// <summary>Gets a value indicating whether missing fields at the end of a line are empty.</summary>
    internal bool FillsShortRows { get; init; }

    /// <summary>Gets the character encoding.</summary>
    internal TextEncoding Encoding { get; init; }

    /// <summary>Writes names and types as a SQL map.</summary>
    /// <param name="columns">Columns.</param>
    /// <returns>The map.</returns>
    internal static string ColumnMap(IReadOnlyList<TextColumn> columns)
    {
        var output = new StringBuilder("{");
        foreach (var column in columns)
        {
            _ = output.Append(output.Length == 1 ? string.Empty : ", ").Append(SqlName.Literal(column.Name)).Append(": ").Append(SqlName.Literal(column.Type));
        }

        return output.Append('}').ToString();
    }

    /// <summary>Writes the options as arguments of a SQL file function.</summary>
    /// <param name="detected">Options found in the file, which are written as well when the user changed them back.</param>
    /// <returns>Arguments that each start with a comma, or empty text.</returns>
    internal string Arguments(TextOptions detected)
    {
        var output = new StringBuilder();
        Add(Delimiter != Default.Delimiter || Delimiter != detected.Delimiter, "delim", SqlName.Literal(Delimiter.ToString()));
        Add(Quote != Default.Quote, "quote", SqlName.Literal(Quote.ToString()));
        Add(Escape is not null, "escape", SqlName.Literal(Escape.ToString()!));
        Add(!HasHeader || HasHeader != detected.HasHeader, "header", Text(HasHeader));
        Add(Skip != 0, "skip", Skip.ToString(CultureInfo.InvariantCulture));
        Add(NullText.Length != 0, "nullstr", SqlName.Literal(NullText));
        Add(AllText, "all_varchar", Text(true));
        Add(ReadsAllForTypes, "sample_size", "-1");
        Add(Columns.Count != 0, "columns", ColumnMap(Columns));
        Add(FillsShortRows, "null_padding", Text(true));
        Add(IgnoreBadRows, "ignore_errors", Text(true));
        return output.ToString();

        void Add(bool isNeeded, string name, string value)
        {
            if (isNeeded)
            {
                _ = output.Append(", ").Append(name).Append(" = ").Append(value);
            }
        }
    }

    /// <summary>Writes a flag as SQL.</summary>
    /// <param name="value">Flag.</param>
    /// <returns>The literal.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Text(bool value) => value ? "true" : "false";
}
