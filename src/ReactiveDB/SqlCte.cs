// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>One local definition and its links within a recursive WITH clause.</summary>
/// <param name="header">Parsed name and modifiers.</param>
/// <param name="body">Query text.</param>
internal sealed class SqlCte(GroupCollection header, string body)
{
    /// <summary>Local definitions supplying this input.</summary>
    private readonly List<SqlCte> _inputs = [];

    /// <summary>Local definitions consuming this input.</summary>
    private readonly List<SqlCte> _users = [];

    /// <summary>Gets the parsed name and modifiers.</summary>
    internal GroupCollection Header => header;

    /// <summary>Gets the defining query.</summary>
    internal string Body => body;

    /// <summary>Gets the local relation name.</summary>
    internal string Name => header["name"].Value;

    /// <summary>Splits a recursive body at the last top-level union preceding a recursive input.</summary>
    /// <param name="text">Query body.</param>
    /// <param name="before">Offset of the first recursive input.</param>
    /// <returns>Seed, step and duplicate policy.</returns>
    /// <exception cref="FormatException">Invalid recursion operator.</exception>
    internal static (string Anchor, string Step, bool All) Split(string text, int before)
    {
        var (start, length, tail) = SqlCompound.Locate(text, before);
        if (start < 0 || tail != text.Length || !text.AsSpan(start, length).StartsWith("UNION", StringComparison.OrdinalIgnoreCase)
            || text.AsSpan(start, length).EndsWith("NAME", StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException("A recursive definition requires a seed and a step separated by UNION or UNION ALL.");
        }

        return (text[..start], text[(start + length)..], length > "UNION".Length);
    }

    /// <summary>Groups cycles by two iterative graph traversals, dependencies first.</summary>
    /// <param name="definitions">Local definitions in declaration order.</param>
    /// <returns>Strongly connected groups.</returns>
    internal static IEnumerable<List<SqlCte>> Groups(List<SqlCte> definitions)
    {
        Connect(definitions);
        var order = FinishOrder(definitions);
        var visited = new HashSet<SqlCte>();
        var pending = new Stack<SqlCte>();
        while (order.TryPop(out var root))
        {
            if (!visited.Add(root))
            {
                continue;
            }

            var group = new List<SqlCte>();
            pending.Push(root);
            while (pending.TryPop(out var item))
            {
                group.Add(item);
                foreach (var input in item._inputs)
                {
                    if (visited.Add(input))
                    {
                        pending.Push(input);
                    }
                }
            }

            yield return group;
        }
    }

    /// <summary>Links definitions to their local inputs and consumers.</summary>
    /// <param name="definitions">Parsed definitions.</param>
    private static void Connect(List<SqlCte> definitions)
    {
        var names = new Dictionary<string, SqlCte>(definitions.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var item in definitions)
        {
            names.Add(item.Name, item);
        }

        foreach (var item in definitions)
        {
            var matches = SqlNesting.Sources(item.Body);
            for (var index = 0; index < matches.Count; index++)
            {
                if (!names.TryGetValue(matches[index].Groups["source"].Value, out var input))
                {
                    continue;
                }

                item._inputs.Add(input);
                input._users.Add(item);
            }
        }
    }

    /// <summary>Traverses consumer links in postorder without using the call stack.</summary>
    /// <param name="definitions">Named inputs.</param>
    /// <returns>Sources before dependent groups.</returns>
    private static Stack<SqlCte> FinishOrder(List<SqlCte> definitions)
    {
        var order = new Stack<SqlCte>(definitions.Count);
        var visited = new HashSet<SqlCte>();
        var pending = new Stack<(SqlCte Item, bool Exit)>();
        for (var index = definitions.Count - 1; index >= 0; index--)
        {
            pending.Push((definitions[index], false));
            while (pending.TryPop(out var frame))
            {
                if (frame.Exit)
                {
                    order.Push(frame.Item);
                }
                else if (visited.Add(frame.Item))
                {
                    pending.Push((frame.Item, true));
                    foreach (var user in frame.Item._users)
                    {
                        pending.Push((user, false));
                    }
                }
            }
        }

        return order;
    }
}
