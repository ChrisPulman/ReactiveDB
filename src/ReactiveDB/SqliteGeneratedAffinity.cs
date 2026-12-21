// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Applies column storage affinity to virtual generated values.</summary>
internal static class SqliteGeneratedAffinity
{
    /// <summary>Converts an evaluated SQLite value using its generated column affinity.</summary>
    /// <param name="value">An integer, real, text, blob, or null value.</param>
    /// <param name="affinity">The declared column affinity.</param>
    /// <returns>The converted value, retaining nonconvertible storage classes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static object? Apply(object? value, SqliteAffinity affinity) => SqliteDdlDefault.Apply(value, affinity);
}
