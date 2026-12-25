// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Orders the tables of a question so that each one is connected with an earlier one.</summary>
internal static class JoinPlan
{
    /// <summary>Orders the tables. The largest one comes first when only matching rows are kept, because the others are then kept in memory.</summary>
    /// <param name="question">Question.</param>
    /// <param name="tables">Definitions by the names within the question.</param>
    /// <returns>Tables with the links to the ones before them.</returns>
    /// <exception cref="ArgumentException">A table is not connected with the others.</exception>
    internal static List<QuestionTable> Order(Question question, IReadOnlyDictionary<string, TableModel> tables)
    {
        var waiting = new List<QuestionTable>(question.Tables);
        if (waiting.Exists(static table => table.KeepsAll))
        {
            return waiting;
        }

        var first = Largest(waiting, tables);
        var result = new List<QuestionTable>(waiting.Count) { first with { Links = [] } };
        _ = waiting.Remove(first);
        while (waiting.Count != 0)
        {
            var next = Next(question, waiting, result);
            _ = waiting.Remove(waiting.Find(table => table.Alias == next.Alias)!);
            result.Add(next);
        }

        return result;
    }

    /// <summary>Finds the table with the most rows.</summary>
    /// <param name="candidates">Tables.</param>
    /// <param name="tables">Definitions.</param>
    /// <returns>The first of the largest tables.</returns>
    private static QuestionTable Largest(List<QuestionTable> candidates, IReadOnlyDictionary<string, TableModel> tables)
    {
        var result = candidates[0];
        foreach (var candidate in candidates)
        {
            if (Rows(candidate, tables) > Rows(result, tables))
            {
                result = candidate;
            }
        }

        return result;
    }

    /// <summary>Gets the number of rows from the catalog.</summary>
    /// <param name="table">Table.</param>
    /// <param name="tables">Definitions.</param>
    /// <returns>The number, or zero when it is unknown.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static long Rows(QuestionTable table, IReadOnlyDictionary<string, TableModel> tables) => tables.GetValueOrDefault(table.Alias)?.Rows ?? 0;

    /// <summary>Finds the next table with a link to one that is already placed.</summary>
    /// <param name="question">Question.</param>
    /// <param name="waiting">Tables without a place.</param>
    /// <param name="placed">Tables with a place.</param>
    /// <returns>The table with all links to placed tables.</returns>
    /// <exception cref="ArgumentException">No table is connected.</exception>
    private static QuestionTable Next(Question question, List<QuestionTable> waiting, List<QuestionTable> placed)
    {
        foreach (var table in waiting)
        {
            var links = Links(question, table, placed);
            if (links.Count != 0)
            {
                return table with { Links = links };
            }
        }

        throw new ArgumentException($"Choose the columns that connect {waiting[0].Name} with the other tables.");
    }

    /// <summary>Lists the links between a table and those with a place, whichever of the two owns them.</summary>
    /// <param name="question">Question.</param>
    /// <param name="table">Table without a place.</param>
    /// <param name="placed">Tables with a place.</param>
    /// <returns>Links that belong to the table.</returns>
    private static List<QuestionLink> Links(Question question, QuestionTable table, List<QuestionTable> placed)
    {
        var result = new List<QuestionLink>();
        foreach (var link in question.Table(table.Alias)!.Links)
        {
            if (placed.Exists(other => other.Alias == link.Left.Table))
            {
                result.Add(link);
            }
        }

        foreach (var other in placed)
        {
            foreach (var link in question.Table(other.Alias)!.Links)
            {
                if (link.Left.Table == table.Alias)
                {
                    result.Add(new(new(other.Alias, link.Column), link.Left.Name));
                }
            }
        }

        return result;
    }
}
