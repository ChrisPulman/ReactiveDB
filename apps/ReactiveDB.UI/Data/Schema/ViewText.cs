// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>The parts of a view definition that stay when it is created again under any name.</summary>
/// <param name="Options">Words between CREATE and VIEW, such as MATERIALIZED, ending with a space, or an empty string.</param>
/// <param name="Body">Text after the name.</param>
internal readonly record struct ViewText(string Options, string Body)
{
    /// <summary>Words after CREATE that belong to the action and not to the view.</summary>
    private static readonly string[] Ignored = ["OR", "REPLACE", "ALTER", "TEMP", "TEMPORARY"];

    /// <summary>Reads a complete CREATE VIEW statement or a query alone.</summary>
    /// <param name="definition">Definition, or null.</param>
    /// <returns>The separated definition.</returns>
    /// <exception cref="ArgumentException">There is no query.</exception>
    internal static ViewText Parse(string? definition)
    {
        var text = Require.Text(definition?.Trim().TrimEnd(';'), "Enter the query of the view.");
        var tokens = new SqlTokens(text);
        _ = tokens.MoveNext();
        if (!tokens.Is("CREATE"))
        {
            return new(string.Empty, $" AS\n{text}");
        }

        var options = tokens.End;
        while (tokens.MoveNext() && !tokens.Is("VIEW"))
        {
            options = Array.Exists(Ignored, tokens.Name.ToUpperInvariant().Equals) ? tokens.End : options;
        }

        var kept = text[options..tokens.Start].Trim();
        var end = NameEnd(ref tokens);
        return new(kept.Length == 0 ? string.Empty : $"{kept} ", text[end..]);
    }

    /// <summary>Finds the end of the view name.</summary>
    /// <param name="tokens">Definition, positioned on the word VIEW.</param>
    /// <returns>The offset after the name.</returns>
    private static int NameEnd(ref SqlTokens tokens)
    {
        _ = tokens.MoveNext();
        while (tokens.Is("IF") || tokens.Is("NOT") || tokens.Is("EXISTS"))
        {
            _ = tokens.MoveNext();
        }

        var end = tokens.End;
        while (tokens.MoveNext() && tokens.Is(".") && tokens.MoveNext())
        {
            end = tokens.End;
        }

        return end;
    }
}
