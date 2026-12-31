// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Queries sanitized extension metadata captured by the caller.</summary>
internal sealed class SqlExtensionCatalog : ISqlSource
{
    /// <summary>Captured immutable descriptors.</summary>
    private readonly ImmutableArray<ExtensionCatalogRow> _rows;

    /// <summary>Initializes a new instance of the <see cref="SqlExtensionCatalog"/> class.</summary>
    /// <param name="rows">Captured metadata.</param>
    /// <exception cref="ArgumentException">The capture is uninitialized.</exception>
    /// <exception cref="ArgumentNullException">A row is null.</exception>
    internal SqlExtensionCatalog(ImmutableArray<ExtensionCatalogRow> rows)
    {
        if (rows.IsDefault)
        {
            throw new ArgumentException("Initialized metadata is required.", nameof(rows));
        }

        foreach (var row in rows)
        {
            ArgumentNullException.ThrowIfNull(row);
        }

        _rows = rows;
    }

    /// <summary>Checks whether an active extension reads a stored object.</summary>
    /// <param name="stored">Stored object.</param>
    /// <returns>Whether the object is available.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool Reads(ExtensionObject stored) => _rows.Any(row => row.Loaded && row.ExtensionName == stored.ExtensionName && stored.Version <= row.StorageVersion);

    /// <inheritdoc/>
    SqlResult ISqlSource.Query(Match statement, SqlCatalog catalog, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(statement);
        ArgumentNullException.ThrowIfNull(catalog.Resolve);
        cancellationToken.ThrowIfCancellationRequested();
        var metadata = new SqlMetadata("extension_name extension_version bundled installed loaded dependencies capabilities minimum_engine_version maximum_engine_version failure_code experimental");
        return metadata.Bind(Rows(), statement, cancellationToken);
    }

    /// <summary>Materializes only public metadata fields.</summary>
    /// <returns>Positional relation records.</returns>
    private IEnumerable<object?[]> Rows()
    {
        foreach (var row in _rows)
        {
            yield return [row.ExtensionName, row.ExtensionVersion, row.Bundled, row.Installed, row.Loaded,
                row.Dependencies, row.Capabilities, row.MinimumEngineVersion, row.MaximumEngineVersion, row.FailureCode.ToString(), row.Experimental];
        }
    }
}
