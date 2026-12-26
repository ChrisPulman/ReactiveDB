// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks strict geometry extension storage envelopes independently of SQL recovery.</summary>
public sealed class GeometryStorageEnvelopeTests
{
    /// <summary>Known little-endian point WKB.</summary>
    private const string PointHex = "0101000000000000000000F03F0000000000000040";

    /// <summary>Decodes a valid exact envelope into the original geometry value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ValidEnvelopeReadsGeometry()
    {
        var bytes = Convert.FromHexString(PointHex);
        var payload = Convert.ToBase64String(bytes);
        var json = $"{{\"\\u0000extension\":\"spatial.geometry\",\"version\":1,\"payload\":\"{payload}\"}}";
        using var document = JsonDocument.Parse(json);
        var value = SqlExtensionStorage.Read(document.RootElement);
        var geometry = await Assert.That(value).IsTypeOf<ManagedGeometry>();
        await Assert.That(Convert.ToHexString(WkbGeometry.Write(geometry!, true, CancellationToken.None))).IsEqualTo(PointHex);
    }

    /// <summary>Rejects malformed envelopes rather than interpreting partial extension values.</summary>
    /// <param name="json">Invalid storage value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("null")]
    [Arguments("[]")]
    [Arguments("1")]
    [Arguments("{}")]
    [Arguments("{\"\\u0000extension\":\"\",\"version\":1,\"payload\":\"\"}")]
    [Arguments("{\"version\":1,\"payload\":\"\"}")]
    [Arguments("{\"\\u0000extension\":\"spatial.geometry\",\"payload\":\"\"}")]
    [Arguments("{\"\\u0000extension\":\"spatial.geometry\",\"version\":1}")]
    [Arguments("{\"\\u0000extension\":null,\"version\":1,\"payload\":\"\"}")]
    [Arguments("{\"\\u0000extension\":\"spatial.geometry\",\"version\":\"1\",\"payload\":\"\"}")]
    [Arguments("{\"\\u0000extension\":\"spatial.geometry\",\"version\":1,\"payload\":false}")]
    [Arguments("{\"\\u0000extension\":\"spatial.geometry\",\"version\":0,\"payload\":\"\"}")]
    [Arguments("{\"\\u0000extension\":\"spatial.geometry\",\"version\":-1,\"payload\":\"\"}")]
    [Arguments("{\"\\u0000extension\":\"spatial.geometry\",\"version\":1.5,\"payload\":\"\"}")]
    [Arguments("{\"\\u0000extension\":\"spatial.geometry\",\"version\":999999999999999999999,\"payload\":\"\"}")]
    [Arguments("{\"\\u0000extension\":\"spatial.geometry\",\"version\":1,\"payload\":\"\",\"extra\":0}")]
    [Arguments("{\"\\u0000extension\":\"spatial.geometry\",\"version\":1,\"version\":1,\"payload\":\"\"}")]
    [Arguments("{\"\\u0000extension\":\"spatial.geometry\",\"version\":1,\"payload\":\"%%%\"}")]
    [Arguments("{\"\\u0000extension\":\"spatial.geometry\",\"version\":1,\"payload\":\"AA==\"}")]
    [Arguments("{\"\\u0000extension\":\"spatial.geometry\",\"version\":1,\"payload\":\"\"}")]
    public async Task InvalidEnvelopeIsRejected(string json)
    {
        using var document = JsonDocument.Parse(json);
        await Assert.That(() => SqlExtensionStorage.Read(document.RootElement)).Throws<InvalidDataException>();
    }

    /// <summary>Keeps the bytes of an unknown identifier or a newer version.</summary>
    /// <param name="name">Stored identifier.</param>
    /// <param name="version">Stored version.</param>
    /// <param name="registered">Supported version of the identifier, if any.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("unknown", 1, null)]
    [Arguments("spatial.geometry", 2, 1)]
    public async Task UnsupportedEnvelopeKeepsBytes(string name, int version, int? registered)
    {
        using var document = JsonDocument.Parse($"{{\"\\u0000extension\":\"{name}\",\"version\":{version},\"payload\":\"AAE=\"}}");
        var value = SqlExtensionStorage.Read(document.RootElement);
        await Assert.That(value).IsEqualTo(new SqlUnavailableValue(name, version, new([0, 1]), registered));
    }
}
