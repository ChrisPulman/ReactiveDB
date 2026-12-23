// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks interoperable JSON map property names and converted key uniqueness.</summary>
public sealed class CopyNestedMapKeysTests
{
    /// <summary>JSON transfer filename.</summary>
    private const string FileName = "maps.json";

    /// <summary>JSON export statement.</summary>
    private const string ExportSql = "COPY source TO 'maps.json' (FORMAT JSON, ARRAY)";

    /// <summary>JSON import statement.</summary>
    private const string ImportSql = "COPY restored FROM 'maps.json'";

    /// <summary>Recovered map projection.</summary>
    private const string ReadSql = "SELECT m FROM restored";

    /// <summary>Map result column.</summary>
    private const string MapColumn = "m";

    /// <summary>Quoted and escaped text key.</summary>
    private const string EscapedKey = "quote\"slash\\line\n雪";

    /// <summary>Boolean keys use canonical lowercase JSON property names and recover as booleans.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task BooleanKeysUseLowercasePropertyNames()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE source (m MAP(BOOLEAN, INTEGER))");
        _ = await root.ExecuteAsync("INSERT INTO source VALUES (MAP([true,false],[1,2]))");
        _ = await root.ExecuteAsync(ExportSql);
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(root.Combine(FileName)));
        var map = document.RootElement[0].GetProperty(MapColumn);
        await Assert.That(map.GetProperty("true").GetInt32()).IsEqualTo(1);
        const int falseValue = 2;
        await Assert.That(map.GetProperty("false").GetInt32()).IsEqualTo(falseValue);
        await Assert.That(map.TryGetProperty("True", out _)).IsFalse();
        _ = await root.ExecuteAsync("CREATE TABLE restored (m MAP(BOOLEAN, INTEGER))");
        _ = await root.ExecuteAsync(ImportSql);
        var row = await root.Database.Current.QuerySql(ReadSql, CancellationToken.None).SingleAsync();
        var recovered = (SqlMap)row[MapColumn]!;
        await Assert.That((bool)recovered[0].Key).IsTrue();
        await Assert.That((bool)recovered[1].Key).IsFalse();
    }

    /// <summary>Decimal property names retain exact numeric key values on import.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DecimalKeysRoundTripExactly()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE source (m MAP(DECIMAL(8,2), VARCHAR))");
        _ = await root.ExecuteAsync("INSERT INTO source VALUES (MAP([1.25,-2.50],['first','second']))");
        _ = await root.ExecuteAsync(ExportSql);
        _ = await root.ExecuteAsync("CREATE TABLE restored (m MAP(DECIMAL(8,2), VARCHAR))");
        _ = await root.ExecuteAsync(ImportSql);
        var row = await root.Database.Current.QuerySql(ReadSql, CancellationToken.None).SingleAsync();
        var recovered = (SqlMap)row[MapColumn]!;
        const decimal first = 1.25M;
        const decimal second = -2.50M;
        await Assert.That(recovered[0].Key).IsEqualTo((object)first);
        await Assert.That(recovered[1].Key).IsEqualTo((object)second);
    }

    /// <summary>JSON escaping does not alter the logical map key.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EscapedNamesRoundTrip()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE source (m MAP(VARCHAR, INTEGER))");
        _ = await SqlParameters.Prepare("INSERT INTO source VALUES (MAP([?],[1]))").Bind(EscapedKey).ExecuteAsync(root.Database);
        _ = await root.ExecuteAsync(ExportSql);
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(root.Combine(FileName)));
        await Assert.That(document.RootElement[0].GetProperty(MapColumn).GetProperty(EscapedKey).GetInt32()).IsEqualTo(1);
        _ = await root.ExecuteAsync("CREATE TABLE restored (m MAP(VARCHAR, INTEGER))");
        _ = await root.ExecuteAsync(ImportSql);
        var row = await root.Database.Current.QuerySql(ReadSql, CancellationToken.None).SingleAsync();
        await Assert.That(((SqlMap)row[MapColumn]!)[0].Key).IsEqualTo((object)EscapedKey);
    }

    /// <summary>Distinct JSON names that convert to the same typed key reject the complete import.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ConvertedKeyCollisionsRejectImportAtomically()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(FileName), """[{"m":{"2":"valid"}},{"m":{"1":"first","01":"collision"}}]""");
        _ = await root.ExecuteAsync("CREATE TABLE restored (m MAP(INTEGER, VARCHAR))");
        var version = root.Database.Current.Version;
        await Assert.That(async () => await root.ExecuteAsync(ImportSql)).Throws<FormatException>();
        await Assert.That(root.Database.Current.Version).IsEqualTo(version);
        await Assert.That(await root.Database.Current.QuerySql(ReadSql, CancellationToken.None).AnyAsync()).IsFalse();
    }
}
