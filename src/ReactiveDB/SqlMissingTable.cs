// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reports a relation that the catalog does not contain.</summary>
internal static class SqlMissingTable
{
    /// <summary>Creates the error for a missing table or view.</summary>
    /// <param name="key">The catalog key that was requested.</param>
    /// <returns>An error that names the relation as it was written.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static KeyNotFoundException Create(string key) => new($"Unknown table '{SqlSchemaNames.Display(key)}'.");
}
