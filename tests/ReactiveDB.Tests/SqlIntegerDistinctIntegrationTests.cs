// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Compares ordered integer distinct queries across execution modes.</summary>
public sealed class SqlIntegerDistinctIntegrationTests
{
    /// <summary>The number of distinct nullable composite keys.</summary>
    private const int DistinctCount = 5;

    /// <summary>The number of rows in a requested page.</summary>
    private const int PageSize = 2;

    /// <summary>The first key having a null device and non-null channel.</summary>
    private const int NullDeviceIndex = 1;

    /// <summary>The first key having a non-null device and null channel.</summary>
    private const int NullChannelIndex = 2;

    /// <summary>The index of the key whose winning payload is null.</summary>
    private const int NullPayloadIndex = 3;

    /// <summary>The last distinct key index.</summary>
    private const int LastIndex = 4;

    /// <summary>The first payload retained when both keys are null.</summary>
    private const int NullKeysPayload = 10;

    /// <summary>The highest priority payload retained for a null device.</summary>
    private const int NullDevicePayload = 21;

    /// <summary>The first payload retained for a null channel.</summary>
    private const int NullChannelPayload = 30;

    /// <summary>The highest priority payload retained for the last key.</summary>
    private const int LastPayload = 51;

    /// <summary>The projected device column.</summary>
    private const string DeviceColumn = "device";

    /// <summary>The projected channel column.</summary>
    private const string ChannelColumn = "channel";

    /// <summary>The projected payload column.</summary>
    private const string PayloadColumn = "payload";

    /// <summary>The ordering selects highest priority and preserves source order for ties.</summary>
    private const string Ordering = " ORDER BY device NULLS FIRST, channel NULLS FIRST, priority DESC";

    /// <summary>Checks nullable composite keys and stable winning payloads in both modes.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task OrderedNullableIntegerKeysMatchScalarExecution()
    {
        const string sql = $"SELECT DISTINCT ON (device,channel) device,channel,payload FROM items{Ordering}";
        var previous = SqlVectorization.Enabled;
        try
        {
            var database = await CreateDatabaseAsync();
            SqlVectorization.Enabled = false;
            var scalar = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
            SqlVectorization.Enabled = true;
            var vector = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
            await Assert.That(scalar.Length).IsEqualTo(DistinctCount);
            await Assert.That(vector.Length).IsEqualTo(scalar.Length);
            for (var index = 0; index < scalar.Length; index++)
            {
                await Assert.That(vector[index][DeviceColumn]).IsEqualTo(scalar[index][DeviceColumn]);
                await Assert.That(vector[index][ChannelColumn]).IsEqualTo(scalar[index][ChannelColumn]);
                await Assert.That(vector[index][PayloadColumn]).IsEqualTo(scalar[index][PayloadColumn]);
            }

            await Assert.That(vector[0][DeviceColumn]).IsNull();
            await Assert.That(vector[0][ChannelColumn]).IsNull();
            await Assert.That(scalar[0][PayloadColumn]).IsTypeOf<int>();
            await Assert.That(vector[0][PayloadColumn]).IsTypeOf<int>();
            await Assert.That(scalar[LastIndex][DeviceColumn]).IsTypeOf<int>();
            await Assert.That(vector[LastIndex][DeviceColumn]).IsTypeOf<int>();
            await Assert.That(scalar[LastIndex][ChannelColumn]).IsTypeOf<int>();
            await Assert.That(vector[LastIndex][ChannelColumn]).IsTypeOf<int>();
            await Assert.That(vector[0][PayloadColumn]).IsEqualTo(NullKeysPayload);
            await Assert.That(vector[NullDeviceIndex][PayloadColumn]).IsEqualTo(NullDevicePayload);
            await Assert.That(vector[NullChannelIndex][PayloadColumn]).IsEqualTo(NullChannelPayload);
            await Assert.That(vector[NullPayloadIndex][PayloadColumn]).IsNull();
            await Assert.That(vector[LastIndex][PayloadColumn]).IsEqualTo(LastPayload);
        }
        finally
        {
            SqlVectorization.Enabled = previous;
        }
    }

    /// <summary>Checks paging after distinct elimination when integer keys are not projected.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task OrderedNullableIntegerPageMatchesScalarExecution()
    {
        const string sql = $"SELECT DISTINCT ON (device,channel) payload FROM items{Ordering} LIMIT 2 OFFSET 2";
        var previous = SqlVectorization.Enabled;
        try
        {
            var database = await CreateDatabaseAsync();
            SqlVectorization.Enabled = false;
            var scalar = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
            SqlVectorization.Enabled = true;
            var vector = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
            await Assert.That(scalar.Length).IsEqualTo(PageSize);
            await Assert.That(vector.Length).IsEqualTo(scalar.Length);
            for (var index = 0; index < scalar.Length; index++)
            {
                await Assert.That(vector[index][PayloadColumn]).IsEqualTo(scalar[index][PayloadColumn]);
            }

            await Assert.That(scalar[0][PayloadColumn]).IsTypeOf<int>();
            await Assert.That(vector[0][PayloadColumn]).IsTypeOf<int>();
            await Assert.That(vector[0][PayloadColumn]).IsEqualTo(NullChannelPayload);
            await Assert.That(vector[NullDeviceIndex][PayloadColumn]).IsNull();
        }
        finally
        {
            SqlVectorization.Enabled = previous;
        }
    }

    /// <summary>Creates typed integer input containing nulls and ordering ties.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateDatabaseAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE items (device INTEGER, channel INTEGER, payload INTEGER, priority INTEGER)", CancellationToken.None);
        const string insert = """
            INSERT INTO items VALUES
            (NULL,NULL,10,7), (NULL,NULL,11,7),
            (NULL,1,20,3), (NULL,1,21,9), (NULL,1,22,9),
            (1,NULL,30,4), (1,NULL,31,4),
            (1,1,40,2), (1,1,NULL,8), (1,1,41,8),
            (2,1,50,1), (2,1,51,6)
            """;
        _ = await database.ExecuteSqlAsync(insert, CancellationToken.None);
        return database;
    }
}
