// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Checks literal catalog identifiers before an adapter acquires a provider connection.</summary>
internal static class RelationalCatalog
{
    /// <summary>Rejects names that cannot be represented as a single catalog identifier.</summary>
    /// <param name="name">Table, index, or schema name.</param>
    /// <param name="parameter">Argument supplied by the caller.</param>
    /// <exception cref="ArgumentException">The name is blank or contains a null character.</exception>
    internal static void Validate(string name, [CallerArgumentExpression(nameof(name))] string? parameter = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name, parameter);
        if (name.Contains('\0'))
        {
            throw new ArgumentException("Catalog names cannot contain a null character.", parameter);
        }
    }
}
