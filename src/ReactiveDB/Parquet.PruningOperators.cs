// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads and writes managed Parquet data.</summary>
public static partial class Parquet
{
    /// <summary>Reverses a comparison when its operands are exchanged.</summary>
    /// <param name="operation">Comparison operator.</param>
    /// <returns>The equivalent operator with operands reversed.</returns>
    private static string ReversePruning(string operation) => operation switch
    {
        "<" => ">",
        ">" => "<",
        "<=" => ">=",
        ">=" => "<=",
        _ => operation,
    };

    /// <summary>Complements a supported comparison operator.</summary>
    /// <param name="operation">Comparison operator.</param>
    /// <returns>The comparison that selects the opposite non-null values.</returns>
    private static string NegatePruning(string operation) => operation switch
    {
        "=" => "!=",
        "<" => ">=",
        ">" => "<=",
        "<=" => ">",
        ">=" => "<",
        _ => "=",
    };
}
