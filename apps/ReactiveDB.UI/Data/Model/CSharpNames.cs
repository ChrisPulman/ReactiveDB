// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Turns names of tables and columns into C# names.</summary>
internal static class CSharpNames
{
    /// <summary>Members that every record has, or that this generator writes.</summary>
    private static readonly HashSet<string> Reserved =
    [
        "Equals", "GetHashCode", "ToString", "GetType", "MemberwiseClone", "Finalize", "Deconstruct", "PrintMembers", "EqualityContract", "ReferenceEquals", "Clone",
    ];

    /// <summary>Writes a name with a capital letter at the start of each word.</summary>
    /// <param name="name">Name such as customer_id.</param>
    /// <returns>A valid C# name such as CustomerId.</returns>
    internal static string Pascal(string name)
    {
        var result = new StringBuilder(name.Length);
        var isStart = true;
        var isUpper = !name.AsSpan().ContainsAnyInRange('a', 'z');
        foreach (var character in name)
        {
            if (!char.IsLetterOrDigit(character))
            {
                isStart = true;
                continue;
            }

            var rest = isUpper ? char.ToLowerInvariant(character) : character;
            _ = result.Append(isStart ? char.ToUpperInvariant(character) : rest);
            isStart = false;
        }

        if (result.Length == 0 || char.IsDigit(result[0]))
        {
            _ = result.Insert(0, "Value");
        }

        return result.ToString();
    }

    /// <summary>Finds the name of one row of a table with an English name.</summary>
    /// <param name="name">Name such as Customers.</param>
    /// <returns>A name such as Customer, which differs from the table name.</returns>
    internal static string Singular(string name) => name switch
    {
        [.. var start, 'i', 'e', 's'] when start.Length != 0 => $"{start}y",
        [.. var start, 'e', 's'] when start is [.., 'x'] or [.., 's', 's'] or [.., 'c' or 's', 'h'] or [.., not ('a' or 'o'), 'u', 's'] => start,
        [.., 's', 's'] or [.., 'u', 's'] or [.., 'i', 's'] => $"{name}Row",
        [.. var start, 's'] when start.Length != 0 => start,
        _ => $"{name}Row",
    };

    /// <summary>Selects a property name that no other column has.</summary>
    /// <param name="column">Column name.</param>
    /// <param name="used">Names of the record and its properties. The new name is added.</param>
    /// <returns>The property name.</returns>
    internal static string Property(string column, HashSet<string> used)
    {
        var name = Pascal(column);
        name = Reserved.Contains(name) || used.Contains(name) ? $"{name}Value" : name;
        var unique = name;
        for (var number = 1; !used.Add(unique);)
        {
            number++;
            unique = $"{name}{number}";
        }

        return unique;
    }
}
