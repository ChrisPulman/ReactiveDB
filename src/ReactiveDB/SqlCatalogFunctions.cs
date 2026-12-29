// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Catalog search path values.</summary>
internal static class SqlCatalogFunctions
{
    /// <summary>Shared immutable effective search path.</summary>
    internal static readonly IReadOnlyList<string> SearchPath = Array.AsReadOnly([SqlInformation.Schema]);

    /// <summary>Recognizes catalog calls.</summary>
    /// <param name="name">Function name.</param>
    /// <returns>Whether recognized.</returns>
    internal static bool Supports(string name) => name is "CURRENT_DATABASE" or "CURRENT_SCHEMA" or "CURRENT_CATALOG" or "CURRENT_SCHEMAS" or "IN_SEARCH_PATH";

    /// <summary>Recognizes functions that take a bound search path.</summary>
    /// <param name="name">Original function name.</param>
    /// <returns>Whether the binder should capture the current path.</returns>
    internal static bool UsesPath(string name) =>
        name.Equals("CURRENT_SCHEMAS", StringComparison.OrdinalIgnoreCase) || name.Equals("IN_SEARCH_PATH", StringComparison.OrdinalIgnoreCase);

    /// <summary>Resolves standard context names.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Keyword.</param>
    /// <returns>Reader or null.</returns>
    internal static Func<T, object?>? Keyword<T>(string name)
    {
        if (name.Equals("CURRENT_CATALOG", StringComparison.OrdinalIgnoreCase))
        {
            return SqlProjectionReader<T>.Bind(static _ => SqlInformation.Catalog, "VARCHAR");
        }

        return name.Equals("CURRENT_SCHEMA", StringComparison.OrdinalIgnoreCase) ? SqlProjectionReader<T>.Bind(static _ => SqlInformation.Schema, "VARCHAR") : null;
    }

    /// <summary>Returns the effective user schema search path.</summary>
    /// <param name="path">Bound schema names.</param>
    /// <param name="include">Whether implicit schemas are requested.</param>
    /// <returns>Read-only schema names, or null.</returns>
    /// <exception cref="ArgumentException">The argument is not boolean.</exception>
    internal static object? Schemas(IReadOnlyList<string> path, object? include) => include switch
    {
        null => null,
        bool => path,
        _ => throw new ArgumentException("CURRENT_SCHEMAS requires a boolean argument.", nameof(include)),
    };

    /// <summary>Tests membership in the effective catalog search path.</summary>
    /// <param name="path">Bound schema names.</param>
    /// <param name="catalog">Catalog name.</param>
    /// <param name="schema">Schema name.</param>
    /// <param name="activeCatalog">Captured active catalog name.</param>
    /// <returns>Membership, or null when either name is null.</returns>
    /// <exception cref="ArgumentException">A non-null name is not a string.</exception>
    internal static object? InSearchPath(IReadOnlyList<string> path, object? catalog, object? schema, string activeCatalog = SqlInformation.Catalog)
    {
        if (catalog is null || schema is null)
        {
            return null;
        }

        if (catalog is not string catalogName || schema is not string schemaName)
        {
            throw new ArgumentException("IN_SEARCH_PATH requires string arguments.");
        }

        if (catalogName.Equals(activeCatalog, StringComparison.OrdinalIgnoreCase))
        {
            for (var index = 0; index < path.Count; index++)
            {
                if (schemaName.Equals(path[index], StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
