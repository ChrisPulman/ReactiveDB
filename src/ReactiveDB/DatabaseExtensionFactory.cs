// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Roots the built-in spatial implementation in an independent database scope.</summary>
internal static class DatabaseExtensionFactory
{
    /// <summary>Current statically compiled engine and extension contract.</summary>
    private const string Contract = "1.0.0";

    /// <summary>Immutable registration metadata shared without sharing activation state.</summary>
    private static readonly StaticExtensionRegistry<object, SqlStatementBindings> Registry = new(
        [new(
            "spatial",
            Contract,
            (Contract, Contract),
            [],
            ["ST_Point(double,double)", "ST_GeomFromText(varchar)", "ST_AsText(geometry)", "ST_X(geometry)", "ST_Y(geometry)", "ST_GeometryType(geometry)", "ST_IsEmpty(geometry)"],
            ([], [], ["spatial"]),
            static _ => new())]);

    /// <summary>Creates one lifecycle without activating its services.</summary>
    /// <returns>A fresh database extension scope.</returns>
    internal static DatabaseExtensions Create() => new(new(
        Registry,
        Contract,
        static (entry, _) => ValueTask.FromResult(entry.Factory(entry)),
        static _ => ValueTask.CompletedTask));
}
