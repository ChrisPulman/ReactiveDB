// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks numeric JSON interoperability inside COPY nested values.</summary>
public sealed class CopyNestedNumberTests
{
    /// <summary>Integer beyond the exact range of binary double.</summary>
    private const string BigintText = "9007199254740993";

    /// <summary>Largest signed 128-bit integer.</summary>
    private const string HugeText = "170141183460469231731687303715884105727";

    /// <summary>Fixed-point value wider than CLR decimal.</summary>
    private const string DecimalText = "12345678901234567890.123456789012345678";

    /// <summary>Nested SQL declaration for both source and destination.</summary>
    private const string Schema = "(payload STRUCT(b BIGINT, h HUGEINT, d DECIMAL(38,18), flag BOOLEAN, floats DOUBLE[]))";

    /// <summary>BIGINT field name.</summary>
    private const string BigintField = "b";

    /// <summary>HUGEINT field name.</summary>
    private const string HugeField = "h";

    /// <summary>Decimal field name.</summary>
    private const string DecimalField = "d";

    /// <summary>Imports independently authored JSON, writes numeric tokens, and reads them back exactly.</summary>
    /// <param name="arrayMode">Whether COPY writes a JSON array rather than newline-delimited records.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task NestedNumericWireAndRoundTrip(bool arrayMode)
    {
        using var root = new TransferRoot();
        const string input = $$"""{"payload":{"b":{{BigintText}},"h":{{HugeText}},"d":{{DecimalText}},"flag":true,"floats":["NaN","Infinity","-Infinity",1.5]} }""";
        await File.WriteAllTextAsync(root.Combine("input.json"), input);
        _ = await root.ExecuteAsync($"CREATE TABLE source {Schema}");
        _ = await root.ExecuteAsync($"CREATE TABLE restored {Schema}");
        await Assert.That(await root.ExecuteAsync("COPY source FROM 'input.json'")).IsEqualTo(1L);
        var export = arrayMode ? "COPY source TO 'output.json' (ARRAY true)" : "COPY source TO 'output.json'";
        await Assert.That(await root.ExecuteAsync(export)).IsEqualTo(1L);

        var text = await File.ReadAllTextAsync(root.Combine("output.json"));
        using var document = JsonDocument.Parse(text);
        var record = arrayMode ? document.RootElement[0] : document.RootElement;
        var payload = record.GetProperty("payload");
        await Assert.That(payload.GetProperty(BigintField).ValueKind).IsEqualTo(JsonValueKind.Number);
        await Assert.That(payload.GetProperty(BigintField).GetRawText()).IsEqualTo(BigintText);
        await Assert.That(payload.GetProperty(HugeField).ValueKind).IsEqualTo(JsonValueKind.Number);
        await Assert.That(payload.GetProperty(HugeField).GetRawText()).IsEqualTo(HugeText);
        await Assert.That(payload.GetProperty(DecimalField).ValueKind).IsEqualTo(JsonValueKind.Number);
        await Assert.That(payload.GetProperty(DecimalField).GetRawText()).IsEqualTo(DecimalText);
        await Assert.That(payload.GetProperty("flag").GetBoolean()).IsTrue();
        var floats = payload.GetProperty("floats");
        await Assert.That(floats[0].GetString()).IsEqualTo("NaN");
        await Assert.That(floats[1].GetString()).IsEqualTo("Infinity");
        await Assert.That(floats[2].GetString()).IsEqualTo("-Infinity");
        const double finite = 1.5;
        await Assert.That(floats[3].GetDouble()).IsEqualTo(finite);

        await Assert.That(await root.ExecuteAsync("COPY restored FROM 'output.json'")).IsEqualTo(1L);
        const string query = "SELECT payload.b AS b, payload.h::VARCHAR AS h, payload.d::VARCHAR AS d, payload.flag AS flag, "
            + "payload.floats[1] AS nan_value, payload.floats[2] AS positive, payload.floats[3] AS negative, payload.floats[4] AS finite FROM restored";
        var row = await root.Database.Current.QuerySql(query, CancellationToken.None).SingleAsync();
        const long bigint = 9_007_199_254_740_993;
        await Assert.That(row[BigintField]).IsEqualTo(bigint);
        await Assert.That(row[HugeField]).IsEqualTo(HugeText);
        await Assert.That(row[DecimalField]).IsEqualTo(DecimalText);
        await Assert.That((bool)row["flag"]!).IsTrue();
        await Assert.That(double.IsNaN((double)row["nan_value"]!)).IsTrue();
        await Assert.That(double.IsPositiveInfinity((double)row["positive"]!)).IsTrue();
        await Assert.That(double.IsNegativeInfinity((double)row["negative"]!)).IsTrue();
        await Assert.That(row["finite"]).IsEqualTo(finite);
    }
}
