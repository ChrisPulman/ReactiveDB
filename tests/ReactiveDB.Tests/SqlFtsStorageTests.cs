// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks malformed persisted full-text index definitions during table recovery.</summary>
public sealed class SqlFtsStorageTests
{
    /// <summary>A complete supported full-text definition.</summary>
    private const string Valid = """{"$fts":1,"key":"id","fields":["body"],"version":1,"lower":true,"strip":false}""";

    /// <summary>Rejects malformed tagged full-text index metadata.</summary>
    /// <param name="definition">Malformed stored definition.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("""{"$fts":2,"key":"id","fields":["body"],"version":1,"lower":true,"strip":false}""")]
    [Arguments("""{"$fts":1,"key":"id","fields":["body"],"version":2,"lower":true,"strip":false}""")]
    [Arguments("""{"$fts":1,"key":"id","fields":[],"version":1,"lower":true,"strip":false}""")]
    [Arguments("""{"$fts":1,"key":"id","fields":["body","body"],"version":1,"lower":true,"strip":false}""")]
    [Arguments("""{"$fts":1,"key":"missing","fields":["body"],"version":1,"lower":true,"strip":false}""")]
    [Arguments("""{"$fts":1,"key":"id","fields":["missing"],"version":1,"lower":true,"strip":false}""")]
    [Arguments("""{"$fts":1,"key":"id","fields":["body"],"version":1,"lower":"true","strip":false}""")]
    [Arguments("""{"$fts":1,"key":"id","fields":["body"],"version":1,"lower":true}""")]
    [Arguments("""{"$fts":1,"key":"id","fields":["body"],"version":1,"lower":true,"strip":false,"unknown":0}""")]
    [Arguments("""{"$fts":1,"key":"id","fields":["body"],"version":1,"lower":true,"strip":false,"key":"id"}""")]
    [Arguments("""{"$fts":1,"key":"id","fields":["body"],"version":"1","lower":true,"strip":false}""")]
    [Arguments("""{"$fts":1,"key":"id","fields":["body"],"version":1.2,"lower":true,"strip":false}""")]
    [Arguments("""{"$fts":1,"key":2,"fields":["body"],"version":1,"lower":true,"strip":false}""")]
    [Arguments("""{"$fts":1,"key":"id","fields":2,"version":1,"lower":true,"strip":false}""")]
    [Arguments("""{"$fts":1,"key":"id","fields":[2],"version":1,"lower":true,"strip":false}""")]
    [Arguments("""{"$fts":1,"key":"id","fields":["body"],"version":1,"lower":true,"strip":123}""")]
    [Arguments("""{"$fts":1,"key":" ","fields":["body"],"version":1,"lower":true,"strip":false}""")]
    [Arguments("""{"$fts":1,"key":"id","fields":[" "],"version":1,"lower":true,"strip":false}""")]
    public async Task RejectsMalformedDefinition(string definition)
    {
        using var entry = JsonDocument.Parse($"""["fixture","id INTEGER PRIMARY KEY, body VARCHAR",0,[],[{definition}]]""");
        await Assert.That(() => SqlTableStorage.Read(entry.RootElement, false, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects repeated full-text definitions in a single stored table.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsDuplicateDefinitions()
    {
        using var entry = JsonDocument.Parse($"""["fixture","id INTEGER PRIMARY KEY, body VARCHAR",0,[],[{Valid},{Valid}]]""");
        await Assert.That(() => SqlTableStorage.Read(entry.RootElement, false, CancellationToken.None)).Throws<InvalidDataException>();
    }
}
