// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Text;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Chooses a type for a new column from its name.</summary>
internal static class TypeSuggestion
{
    /// <summary>Characters between words.</summary>
    private static readonly char[] Separators = ['_', ' ', '-'];

    /// <summary>Kinds of values by the last word of a name.</summary>
    private static readonly FrozenDictionary<string, TypeFamily> Endings = new Dictionary<string, TypeFamily>
    {
        ["id"] = TypeFamily.Integer,
        ["number"] = TypeFamily.Integer,
        ["count"] = TypeFamily.Integer,
        ["quantity"] = TypeFamily.Integer,
        ["age"] = TypeFamily.Integer,
        ["year"] = TypeFamily.Integer,
        ["position"] = TypeFamily.Integer,
        ["price"] = TypeFamily.Decimal,
        ["amount"] = TypeFamily.Decimal,
        ["total"] = TypeFamily.Decimal,
        ["cost"] = TypeFamily.Decimal,
        ["balance"] = TypeFamily.Decimal,
        ["salary"] = TypeFamily.Decimal,
        ["percent"] = TypeFamily.Decimal,
        ["date"] = TypeFamily.Date,
        ["on"] = TypeFamily.Date,
        ["day"] = TypeFamily.Date,
        ["birthday"] = TypeFamily.Date,
        ["at"] = TypeFamily.Timestamp,
        ["created"] = TypeFamily.Timestamp,
        ["updated"] = TypeFamily.Timestamp,
        ["modified"] = TypeFamily.Timestamp,
        ["timestamp"] = TypeFamily.Timestamp,
        ["time"] = TypeFamily.Timestamp,
        ["active"] = TypeFamily.Boolean,
        ["enabled"] = TypeFamily.Boolean,
        ["json"] = TypeFamily.Json,
        ["uuid"] = TypeFamily.Identifier,
        ["photo"] = TypeFamily.Binary,
        ["image"] = TypeFamily.Binary,
    }.ToFrozenDictionary();

    /// <summary>Kinds of values by the first word of a name.</summary>
    private static readonly FrozenDictionary<string, TypeFamily> Starts = new Dictionary<string, TypeFamily>
    {
        ["is"] = TypeFamily.Boolean,
        ["has"] = TypeFamily.Boolean,
        ["can"] = TypeFamily.Boolean,
    }.ToFrozenDictionary();

    /// <summary>Chooses a type.</summary>
    /// <param name="name">Column name.</param>
    /// <param name="types">Types of the source, most common first.</param>
    /// <returns>The first type of the wanted kind, or a text type.</returns>
    internal static string For(string name, IReadOnlyList<string> types)
    {
        var words = Words(name);
        var family = TypeFamily.Text;
        if (words.Length != 0 && !Endings.TryGetValue(words[^1], out family) && (words.Length == 1 || !Starts.TryGetValue(words[0], out family)))
        {
            family = TypeFamily.Text;
        }

        return First(types, family) ?? First(types, TypeFamily.Text) ?? (types.Count == 0 ? string.Empty : types[0]);
    }

    /// <summary>Finds the first type of a kind.</summary>
    /// <param name="types">Types.</param>
    /// <param name="family">Kind.</param>
    /// <returns>The type, or null.</returns>
    private static string? First(IReadOnlyList<string> types, TypeFamily family)
    {
        foreach (var type in types)
        {
            if (TypeMeaning.Shape(type).Family == family)
            {
                return type;
            }
        }

        return null;
    }

    /// <summary>Splits a name at underscores, spaces and capital letters.</summary>
    /// <param name="name">Column name.</param>
    /// <returns>Lower case words.</returns>
    private static string[] Words(string name)
    {
        var text = new StringBuilder(name.Length);
        for (var index = 0; index < name.Length; index++)
        {
            if (index != 0 && char.IsUpper(name[index]) && !char.IsUpper(name[index - 1]))
            {
                _ = text.Append(' ');
            }

            _ = text.Append(char.ToLowerInvariant(name[index]));
        }

        return text.ToString().Split(Separators, StringSplitOptions.RemoveEmptyEntries);
    }
}
