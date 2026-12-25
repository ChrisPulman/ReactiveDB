// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Files.Reports;

/// <summary>Names of the options of text files as the user sees them.</summary>
internal static class TextNames
{
    /// <summary>Names a delimiter.</summary>
    /// <param name="value">Character.</param>
    /// <returns>Text such as <c>Comma</c>.</returns>
    internal static string Delimiter(char value) => value switch
    {
        ',' => "Comma ,",
        ';' => "Semicolon ;",
        '\t' => "Tab",
        '|' => "Vertical bar |",
        ' ' => "Space",
        _ => value.ToString(),
    };

    /// <summary>Names an encoding.</summary>
    /// <param name="value">Encoding.</param>
    /// <returns>The name.</returns>
    internal static string Encoding(TextEncoding value) => value switch
    {
        TextEncoding.Utf16 => "UTF-16 (Unicode text)",
        TextEncoding.Windows => "Windows Western European (1252)",
        _ => "UTF-8",
    };

    /// <summary>Lists options with their detected values.</summary>
    /// <param name="used">Options in use.</param>
    /// <param name="detected">Options found in the file.</param>
    /// <returns>The list.</returns>
    internal static FileList List(TextOptions used, TextOptions detected)
    {
        object?[][] rows =
        [
            ["Character between fields", Delimiter(used.Delimiter), Delimiter(detected.Delimiter)],
            ["Quote", used.Quote.ToString(), detected.Quote.ToString()],
            ["Escape character", Escape(used), Escape(detected)],
            ["Column names in the first row", Flag(used.HasHeader), Flag(detected.HasHeader)],
            ["Lines skipped at the start", (long)used.Skip, (long)detected.Skip],
            ["Text for missing values", Null(used), Null(detected)],
            ["Types", Types(used), Types(detected)],
            ["Lines that do not fit", Bad(used), Bad(detected)],
            ["Encoding", Encoding(used.Encoding), Encoding(detected.Encoding)],
        ];
        return new("Options", ["Option", "In use", "Detected"], rows);
    }

    /// <summary>Names the character before a quote.</summary>
    /// <param name="options">Options.</param>
    /// <returns>The text.</returns>
    private static string Escape(TextOptions options) => options.Escape?.ToString() ?? "The quote is doubled";

    /// <summary>Names a flag.</summary>
    /// <param name="value">Flag.</param>
    /// <returns>The text.</returns>
    private static string Flag(bool value) => value ? "Yes" : "No";

    /// <summary>Names the text for a missing value.</summary>
    /// <param name="options">Options.</param>
    /// <returns>The text.</returns>
    private static string Null(TextOptions options) => options.NullText.Length == 0 ? "An empty field" : options.NullText;

    /// <summary>Tells how types are found.</summary>
    /// <param name="options">Options.</param>
    /// <returns>The text.</returns>
    private static string Types(TextOptions options) => options switch
    {
        { Columns.Count: > 0 } => $"Given for {StatusText.Count(options.Columns.Count, "column")}",
        { AllText: true } => "Every column is text",
        { ReadsAllForTypes: true } => "From the whole file",
        _ => "From the first rows",
    };

    /// <summary>Tells what happens to lines that do not fit.</summary>
    /// <param name="options">Options.</param>
    /// <returns>The text.</returns>
    private static string Bad(TextOptions options)
    {
        if (options.IgnoreBadRows)
        {
            return "Leave them out";
        }

        return options.FillsShortRows ? "Fill missing fields, report other problems" : "Stop with an error";
    }
}
