// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks native catalog source normalization boundaries.</summary>
public sealed class SqlNativeSourceBindingTests
{
    /// <summary>Normalizes supported empty calls in source positions.</summary>
    /// <param name="sql">Original statement.</param>
    /// <param name="expected">Normalized statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT * FROM reactivedb_schemas()", "SELECT * FROM information_schema.reactivedb_schemas")]
    [Arguments("SELECT * JOIN reactivedb_tables ( \t ) t", "SELECT * JOIN information_schema.reactivedb_tables t")]
    [Arguments("SELECT * from\nreactivedb_columns(\n)", "SELECT * from information_schema.reactivedb_columns")]
    [Arguments("SELECT * FrOm ReAcTiVeDb_ScHeMaS()", "SELECT * FrOm information_schema.reactivedb_ScHeMaS")]
    [Arguments("FROM reactivedb_tables() JOIN reactivedb_columns()", "FROM information_schema.reactivedb_tables JOIN information_schema.reactivedb_columns")]
    [Arguments("FROM PrAgMa_PlAtFoRm()", "FROM information_schema.reactivedb_PrAgMa_PlAtFoRm")]
    public async Task RewritesEmptySources(string sql, string expected)
    {
        var prepared = SqlInformation.PrepareNative(sql, static _ => throw new InvalidOperationException());
        await Assert.That(prepared.Sql).IsEqualTo(expected);
    }

    /// <summary>Preserves quoted text and expressions outside supported source calls.</summary>
    /// <param name="sql">Statement to preserve.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT struct_extract({item: MAP {'k': [3,4]}}, 'item')['k'][1] FROM sensor_readings")]
    [Arguments("SELECT 'FROM reactivedb_schemas()'")]
    [Arguments("SELECT 'a'' FROM reactivedb_schemas()'")]
    [Arguments("SELECT \"FROM reactivedb_schemas()\"")]
    [Arguments("SELECT \"a\"\" FROM reactivedb_schemas()\"")]
    [Arguments("SELECT `FROM reactivedb_schemas()`")]
    [Arguments("SELECT `a`` FROM reactivedb_schemas()`")]
    [Arguments("SELECT [FROM reactivedb_schemas()]")]
    [Arguments("SELECT [a]] FROM reactivedb_schemas()]")]
    [Arguments("SELECT * FROM reactivedb_schemas(1)")]
    [Arguments("SELECT * JOIN reactivedb_schemas('x')")]
    [Arguments("SELECT * FROM reactivedb_unknown()")]
    [Arguments("SELECT * FROM reactivedb_schemas_extra()")]
    [Arguments("SELECT * FROM xreactivedb_schemas()")]
    [Arguments("SELECT * FROM main.reactivedb_schemas()")]
    [Arguments("SELECT reactivedb_schemas()")]
    [Arguments("SELECT * FROMreactivedb_schemas()")]
    public async Task PreservesOtherText(string sql)
    {
        var prepared = SqlInformation.PrepareNative(sql, static _ => throw new InvalidOperationException());
        await Assert.That(prepared.Sql).IsEqualTo(sql);
    }
}
