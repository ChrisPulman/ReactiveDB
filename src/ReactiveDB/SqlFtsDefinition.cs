// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Describes a full-text index over the text columns of a table.</summary>
/// <param name="Key">Document key column.</param>
/// <param name="Fields">Text columns, or a single wildcard.</param>
/// <param name="Version">Tokenizer version.</param>
/// <param name="Lower">Whether to lowercase terms.</param>
/// <param name="Strip">Whether to remove diacritics.</param>
/// <param name="Porter">Whether to stem normalized lowercase English words.</param>
/// <param name="Stopwords">Optional words to exclude during document and query analysis.</param>
/// <param name="Language">Optional pinned language stemmer.</param>
internal sealed partial record SqlFtsDefinition(string Key, string[] Fields, int Version, bool Lower, bool Strip, bool Porter = false, string[]? Stopwords = null, string? Language = null)
{
    /// <summary>Checks whether a column stores scalar text values.</summary>
    /// <param name="column">Column to inspect.</param>
    /// <returns>Whether the column uses a text converter.</returns>
    internal static bool IsText(SqlColumn column) => !column.Coded && (column.Stores("VARCHAR") || column.Stores("TEXT"));

    /// <summary>Writes the statement that creates this index again.</summary>
    /// <param name="table">Stored table name.</param>
    /// <returns>Statement with the captured stopwords.</returns>
    internal string Statement(string table)
    {
        var text = new StringBuilder($"PRAGMA create_fts_index('{table}', '{Key}'");
        foreach (var field in Fields)
        {
            _ = text.Append($", '{field}'");
        }

        var stemmer = Porter ? ", stemmer='porter'" : string.Empty;
        _ = text.Append(Lower ? string.Empty : ", lower=0").Append(Strip ? string.Empty : ", strip_accents=0");
        _ = text.Append(Language is { } language ? $", stemmer='{language}'" : stemmer);
        if (Stopwords is { } words)
        {
            // The single word "none" selects no stopwords, but a repeated word is always literal.
            var list = string.Join(' ', words);
            _ = text.Append(", stopwords='").Append(list.Equals("none", StringComparison.OrdinalIgnoreCase) ? $"{list} {list}" : list).Append('\'');
        }

        return text.Append(')').ToString();
    }

    /// <summary>Creates the tokenizer shared by indexed documents and queries.</summary>
    /// <returns>Configured tokenizer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The tokenizer version is unsupported.</exception>
    internal FullTextTokenizer Tokenizer() => new(Version, Lower, Strip, Stopwords ?? [], Porter, Language);

    /// <summary>Builds a full-text snapshot from a table version.</summary>
    /// <param name="table">Source table.</param>
    /// <param name="token">Build cancellation.</param>
    /// <returns>Index over the table's documents.</returns>
    /// <exception cref="FormatException">A column is invalid or a document key is null or duplicated.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The tokenizer version is unsupported.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    internal FullTextExpressionIndex Build(SqlTable table, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var layout = table.Layout;
        var key = layout.Selectors.IndexOf(Key);
        if (key < 0)
        {
            throw new FormatException("Unknown full-text document key column.");
        }

        layout.ValidateIndex([key]);
        var fields = ResolveFields(layout, key);
        var tokenizer = Tokenizer();
        var rows = table.Data.Current.Rows;
        var documents = new List<KeyValuePair<object, string>>(rows.Count);
        var keys = new HashSet<object>();
        foreach (var row in rows.Values)
        {
            token.ThrowIfCancellationRequested();
            var id = row.Values[key];
            if (id is null || !keys.Add(id))
            {
                throw new FormatException("Full-text document keys must be non-null and unique.");
            }

            documents.Add(new(id, Text(row, fields)));
        }

        return new(documents, tokenizer, token);
    }

    /// <summary>Adds every scalar text column except the document key.</summary>
    /// <param name="layout">Source layout.</param>
    /// <param name="key">Document key position.</param>
    /// <param name="fields">Resolved positions.</param>
    private static void AddWildcard(SqlLayout layout, int key, List<int> fields)
    {
        for (var index = 0; index < layout.Columns.Length; index++)
        {
            if (index != key && IsText(layout.Columns[index]))
            {
                fields.Add(index);
            }
        }
    }

    /// <summary>Resolves requested text columns in declaration or requested order.</summary>
    /// <param name="layout">Source layout.</param>
    /// <param name="key">Document key position.</param>
    /// <returns>Text column positions.</returns>
    /// <exception cref="FormatException">A field is invalid or no fields were selected.</exception>
    private List<int> ResolveFields(SqlLayout layout, int key)
    {
        var fields = new List<int>();
        if (Fields.Length == 1 && Fields[0] == "*")
        {
            AddWildcard(layout, key, fields);
        }
        else
        {
            foreach (var field in Fields)
            {
                var index = layout.Selectors.IndexOf(field);
                if (index < 0 || !IsText(layout.Columns[index]) || fields.Contains(index))
                {
                    throw new FormatException("Invalid full-text field column.");
                }

                fields.Add(index);
            }
        }

        if (fields.Count == 0)
        {
            throw new FormatException("Full-text index requires a text column.");
        }

        return fields;
    }
}
