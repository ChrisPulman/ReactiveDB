// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views.DataFiles;

/// <summary>Fields of the dialog for delimited text, and their translation into options.</summary>
internal static class TextOptionsForm
{
    /// <summary>Field for the delimiter.</summary>
    internal const string Delimiter = "delimiter";

    /// <summary>Field for the quote.</summary>
    private const string Quote = "quote";

    /// <summary>Field for the way a quote is written inside a quoted field.</summary>
    private const string Escape = "escape";

    /// <summary>Field for the header.</summary>
    private const string Header = "header";

    /// <summary>Field for the number of ignored lines.</summary>
    private const string Skip = "skip";

    /// <summary>Field for the text of a missing value.</summary>
    private const string Missing = "null";

    /// <summary>Field for the way types are found.</summary>
    private const string Types = "types";

    /// <summary>Field for names and types.</summary>
    private const string Columns = "columns";

    /// <summary>Field for lines that do not fit.</summary>
    private const string BadRows = "bad";

    /// <summary>Field for the encoding.</summary>
    private const string Encoding = "encoding";

    /// <summary>Choice for types from the first rows.</summary>
    private const string Sampled = "sample";

    /// <summary>Choice for types from the whole file.</summary>
    private const string Complete = "all";

    /// <summary>Choice for text columns.</summary>
    private const string Text = "text";

    /// <summary>Choice for lines that stop the query.</summary>
    private const string Stop = "stop";

    /// <summary>Choice for lines that are filled.</summary>
    private const string Fill = "fill";

    /// <summary>Choice for lines that are left out.</summary>
    private const string Ignore = "ignore";

    /// <summary>Known delimiters with their names.</summary>
    private static readonly (string Name, char Value)[] Delimiters = [("Comma", ','), ("Semicolon", ';'), ("Tab", '\t'), ("Vertical bar", '|'), ("Space", ' ')];

    /// <summary>Known quotes with their names.</summary>
    private static readonly (string Name, char Value)[] Quotes = [("Double quote", '"'), ("Single quote", '\'')];

    /// <summary>Creates the fields.</summary>
    /// <param name="text">File, whose options are the first values.</param>
    /// <param name="columns">Names and types to start with when the user wants to give them.</param>
    /// <returns>Fields in display order.</returns>
    internal static IReadOnlyList<FormField> Fields(TextFile text, IReadOnlyList<TextColumn> columns)
    {
        const int mostLines = 1_000_000;
        var options = text.Options;
        var isGroup = text.Grouping.Length != 0;
        var fields = new List<FormField>
        {
            FormField.EditableChoice(Delimiter, "Character between fields", Choices(Delimiters)) with
            {
                Default = Name(Delimiters, options.Delimiter),
                Help = "Choose one, or type any other character.",
            },
            FormField.EditableChoice(Quote, "Quote", Choices(Quotes)) with
            {
                Default = Name(Quotes, options.Quote),
                Help = "The character around fields that contain a line break or the character between fields.",
            },
            FormField.Choice(Escape, "A quote inside a quoted field is", new("Written twice", string.Empty), new("Written after a backslash", "\\")) with
            {
                Default = options.Escape?.ToString() ?? string.Empty,
            },
            FormField.Check(Header, "Column names in the first row", options.HasHeader),
            FormField.Number(Skip, "Lines to skip at the start", options.Skip) with { IsWhole = true, Minimum = 0, Maximum = mostLines },
            FormField.Text(Missing, "Text for missing values", options.NullText) with
            {
                Help = "Empty fields are always missing values, except in text columns.",
                Placeholder = "For example NULL or n/a",
            },
            FormField.Choice(
                Types,
                "Column types",
                new("From the first rows", Sampled),
                new("From the whole file", Complete, "Slower, but correct for files whose later rows differ"),
                new("Every column is text", Text),
                new("Written below", Columns)) with { Default = Kind(options) },
            FormField.MultiLine(Columns, "Names and types", Lines(options.Columns.Count == 0 ? columns : options.Columns)) with
            {
                Help = "One line for each column, such as 'price: DECIMAL(10,2)'. The names replace the ones in the file.",
                IsVisible = static values => values.Choice<string>(Types) == Columns,
                Validate = static values => values.Choice<string>(Types) == Columns ? Problem(values.Text(Columns)) : null,
            },
            FormField.Choice(
                BadRows,
                "Lines that do not fit the columns",
                new("Stop with an error", Stop),
                new("Fill missing fields at the end", Fill),
                new("Leave them out", Ignore, "Details lists them under Rejected lines")) with { Default = Bad(options) },
        };
        if (!isGroup)
        {
            fields.Add(FormField.Choice(
                Encoding,
                "Encoding",
                new("UTF-8", TextEncoding.Utf8),
                new("UTF-16 (Unicode text)", TextEncoding.Utf16),
                new("Windows Western European", TextEncoding.Windows)) with { Default = options.Encoding });
        }

        return fields;
    }

