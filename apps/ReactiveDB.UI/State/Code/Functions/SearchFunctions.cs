// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code.Functions;

/// <summary>Describes the function that searches words. Its example needs a table with an index.</summary>
internal static class SearchFunctions
{
    /// <summary>Description, below the line that names the category.</summary>
    internal const string Text = $$"""
        #Text
        match_bm25(key, words, fields, k, b, conjunctive) -> DOUBLE|{{Description}}|{{Table}} {{Query}}
        """;

    /// <summary>What the function does and needs.</summary>
    private const string Description = "Rates how well a row matches words, or returns null. It needs the word search index of the table, and its name follows fts_main_ and the name of the table.";

    /// <summary>Statements that make a table with an index.</summary>
    private const string Table =
        "CREATE TABLE notes(id INTEGER PRIMARY KEY, body VARCHAR); INSERT INTO notes VALUES (1, 'red fox'), (2, 'blue fox'); PRAGMA create_fts_index('notes', 'id', 'body');";

    /// <summary>Query that uses the index.</summary>
    private const string Query = "SELECT id, fts_main_notes.match_bm25(id, 'fox red', conjunctive := false) AS score FROM notes";
}
