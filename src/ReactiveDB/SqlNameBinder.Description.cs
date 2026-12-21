// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB;

/// <summary>Binds description operands while preserving listing syntax and quoted identifier boundaries.</summary>
internal sealed partial class SqlNameBinder
{
    /// <summary>Query starters that can follow a description verb.</summary>
    private static readonly FrozenSet<string> QueryStarters = FrozenSet.ToFrozenSet(
        ["SELECT", "WITH", "VALUES", "PIVOT", "PIVOT_WIDER", "UNPIVOT", "FROM"],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Recognizes SHOW catalog listings without treating quoted relation names as commands.</summary>
    /// <returns>Whether the statement lists catalog objects.</returns>
    private bool IsShowList() =>
        _head == "SHOW" && _tokens.Count > 1 && _tokens[1].Kind == SqlTokenKind.Word
        && SqlTokens.Upper(sql, _tokens[1]) is "TABLES" or "ALL" or "DATABASES" or "SCHEMAS";

    /// <summary>Distinguishes a relation operand from an embedded query introducer.</summary>
    /// <param name="index">Candidate operand token.</param>
    /// <returns>Whether the token starts a relation description.</returns>
    private bool IsDescriptionRelation(int index) =>
        index == 1 && (_tokens[index].Kind == SqlTokenKind.Quoted
        || !QueryStarters.Contains(SqlTokens.Text(sql, _tokens[index])));

    /// <summary>Keeps decoded quoted operands inside a single identifier after description binding.</summary>
    /// <param name="first">First name token.</param>
    /// <param name="last">Final name token.</param>
    /// <param name="key">Resolved catalog key, when available.</param>
    /// <returns>The safely delimited key or the original unquoted key.</returns>
    private string? QuoteDescriptionKey(int first, int last, string? key)
    {
        if (key is null || _head is not ("SHOW" or "DESC" or "DESCRIBE"))
        {
            return key;
        }

        for (var index = first; index <= last; index++)
        {
            if (_tokens[index].Kind == SqlTokenKind.Quoted)
            {
                return SqlIdentifier.Quote(key);
            }
        }

        return key;
    }
}
