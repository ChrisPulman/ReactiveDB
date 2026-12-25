// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Finds rows with the key of an earlier row, so that they can be listed instead of stopping the import.</summary>
internal sealed class RepeatedKeys
{
    /// <summary>Separator between the values of a key with several columns.</summary>
    private const char Separator = '\u001f';

    /// <summary>Positions of the columns of each key, with the keys that were seen.</summary>
    private readonly List<(int[] Positions, HashSet<object> Seen)> _keys = [];

    /// <summary>Converted columns.</summary>
    private readonly ImportColumn[] _columns;

    /// <summary>Initializes a new instance of the <see cref="RepeatedKeys"/> class.</summary>
    /// <param name="plan">Import that leaves out rows with a problem.</param>
    internal RepeatedKeys(ImportPlan plan)
    {
        _columns = plan.Included;
        var keys = plan.Table?.Keys ?? [new(null, true, plan.Key)];
        foreach (var key in keys)
        {
            var positions = Array.ConvertAll([.. key.Columns], name => Array.FindIndex(_columns, column => column.Name == name));
            if (positions.Length != 0 && Array.TrueForAll(positions, static position => position >= 0))
            {
                _keys.Add((positions, []));
            }
        }
    }

    /// <summary>Checks and remembers the keys of a row.</summary>
    /// <param name="number">Row number.</param>
    /// <param name="values">Converted values.</param>
    /// <returns>The problem, or null.</returns>
    internal ImportProblem? Find(long number, object?[] values)
    {
        foreach (var (positions, seen) in _keys)
        {
            if (KeyOf(positions, values) is not { } key || seen.Add(key))
            {
                continue;
            }

            var names = Array.ConvertAll(positions, position => _columns[position].Source);
            var texts = Array.ConvertAll(positions, position => CellText.Format(values[position]!));
            return new(number, string.Join(", ", names), string.Join(", ", texts), "An earlier row has the same key.");
        }

        return null;
    }

    /// <summary>Creates a value that is equal for equal keys.</summary>
    /// <param name="positions">Positions of the key columns.</param>
    /// <param name="values">Converted values.</param>
    /// <returns>The key, or null when a value is missing, which a unique constraint never compares.</returns>
    private static object? KeyOf(int[] positions, object?[] values)
    {
        if (Array.Exists(positions, position => values[position] is null))
        {
            return null;
        }

        return positions is [var single] && values[single] is not byte[]
            ? values[single]
            : string.Join(Separator, Array.ConvertAll(positions, position => CellText.Format(values[position]!)));
    }
}