    /// <summary>Translates the values into options.</summary>
    /// <param name="values">Values of the form.</param>
    /// <returns>The options.</returns>
    /// <exception cref="InputException">A value is not valid.</exception>
    internal static TextOptions Read(FormValues values)
    {
        var types = values.Choice<string>(Types);
        var bad = values.Choice<string>(BadRows);
        var (delimiter, quote) = (Character(Delimiters, values.Text(Delimiter), "character between fields"), Character(Quotes, values.Text(Quote), "quote"));
        return delimiter == quote
            ? throw new InputException("The character between fields and the quote must be different.")
            : new()
            {
                Delimiter = delimiter,
                Quote = quote,
                Escape = values.Choice<string>(Escape) is { Length: 1 } escape ? escape[0] : null,
                HasHeader = values.Flag(Header),
                Skip = (int)values.Whole(Skip),
                NullText = values.Text(Missing),
                AllText = types == Text,
                ReadsAllForTypes = types == Complete,
                Columns = types == Columns ? ReadColumns(values.Text(Columns)) : [],
                FillsShortRows = bad == Fill,
                IgnoreBadRows = bad == Ignore,
                Encoding = values.Choice<TextEncoding>(Encoding),
            };
    }

    /// <summary>Lists names and types line by line.</summary>
    /// <param name="columns">Columns.</param>
    /// <returns>The text.</returns>
    private static string Lines(IReadOnlyList<TextColumn> columns)
    {
        var lines = new List<string>(columns.Count);
        foreach (var column in columns)
        {
            lines.Add($"{column.Name}: {column.Type}");
        }

        return string.Join('\n', lines);
    }

    /// <summary>Reads names and types.</summary>
    /// <param name="text">Lines.</param>
    /// <returns>Columns.</returns>
    /// <exception cref="InputException">A line has no name or type, or a name occurs twice.</exception>
    private static List<TextColumn> ReadColumns(string text)
    {
        var columns = new List<TextColumn>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = line.LastIndexOf(':');
            var name = separator < 0 ? string.Empty : line[..separator].Trim();
            var type = line[(separator + 1)..].Trim();
            if (name.Length == 0 || type.Length == 0)
            {
                throw new InputException($"Write a name, a colon and a type instead of '{line}'.");
            }

            columns.Add(names.Add(name) ? new(name, type) : throw new InputException($"The name '{name}' occurs twice."));
        }

        return columns.Count == 0 ? throw new InputException("Write at least one name and type.") : columns;
    }

    /// <summary>Finds a problem in names and types.</summary>
    /// <param name="text">Lines.</param>
    /// <returns>The problem, or null.</returns>
    private static string? Problem(string text)
    {
        try
        {
            _ = ReadColumns(text);
            return null;
        }
        catch (InputException error)
        {
            return error.Message;
        }
    }

    /// <summary>Selects how types are found.</summary>
    /// <param name="options">Options.</param>
    /// <returns>The choice.</returns>
    private static string Kind(TextOptions options) => options switch
    {
        { Columns.Count: > 0 } => Columns,
        { AllText: true } => Text,
        { ReadsAllForTypes: true } => Complete,
        _ => Sampled,
    };

    /// <summary>Selects what happens to lines that do not fit.</summary>
    /// <param name="options">Options.</param>
    /// <returns>The choice.</returns>
    private static string Bad(TextOptions options)
    {
        if (options.IgnoreBadRows)
        {
            return Ignore;
        }

        return options.FillsShortRows ? Fill : Stop;
    }

    /// <summary>Creates choices from known characters.</summary>
    /// <param name="known">Characters with their names.</param>
    /// <returns>The choices.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static FormChoice[] Choices((string Name, char Value)[] known) => Array.ConvertAll(known, static item => new FormChoice(item.Name));

    /// <summary>Names a character.</summary>
    /// <param name="known">Characters with their names.</param>
    /// <param name="value">Character.</param>
    /// <returns>The name or the character itself.</returns>
    private static string Name((string Name, char Value)[] known, char value) =>
        Array.Find(known, item => item.Value == value) is { Name: { } name } ? name : value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Reads a character.</summary>
    /// <param name="known">Characters with their names.</param>
    /// <param name="text">Name or character.</param>
    /// <param name="purpose">What it is used for.</param>
    /// <returns>The character.</returns>
    /// <exception cref="InputException">The text is neither.</exception>
    private static char Character((string Name, char Value)[] known, string text, string purpose)
    {
        if (Array.Find(known, item => item.Name.Equals(text, StringComparison.OrdinalIgnoreCase)) is { Name: not null } found)
        {
            return found.Value;
        }

        return text is [not ('\r' or '\n') and < '\u0080' and var character] ? character : throw new InputException($"Choose a {purpose}, or type one character.");
    }
}
