// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Plans named type removals together with all stored dependents.</summary>
public sealed partial class DatabaseTransaction
{
    /// <summary>Distinguishes type nodes from relations and macros.</summary>
    private const char TypePrefix = '\u0001';

    /// <summary>Finds the end of a possibly qualified composite cast target.</summary>
    /// <param name="tokens">SQL tokens.</param>
    /// <param name="index">Target start.</param>
    /// <returns>Exclusive target end.</returns>
    private static int TypeTargetEnd(List<SqlToken> tokens, int index)
    {
        const int qualifiedNameWidth = 2;
        var end = index + 1;
        if (tokens[end].Kind == SqlTokenKind.Dot)
        {
            end += qualifiedNameWidth;
        }

        return tokens[end].Kind == SqlTokenKind.Open ? SqlTokens.Matching(tokens, end) + 1 : end;
    }

    /// <summary>Recognizes a cast target token.</summary>
    /// <param name="text">Stored SQL.</param>
    /// <param name="tokens">SQL tokens.</param>
    /// <param name="index">Candidate target.</param>
    /// <returns>Whether this token begins a target type.</returns>
    private static bool IsTypeCast(string text, List<SqlToken> tokens, int index)
    {
        const int castOperatorWidth = 2;
        if (index < castOperatorWidth)
        {
            return false;
        }

        if (SqlTokens.Text(text, tokens[index - 1]) == ":" && SqlTokens.Text(text, tokens[index - castOperatorWidth]) == ":")
        {
            return true;
        }

        if (SqlTokens.Upper(text, tokens[index - 1]) != "AS")
        {
            return false;
        }

        for (var open = index - castOperatorWidth; open > 0; open--)
        {
            if (tokens[open].Kind == SqlTokenKind.Open && SqlTokens.Matching(tokens, open) >= index
                && SqlTokens.Upper(text, tokens[open - 1]) is "CAST" or "TRY_CAST")
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Removes a named type after checking the complete dependency closure.</summary>
    /// <param name="name">Canonical catalog key.</param>
    /// <param name="ifExists">Whether an absent type is allowed.</param>
    /// <param name="cascade">Whether dependent definitions may be removed.</param>
    /// <exception cref="KeyNotFoundException">The type does not exist.</exception>
    /// <exception cref="InvalidOperationException">A restricted type has dependents.</exception>
    private void DropType(string name, bool ifExists, bool cascade)
    {
        if (!_definitions.Types.ContainsKey(name))
        {
            if (!ifExists)
            {
                throw new KeyNotFoundException($"Unknown type '{SqlSchemaNames.Display(name)}'.");
            }

            return;
        }

        var removals = DependentDefinitions(TypePrefix + name, CancellationToken.None);
        if (!cascade && removals.Count != 1)
        {
            throw new InvalidOperationException($"Cannot drop type '{SqlSchemaNames.Display(name)}' because other definitions depend on it.");
        }

        DetachTypeRelations(removals);
        for (var index = removals.Count - 1; index >= 0; index--)
        {
            DropTypeDependent(removals[index]);
        }
    }

    /// <summary>Detaches foreign keys before removing dependent relations.</summary>
    /// <param name="removals">Dependency closure.</param>
    private void DetachTypeRelations(List<string> removals)
    {
        var relations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in removals)
        {
            if (key[0] is not (TypePrefix or MacroPrefix))
            {
                _ = relations.Add(key);
            }
        }

        var changes = new Dictionary<string, SqlTable>(StringComparer.OrdinalIgnoreCase);
        foreach (var relation in Relations)
        {
            if (!relations.Contains(relation.Parent) || relations.Contains(relation.Child))
            {
                continue;
            }

            var child = changes.TryGetValue(relation.Child, out var staged) ? staged : Parent(relation.Child);
            changes[relation.Child] = SqlSchemaChange.Build(child, new(relation.Parent, this), false, CancellationToken.None);
        }

        Relations = Relations.RemoveAll(relation => relations.Contains(relation.Parent) || relations.Contains(relation.Child));
        foreach (var change in changes)
        {
            _writes[change.Key] = change.Value;
        }
    }

    /// <summary>Removes one node from the dependency closure.</summary>
    /// <param name="key">Prefixed catalog key.</param>
    private void DropTypeDependent(string key)
    {
        if (key[0] == TypePrefix)
        {
            _definitions = _definitions with { Types = _definitions.Types.Remove(key[1..]) };
        }
        else if (key[0] == MacroPrefix)
        {
            var macro = key[1..];
            var temporary = SqlSchemaNames.IsTemporary(macro);
            DropMacro(temporary ? SqlSchemaNames.Split(macro).Name : macro, temporary, false);
        }
        else
        {
            Drop(key);
        }
    }

    /// <summary>Finds named types in a declaration or a cast expression without treating literals as names.</summary>
    /// <param name="text">Stored SQL.</param>
    /// <param name="type">Whether the whole text is a type declaration.</param>
    /// <param name="add">Receives each canonical type node.</param>
    private void TypeDependencies(string text, bool type, Action<string> add)
    {
        var tokens = SqlTokens.Tokenize(text);
        for (var index = 0; index < tokens.Count - 1; index++)
        {
            var token = tokens[index];
            if (token.Kind is not (SqlTokenKind.Word or SqlTokenKind.Quoted))
            {
                continue;
            }

            if (!type)
            {
                if (!IsTypeCast(text, tokens, index))
                {
                    continue;
                }

                var end = TypeTargetEnd(tokens, index);
                TypeDependencies(text[token.Start..tokens[end].Start], true, add);
                index = end - 1;
                continue;
            }

            // A STRUCT field identifier precedes its type; only its following type is a dependency.
            if (tokens[index + 1].Kind is SqlTokenKind.Word or SqlTokenKind.Quoted)
            {
                continue;
            }

            var name = SqlIdentifier.Decode(SqlTokens.Text(text, token));
            if (tokens[index + 1].Kind == SqlTokenKind.Dot)
            {
                const int qualifiedNameWidth = 2;
                index += qualifiedNameWidth;
                name = SqlSchemaNames.Key(name, SqlIdentifier.Decode(SqlTokens.Text(text, tokens[index])));
            }

            AddTypeDependency(name, add);
        }
    }

    /// <summary>Resolves a dependency using the catalog search path.</summary>
    /// <param name="name">Parsed type name.</param>
    /// <param name="add">Dependency receiver.</param>
    private void AddTypeDependency(string name, Action<string> add)
    {
        if (_definitions.Types.ContainsKey(name))
        {
            add(TypePrefix + name);
            return;
        }

        foreach (var schema in Basis.SearchPath)
        {
            var key = SqlSchemaNames.Key(schema, name);
            if (!_definitions.Types.ContainsKey(key))
            {
                continue;
            }

            add(TypePrefix + key);
            break;
        }
    }
}
