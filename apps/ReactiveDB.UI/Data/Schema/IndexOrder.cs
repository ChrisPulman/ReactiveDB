// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Reads the order of the parts of a stored index from its statement, because a table model lists the columns without it.</summary>
internal static class IndexOrder
{
    /// <summary>Characters that sources add around names and expressions.</summary>
    private const string Added = "()[]\"`";

    /// <summary>Adds the stored order to the parts that name none.</summary>
    /// <param name="index">Index.</param>
    /// <param name="renamed">Columns that got another name after the statement was stored, or null.</param>
    /// <returns>The parts with their order.</returns>
    internal static IReadOnlyList<string> Read(IndexModel index, SqlRename? renamed = null)
    {
        var orders = Stored(index.Definition, renamed);
        return orders.Count == 0 ? index.Parts : SqlList.Map(index.Parts, part => part + Find(orders, part));
    }

    /// <summary>Marks the parts whose stored order was removed, which would come back otherwise.</summary>
    /// <param name="stored">Stored index, or null for a new one.</param>
    /// <param name="parts">Requested parts.</param>
    /// <returns>The parts, with an order where the stored one has to change.</returns>
    internal static IReadOnlyList<string> Change(IndexModel? stored, IReadOnlyList<string> parts)
    {
        var orders = Stored(stored?.Definition, null);
        return orders.Count == 0 ? parts : SqlList.Map(parts, part => Find(orders, part).Length == 0 ? part : part + IndexPart.Ascending);
    }

    /// <summary>Finds the stored order of a part that names none.</summary>
    /// <param name="orders">Stored orders.</param>
    /// <param name="part">Column name or expression, optionally with an order.</param>
    /// <returns>The order, starting with a space, or an empty string.</returns>
    private static string Find(Dictionary<string, string> orders, string part) =>
        IndexPart.IsAscending(part) || IndexPart.Parse(part).Direction.Length != 0
            ? string.Empty
            : orders.GetValueOrDefault(Normalize(part), string.Empty);

    /// <summary>Reads the orders of a statement.</summary>
    /// <param name="definition">CREATE INDEX statement, or null.</param>
    /// <param name="renamed">Columns that got another name after the statement was stored, or null.</param>
    /// <returns>Orders that are not the usual one, for each part.</returns>
    private static Dictionary<string, string> Stored(string? definition, SqlRename? renamed)
    {
        var orders = new Dictionary<string, string>(StringComparer.Ordinal);
        var tokens = new SqlTokens(definition);
        var start = -1;
        while (tokens.MoveNext())
        {
            var isOutside = tokens.Depth == 0;
            if (start < 0)
            {
                start = isOutside && tokens.Is("(") ? tokens.End : start;
            }
            else if (isOutside || (tokens.Depth == 1 && tokens.Is(",")))
            {
                Add(orders, definition![start..tokens.Start], renamed);
                start = tokens.End;
                if (isOutside)
                {
                    break;
                }
            }
        }

        return orders;
    }

    /// <summary>Adds the order of one part.</summary>
    /// <param name="orders">Stored orders.</param>
    /// <param name="term">Part as SQL.</param>
    /// <param name="renamed">Columns that got another name after the statement was stored, or null.</param>
    private static void Add(Dictionary<string, string> orders, string term, SqlRename? renamed)
    {
        var (expression, order) = IndexPart.Parse(renamed?.Part(term) ?? term);
        if (order.Length == 0)
        {
            return;
        }

        orders[Normalize(expression)] = order;
    }

    /// <summary>Removes what sources add to a part when they store it.</summary>
    /// <param name="expression">Column name or expression.</param>
    /// <returns>Comparable text.</returns>
    private static string Normalize(string expression)
    {
        var text = new StringBuilder(expression.Length);
        foreach (var character in expression)
        {
            if (!char.IsWhiteSpace(character) && !Added.Contains(character))
            {
                _ = text.Append(character);
            }
        }

        return text.ToString();
    }
}
