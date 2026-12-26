// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reconciles validated map key and value declarations recursively.</summary>
internal static class SqlSetMap
{
    /// <summary>Recognizes map declarations, including collections of maps.</summary>
    /// <param name="type">Validated SQL declaration.</param>
    /// <returns>Whether the leaf declaration is a map.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsMap(string type) => type.StartsWith("MAP", StringComparison.OrdinalIgnoreCase);

    /// <summary>Combines the key and value children of two known map declarations.</summary>
    /// <param name="left">Validated left map declaration without collection suffixes.</param>
    /// <param name="right">Validated right map declaration without collection suffixes.</param>
    /// <param name="merge">Rule for each key and value child.</param>
    /// <returns>The canonical common map declaration, or null for incompatible children.</returns>
    internal static string? Common(string left, string right, Func<string, string, string?> merge)
    {
        var leftParts = SqlGrammar.Split(left[(left.IndexOf('(') + 1)..^1]);
        var rightParts = SqlGrammar.Split(right[(right.IndexOf('(') + 1)..^1]);
        var key = merge(leftParts[0], rightParts[0]);
        if (key is null)
        {
            return null;
        }

        var value = merge(leftParts[1], rightParts[1]);
        return value is null ? null : $"MAP({key}, {value})";
    }
}
