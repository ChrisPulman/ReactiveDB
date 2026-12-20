// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Rejects corrupt persisted packed bit cells.</summary>
public sealed class SqlBitStorageTests
{
    /// <summary>Rejects each malformed header and payload form.</summary>
    /// <param name="json">Malformed cell.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("{\"$bit\":2,\"length\":0,\"bytes\":\"\"}")]
    [Arguments("{\"$bit\":1.5,\"length\":0,\"bytes\":\"\"}")]
    [Arguments("{\"$bit\":4294967296,\"length\":0,\"bytes\":\"\"}")]
    [Arguments("{\"$bit\":1,\"bytes\":\"\"}")]
    [Arguments("{\"$bit\":1,\"length\":\"0\",\"bytes\":\"\"}")]
    [Arguments("{\"$bit\":1,\"length\":4294967296,\"bytes\":\"\"}")]
    [Arguments("{\"$bit\":1,\"length\":-1,\"bytes\":\"\"}")]
    [Arguments("{\"$bit\":1,\"length\":0}")]
    [Arguments("{\"$bit\":1,\"length\":0,\"bytes\":0}")]
    [Arguments("{\"$bit\":1,\"length\":0,\"bytes\":\"!\"}")]
    [Arguments("{\"$bit\":1,\"length\":9,\"bytes\":\"AA==\"}")]
    [Arguments("{\"$bit\":1,\"length\":0,\"bytes\":\"AA==\"}")]
    [Arguments("{\"$bit\":1,\"length\":1,\"bytes\":\"gQ==\"}")]
    public async Task RejectsMalformedCell(string json)
    {
        using var document = JsonDocument.Parse(json);
        var cell = document.RootElement;
        await Assert.That(() => SqlBitStorage.Read(cell, cell.GetProperty(SqlBitStorage.Tag))).Throws<InvalidDataException>();
    }
}
