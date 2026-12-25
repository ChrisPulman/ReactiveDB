// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Reads the timing and event of a stored CREATE TRIGGER statement.</summary>
internal static class TriggerText
{
    /// <summary>Timing that SQLite uses when none is given.</summary>
    private const string DefaultTiming = "BEFORE";

    /// <summary>Words that say when a trigger runs.</summary>
    private static readonly HashSet<string> Words = [DefaultTiming, "AFTER", "INSTEAD", "OF", "INSERT", "UPDATE", "DELETE"];

    /// <summary>Finds the timing and event before the table name.</summary>
    /// <param name="sql">CREATE TRIGGER statement, or null.</param>
    /// <returns>Text such as <c>AFTER INSERT</c>.</returns>
    internal static string Event(string? sql)
    {
        var words = new List<string>();
        foreach (var token in StoredToken.Read(sql ?? string.Empty))
        {
            if (token.Is("ON"))
            {
                break;
            }

            var word = token.Text.ToUpperInvariant();
            if (token.Kind is StoredTokenKind.Word && Words.Contains(word))
            {
                words.Add(word);
            }
        }

        // UPDATE OF names columns, which are part of the statement and not of the short description.
        if (words is [.., "UPDATE", "OF"])
        {
            words.RemoveAt(words.Count - 1);
        }

        return words.Count == 1 ? $"{DefaultTiming} {words[0]}" : string.Join(' ', words);
    }
}
