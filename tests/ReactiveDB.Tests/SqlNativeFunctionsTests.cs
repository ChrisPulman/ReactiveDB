// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks captured function catalog macro overloads.</summary>
public sealed class SqlNativeFunctionsTests
{
    /// <summary>Lists scalar, table, overloaded and temporary macros.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MacroKinds()
    {
        var database = new Database();
        await SetupAsync(database, "CREATE MACRO catalog_scalar(x) AS x, (x, y) AS x + y; "
            + "CREATE MACRO catalog_table(x) AS TABLE SELECT x; CREATE TEMP MACRO catalog_temp() AS 42");
        await Assert.That(await ReadAsync(
            database.Current,
            "SELECT function_type FROM reactivedb_functions() WHERE function_name = 'catalog_scalar' ORDER BY function_oid")).IsEqualTo("macro,macro");
        await Assert.That(await ReadAsync(
            database.Current,
            "SELECT function_type FROM reactivedb_functions() WHERE function_name = 'catalog_table'")).IsEqualTo("table_macro");
        await Assert.That(await ReadAsync(
            database.Current,
            "SELECT schema_name FROM reactivedb_functions() WHERE function_name = 'catalog_temp'")).IsEqualTo("temp");
        await Assert.That(await ReadAsync(
            database.Current,
            "SELECT macro_definition FROM reactivedb_functions() WHERE function_name = 'catalog_temp'")).IsEqualTo("42");
    }

    /// <summary>Removal updates current metadata while captured snapshots retain definitions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CapturedMacros()
    {
        var database = new Database();
        await SetupAsync(database, "CREATE MACRO catalog_saved(x INTEGER) AS x");
        var captured = database.Current;
        await SetupAsync(database, "DROP MACRO catalog_saved");
        const string query = "SELECT count(*) FROM reactivedb_functions() WHERE function_name = 'catalog_saved'";
        await Assert.That(await ReadAsync(captured, query)).IsEqualTo("1");
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo("0");
    }
}
