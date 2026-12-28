// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks structural and declared-schema fidelity across real authenticated V1 clients.</summary>
public sealed class DatabaseLinkStructuralTests
{
    /// <summary>Bounded fixture lifetime in seconds.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>First rejected structural field count and field name length.</summary>
    private const int OversizedFields = 129;

    /// <summary>First rejected list size.</summary>
    private const int OversizedList = 1025;

    /// <summary>Nesting exceeding the supported depth.</summary>
    private const int OversizedDepth = 18;

    /// <summary>Exact non-binary decimal fixture.</summary>
    private const decimal ExactAmount = 1234567890123456.1234M;

    /// <summary>Last nested integer fixture.</summary>
    private const int LastNestedValue = 3;

    /// <summary>Nested list field name.</summary>
    private const string ValuesField = "nums";

    /// <summary>Transfers exact values and independently requests their declared schema.</summary>
    /// <param name="reactive">Whether the V1 client negotiates reactive framing.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsValuesAndSchema(bool reactive)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var database = new Database();
        _ = await database.ExecuteSqlAsync(
            "CREATE TABLE fidelity (instant TIMESTAMP, amount DECIMAL(20,4), label VARCHAR, large UBIGINT, nested STRUCT(label VARCHAR, nums INTEGER[]))",
            deadline.Token);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO fidelity VALUES (TIMESTAMP '2026-12-27 12:34:56.123456', 1234567890123456.1234, '日本語 é 🚀', 18446744073709551615, {'label':NULL,'nums':[1,NULL,3]})",
            deadline.Token);
        var endpoint = new DatabaseLinkServer(
            database,
            new Dictionary<string, string> { ["rows"] = "SELECT * FROM fidelity", ["schema"] = "DESCRIBE fidelity" },
            new Dictionary<string, string>(),
            static (_, _, _) => ValueTask.FromResult(true),
            ["rows"]);
        await using var host = new DatabaseLinkReactiveTests.Loopback(endpoint);
        await using var client = await host.ConnectAsync(deadline.Token, reactive);
        using var response = JsonDocument.Parse(await client.ExecuteAsync("rows", deadline.Token));
        var row = response.RootElement[0];
        await Assert.That(row.GetProperty("instant").GetDateTime()).IsEqualTo(DateTime.Parse("2026-12-27T12:34:56.123456", System.Globalization.CultureInfo.InvariantCulture));
        await Assert.That(row.GetProperty("amount").GetDecimal()).IsEqualTo(ExactAmount);
        await Assert.That(row.GetProperty("label").GetString()).IsEqualTo("日本語 é 🚀");
        await Assert.That(row.GetProperty("large").GetUInt64()).IsEqualTo(ulong.MaxValue);
        var nested = row.GetProperty("nested");
        await Assert.That(nested.GetProperty("label").ValueKind).IsEqualTo(JsonValueKind.Null);
        await Assert.That(nested.GetProperty(ValuesField)[0].GetInt32()).IsEqualTo(1);
        await Assert.That(nested.GetProperty(ValuesField)[1].ValueKind).IsEqualTo(JsonValueKind.Null);
        await Assert.That(nested.GetProperty(ValuesField)[2].GetInt32()).IsEqualTo(LastNestedValue);
        using var schema = JsonDocument.Parse(await client.ExecuteAsync("schema", deadline.Token));
        var expected = await database.Current.QuerySql("DESCRIBE fidelity", deadline.Token).ToArrayAsync();
        await Assert.That(schema.RootElement.GetArrayLength()).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(schema.RootElement[index].GetProperty("column_name").GetString()).IsEqualTo(expected[index]["column_name"]);
            await Assert.That(schema.RootElement[index].GetProperty("column_type").GetString()).IsEqualTo(expected[index]["column_type"]);
        }
    }

    /// <summary>Rejects oversized structural values before unbounded materialization.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task BoundsStructuralValues()
    {
        var fields = new Dictionary<string, object?>();
        for (var index = 0; index < OversizedFields; index++)
        {
            fields.Add($"f{index}", null);
        }

        object? deep = null;
        for (var index = 0; index < OversizedDepth; index++)
        {
            deep = new object?[] { deep };
        }

        object?[] invalid = [fields, new Dictionary<string, object?> { [new string('x', OversizedFields)] = null }, new object?[OversizedList], deep];
        foreach (var value in invalid)
        {
            await using var output = new MemoryStream();
            await using var writer = new Utf8JsonWriter(output);
            await Assert.That(() => DatabaseLinkServer.WriteValue(writer, value)).Throws<InvalidDataException>();
        }

        await using var bounded = new MemoryStream();
        await using var fullWriter = new Utf8JsonWriter(bounded);
        fullWriter.WriteStringValue(new string('x', DatabaseLinkFrame.MaximumLength));
        await Assert.That(() => DatabaseLinkServer.WriteValue(fullWriter, null)).Throws<InvalidDataException>();
    }
}
