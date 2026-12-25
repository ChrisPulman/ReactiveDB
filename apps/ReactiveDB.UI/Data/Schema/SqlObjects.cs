// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Writes the schema objects that relational sources define alike: sequences, and routines and triggers that are kept as complete statements.</summary>
internal static class SqlObjects
{
    /// <summary>Longest statement that is searched for the words that replace an entry.</summary>
    private const int ReplaceWords = 3;

    /// <summary>Writes every option of a sequence.</summary>
    /// <param name="sequence">Sequence, or null for the defaults.</param>
    /// <param name="start">Words before the first value.</param>
    /// <param name="isComplete">Whether to write options that have their default, which a change needs.</param>
    /// <param name="once">Words for a sequence that ends after its last value.</param>
    /// <returns>The clauses, starting with a space.</returns>
    internal static string Sequence(SequenceModel? sequence, string start, bool isComplete, string once = "NO CYCLE")
    {
        var options = sequence ?? new();
        Require.That(options.Increment != 0, "The difference between values cannot be zero.");
        var text = new StringBuilder(start.Length == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" {start} {options.Start}"));
        _ = text.Append(CultureInfo.InvariantCulture, $" INCREMENT BY {options.Increment}");
        Bound(text, "MINVALUE", options.Minimum, isComplete);
        Bound(text, "MAXVALUE", options.Maximum, isComplete);
        if (options.Cycles || isComplete)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $" {(options.Cycles ? "CYCLE" : once)}");
        }

        return text.ToString();
    }

    /// <summary>Reads the complete statement of a routine or trigger.</summary>
    /// <param name="entry">Definition.</param>
    /// <returns>The statement without a trailing semicolon after its end.</returns>
    /// <exception cref="ArgumentException">The text is not a CREATE statement.</exception>
    internal static string Statement(SchemaObject entry)
    {
        var text = Require.Text(entry.Definition, $"Enter the CREATE statement of the {DesignText.Kind(entry.Item)}.");
        var tokens = new SqlTokens(text);
        Require.That(tokens.MoveNext() && (tokens.Is("CREATE") || tokens.Is("ALTER")), $"The definition of a {DesignText.Kind(entry.Item)} starts with CREATE.");
        return text.TrimEnd(';').TrimEnd();
    }

    /// <summary>Changes a routine or trigger. A statement that replaces the stored one runs alone, otherwise the stored one is removed first.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="after">Requested definition.</param>
    /// <param name="drop">Removes an entry.</param>
    /// <param name="write">Prepares a statement for the source.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> Replace(SchemaObject before, SchemaObject after, Func<CatalogItem, DesignStep> drop, Func<string, string> write)
    {
        var statement = Statement(after);
        if (statement == before.Definition?.Trim().TrimEnd(';').TrimEnd())
        {
            return [];
        }

        var step = new DesignStep(write(statement), $"Change {DesignText.Kind(after.Item)} {after.Item.Name}");
        return Replaces(statement) && before.Item.Name == after.Item.Name ? [step] : [drop(before.Item), step];
    }

    /// <summary>Reports whether a statement replaces an existing entry.</summary>
    /// <param name="statement">Statement.</param>
    /// <returns>Whether it starts with ALTER, CREATE OR REPLACE or CREATE OR ALTER.</returns>
    private static bool Replaces(string statement)
    {
        var tokens = new SqlTokens(statement);
        for (var index = 0; index < ReplaceWords && tokens.MoveNext(); index++)
        {
            if (tokens.Is("ALTER") || tokens.Is("REPLACE"))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Appends a smallest or largest value.</summary>
    /// <param name="text">Destination.</param>
    /// <param name="word">Option.</param>
    /// <param name="value">Value, or null for the default.</param>
    /// <param name="isComplete">Whether to write the default.</param>
    private static void Bound(StringBuilder text, string word, long? value, bool isComplete)
    {
        if (value is { } bound)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $" {word} {bound}");
        }
        else if (isComplete)
        {
            _ = text.Append(" NO ").Append(word);
        }
    }
}
