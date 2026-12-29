// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads stored query sources without evaluating a query or expanding recursive macros.</summary>
internal sealed partial class SqlNameBinder
{
    /// <summary>Collects direct sources. Views already contain catalog keys, macros bind at invocation.</summary>
    /// <param name="bound">Whether names have already been bound.</param>
    /// <param name="relation">Receives each referenced relation.</param>
    /// <param name="call">Receives calls to visible macros in unexpanded definitions, or null when macros are already expanded.</param>
    internal void Dependencies(bool bound, Action<string> relation, Action<SqlMacro>? call)
    {
        DeclareCtes();
        for (var index = 0; index < _tokens.Count - 1; index++)
        {
            if (SqlMacroExpander.IsCall(_tokens, index) && !IsReference(index))
            {
                if (call is not null && SqlMacroExpander.ResolveCall(sql, _tokens, ref index, scope.Definitions.Macros, scope.Definitions.TemporaryMacros, scope.Path) is { } macro)
                {
                    call(macro);
                }

                continue;
            }

            if (index == 0 || _tokens[index].Kind is not (SqlTokenKind.Word or SqlTokenKind.Quoted) || !SourcePosition(index))
            {
                continue;
            }

            ReadSource(ref index, bound, relation);
        }
    }

    /// <summary>Recognizes the parent table of a foreign key, whose column list looks like the arguments of a call.</summary>
    /// <param name="index">Name token.</param>
    /// <returns>Whether the name follows REFERENCES.</returns>
    private bool IsReference(int index) => index > 0 && SqlTokens.Upper(sql, _tokens[index - 1]) == "REFERENCES";

    /// <summary>Decodes a source and skips references local to the query.</summary>
    /// <param name="index">Source token, advanced through qualification.</param>
    /// <param name="bound">Whether the source is a stored key.</param>
    /// <param name="relation">Receives the catalog key.</param>
    private void ReadSource(ref int index, bool bound, Action<string> relation)
    {
        var name = SqlIdentifier.Decode(SqlTokens.Text(sql, _tokens[index]));
        if (_tokens[index + 1].Kind == SqlTokenKind.Dot)
        {
            index += NextPart;
            relation(SqlSchemaNames.Key(name, SqlIdentifier.Decode(SqlTokens.Text(sql, _tokens[index]))));
        }
        else if (!_ctes.Exists(cte => cte.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            relation(bound ? name : scope.Find(name) ?? name);
        }
    }

    /// <summary>Distinguishes source lists from projection lists and DISTINCT FROM comparisons.</summary>
    /// <param name="index">Candidate identifier.</param>
    /// <returns>Whether the preceding token introduces a relation.</returns>
    private bool SourcePosition(int index) => SqlTokens.Upper(sql, _tokens[index - 1]) switch
    {
        "FROM" => index == 1 || Keyword(_tokens[index - NextPart]) != "DISTINCT",
        "JOIN" or "TABLE" or "PIVOT" or "PIVOT_WIDER" => true,
        "," => SqlNesting.InSourceList(sql.AsSpan(0, _tokens[index].Start).TrimEnd()),
        _ => false,
    };
}
