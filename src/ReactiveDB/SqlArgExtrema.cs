// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB;

/// <summary>Names of value-associated extrema.</summary>
internal static class SqlArgExtrema
{
    /// <summary>Names used by the aggregate grammar.</summary>
    internal const string Names = "arg_min|argmin|min_by|arg_max|argmax|max_by|arg_min_null|arg_max_null|arg_min_nulls_last|arg_max_nulls_last";

    /// <summary>Supported names.</summary>
    private static readonly FrozenSet<string> Operations = Names.Split('|').ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Checks whether a function selects an argument at an extreme value.</summary>
    /// <param name="name">Function name.</param>
    /// <returns>Whether supported.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Supports(string name) => Operations.Contains(name);
}
