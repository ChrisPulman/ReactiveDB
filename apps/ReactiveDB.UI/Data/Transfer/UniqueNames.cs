// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Makes names different from each other, because files and tables cannot hold two columns of one name.</summary>
internal static class UniqueNames
{
    /// <summary>Numbers repeated names.</summary>
    /// <param name="names">Names.</param>
    /// <returns>Names that differ regardless of case.</returns>
    internal static string[] For(IReadOnlyList<string> names)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new string[names.Count];
        for (var index = 0; index < result.Length; index++)
        {
            result[index] = Add(used, names[index].Length == 0 ? "column" : names[index]);
        }

        return result;
    }

    /// <summary>Adds a name, with a number when it is taken.</summary>
    /// <param name="used">Names in use.</param>
    /// <param name="name">Wanted name.</param>
    /// <param name="limit">Largest number of characters.</param>
    /// <returns>The added name.</returns>
    internal static string Add(HashSet<string> used, string name, int limit = int.MaxValue)
    {
        var result = name.Length > limit ? name[..limit] : name;
        for (var number = 2; !used.Add(result); number++)
        {
            var ending = $"_{number.ToString(CultureInfo.InvariantCulture)}";
            result = (name.Length + ending.Length > limit ? name[..(limit - ending.Length)] : name) + ending;
        }

        return result;
    }
}
