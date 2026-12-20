// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Typed prepared composite arguments preserve values across executions.</summary>
public sealed class SqlPreparedCompositeTests
{
    /// <summary>Original converted integer value.</summary>
    private const int OriginalValue = 7;

    /// <summary>Replacement integer value.</summary>
    private const int ReplacementValue = 9;

    /// <summary>First projected list element alias.</summary>
    private const string First = "first";

    /// <summary>Converts list elements and preserves null list entries and arguments.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task IntegerLists()
    {
        var database = new Database();
        await database.ExecuteSqlAsync("PREPARE list_echo (INTEGER[]) AS SELECT $1 AS items, $1[1] AS first, $1[2] AS second", default);
        var first = await database.Current.QuerySql("EXECUTE list_echo(['7', NULL])", default).SingleAsync();
        await Assert.That(first[First]).IsEqualTo(OriginalValue);
        await Assert.That(first["second"]).IsNull();
        var second = await database.Current.QuerySql("EXECUTE list_echo([9, 8])", default).SingleAsync();
        await Assert.That(second[First]).IsEqualTo(ReplacementValue);
        await Assert.That(first[First]).IsEqualTo(OriginalValue);
        var missing = await database.Current.QuerySql("EXECUTE list_echo(NULL)", default).SingleAsync();
        await Assert.That(missing["items"]).IsNull();
        await Assert.That(missing[First]).IsNull();
    }

    /// <summary>Converts struct fields and preserves null structures and child fields.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Structures()
    {
        var database = new Database();
        await database.ExecuteSqlAsync("PREPARE struct_echo (STRUCT(a INTEGER, b VARCHAR)) AS SELECT $1 AS value, struct_extract($1, 'a') AS a, struct_extract($1, 'b') AS b", default);
        var first = await database.Current.QuerySql("EXECUTE struct_echo(struct_pack(a := '7', b := NULL))", default).SingleAsync();
        await Assert.That(first["a"]).IsEqualTo(OriginalValue);
        await Assert.That(first["b"]).IsNull();
        var second = await database.Current.QuerySql("EXECUTE struct_echo(struct_pack(a := 9, b := 'next'))", default).SingleAsync();
        await Assert.That(second["a"]).IsEqualTo(ReplacementValue);
        await Assert.That(second["b"]).IsEqualTo("next");
        await Assert.That(first["a"]).IsEqualTo(OriginalValue);
        var missing = await database.Current.QuerySql("EXECUTE struct_echo(NULL)", default).SingleAsync();
        await Assert.That(missing["value"]).IsNull();
        await Assert.That(missing["a"]).IsNull();
    }

    /// <summary>Invalid child conversion fails without preventing later valid execution.</summary>
    /// <param name="declaration">Declared composite type.</param>
    /// <param name="invalid">Invalid SQL value.</param>
    /// <param name="valid">Valid SQL value.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("INTEGER[]", "['not-an-integer']", "[1]")]
    [Arguments("STRUCT(a INTEGER)", "struct_pack(a := 'not-an-integer')", "struct_pack(a := 1)")]
    public async Task RejectsInvalidChildren(string declaration, string invalid, string valid)
    {
        var database = new Database();
        await database.ExecuteSqlAsync($"PREPARE composite_echo ({declaration}) AS SELECT $1 AS value", default);
        await Assert.That(async () => await database.Current.QuerySql($"EXECUTE composite_echo({invalid})", default).SingleAsync()).Throws<FormatException>();
        var row = await database.Current.QuerySql($"EXECUTE composite_echo({valid})", default).SingleAsync();
        await Assert.That(row["value"]).IsNotNull();
    }
}
