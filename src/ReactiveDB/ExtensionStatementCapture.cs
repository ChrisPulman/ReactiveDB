// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Retains one activation boundary for metadata and scalar services.</summary>
internal sealed class ExtensionStatementCapture
{
    /// <summary>Projects sanitized metadata only when a relation requests it.</summary>
    private readonly Lazy<SqlExtensionCatalog> _catalog;

    /// <summary>Initializes a new instance of the <see cref="ExtensionStatementCapture"/> class.</summary>
    /// <param name="bindings">Captured spatial service.</param>
    /// <param name="catalog">Captured metadata projection.</param>
    internal ExtensionStatementCapture(SqlStatementBindings? bindings, Func<ImmutableArray<ExtensionCatalogRow>> catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        Bindings = bindings;
        _catalog = new(() => new(catalog()));
    }

    /// <summary>Gets the immutable service captured at statement creation.</summary>
    internal SqlStatementBindings? Bindings { get; }

    /// <summary>Gets the sanitized relation captured at the same boundary.</summary>
    internal SqlExtensionCatalog Catalog => _catalog.Value;

    /// <summary>Checks whether a captured extension reads a stored object.</summary>
    /// <param name="stored">Stored object.</param>
    /// <returns>Whether the object is available.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool Reads(ExtensionObject stored) => Catalog.Reads(stored);
}
