// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Validates permanent macro catalog identities during recovery.</summary>
public sealed class SqlMacroSchemaEntryTests
{
    /// <summary>Fixture schema.</summary>
    private const string Sales = "sales";

    /// <summary>Legacy and qualified definitions retain their canonical catalog keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RestoresMainAndUserSchemaMacros()
    {
        var definitions = SqlDefinitions.Empty with { Schemas = SqlDefinitions.Empty.Schemas.Add(Sales) };
        definitions = Read(definitions, "m", "CREATE MACRO m(x) AS x");
        definitions = Read(definitions, SqlSchemaNames.Key(Sales, "m"), "CREATE MACRO sales.m(x) AS x");
        const int expected = 2;
        await Assert.That(definitions.Macros.Count).IsEqualTo(expected);
        await Assert.That(definitions.Macros["m"].Definition).IsEqualTo("CREATE MACRO m(x) AS x");
        await Assert.That(definitions.Macros[SqlSchemaNames.Key(Sales, "m")].Name).IsEqualTo("m");
    }

    /// <summary>Keys cannot redirect a stored definition or introduce a missing schema.</summary>
    /// <param name="key">Stored key.</param>
    /// <param name="definition">Stored creation text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("other", "CREATE MACRO m(x) AS x")]
    [Arguments("sales⁀m", "CREATE MACRO m(x) AS x")]
    [Arguments("m", "CREATE MACRO sales.m(x) AS x")]
    [Arguments("m", "CREATE MACRO temp.m(x) AS x")]
    [Arguments("missing⁀m", "CREATE MACRO missing.m(x) AS x")]
    [Arguments("temp⁀m", "CREATE MACRO m(x) AS x")]
    public async Task RejectsInconsistentEntries(string key, string definition)
    {
        var definitions = SqlDefinitions.Empty with { Schemas = SqlDefinitions.Empty.Schemas.Add(Sales) };
        _ = await Assert.That(() => Read(definitions, key, definition)).Throws<InvalidDataException>();
    }

    /// <summary>Recovery only accepts persistent macro creation entries.</summary>
    /// <param name="text">Invalid stored statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DROP MACRO m")]
    [Arguments("CREATE TEMP MACRO m(x) AS x")]
    [Arguments("SELECT 1")]
    public async Task RejectsInvalidDefinitions(string text) =>
        await Assert.That(() => Read(SqlDefinitions.Empty, "m", text)).Throws<FormatException>();

    /// <summary>Schema removal can precede removal of its macros in a journal batch.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RemovesMacroAfterItsSchema()
    {
        var definitions = SqlDefinitions.Empty with { Schemas = SqlDefinitions.Empty.Schemas.Add(Sales) };
        var key = SqlSchemaNames.Key(Sales, "m");
        definitions = Read(definitions, key, "CREATE MACRO sales.m(x) AS x");
        definitions = definitions with { Schemas = definitions.Schemas.Remove(Sales) };
        using var entry = JsonDocument.Parse(JsonSerializer.Serialize(new[] { SqlDefinitions.MacroEntry, key }));
        await Assert.That(definitions.Read(entry.RootElement).Macros.IsEmpty).IsTrue();
    }

    /// <summary>Builds a persisted entry without retaining JSON storage.</summary>
    /// <param name="definitions">Current definitions.</param>
    /// <param name="key">Stored key.</param>
    /// <param name="definition">Stored creation text.</param>
    /// <returns>Recovered definitions.</returns>
    private static SqlDefinitions Read(SqlDefinitions definitions, string key, string definition)
    {
        using var entry = JsonDocument.Parse(JsonSerializer.Serialize(new[] { SqlDefinitions.MacroEntry, key, definition }));
        return definitions.Read(entry.RootElement);
    }
}
