// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Checks composition of table and scalar statement bindings.</summary>
public sealed class ApplicationTableBundleTests
{
    /// <summary>Registered source name.</summary>
    private const string FunctionName = "app_items";

    /// <summary>Table services combine with spatial and scalar capabilities in either order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TableBindingsRetainOtherCapabilities()
    {
        var function = new ApplicationTableFunction(FunctionName, [], [new("id", typeof(int))], Read);
        var tables = ImmutableDictionary.Create<string, ApplicationTableFunction>(StringComparer.OrdinalIgnoreCase).Add(function.Name, function);
        var table = SqlStatementBindings.ForTables(tables);
        var spatial = new SqlStatementBindings();
        var scalarFunction = new BoundScalarFunction([], typeof(int), static (_, _) => 1, ScalarNullHandling.Strict, ScalarVolatility.Immutable);
        var scalars = ImmutableDictionary.Create<string, BoundScalarFunction>(StringComparer.OrdinalIgnoreCase).Add("app_one", scalarFunction);
        var scalar = new SqlStatementBindings(false, scalars);

        await Assert.That(table.HasScalars).IsFalse();
        await Assert.That(spatial.HasScalars).IsTrue();
        await Assert.That(scalar.HasScalars).IsTrue();

        var tableThenSpatial = SqlStatementBindings.Combine([table, spatial])!;
        var spatialThenTable = SqlStatementBindings.Combine([spatial, table])!;
        var tableThenScalar = SqlStatementBindings.Combine([table, scalar])!;
        await Assert.That(tableThenSpatial.HasScalars).IsTrue();
        await Assert.That(spatialThenTable.HasScalars).IsTrue();
        await Assert.That(tableThenScalar.HasScalars).IsTrue();
        await Assert.That(tableThenSpatial.Tables.ContainsKey("APP_ITEMS")).IsTrue();
        await Assert.That(spatialThenTable.Tables.ContainsKey(FunctionName)).IsTrue();
        await Assert.That(tableThenScalar.Tables.ContainsKey(FunctionName)).IsTrue();
    }

    /// <summary>Returns an empty sequence of table batches.</summary>
    /// <param name="scan">Scan information.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>An empty batch sequence.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static IAsyncEnumerable<IReadOnlyList<object?[]>> Read(ApplicationTableScan scan, CancellationToken token) =>
        Array.Empty<IReadOnlyList<object?[]>>().ToAsyncEnumerable();
}
