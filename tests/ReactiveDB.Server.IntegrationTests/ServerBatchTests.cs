// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;
using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks committed prepared batches against a real relational server.</summary>
public sealed class ServerBatchTests
{
    /// <summary>Rows in each batch.</summary>
    private const long BatchSize = 3L;

    /// <summary>First identifier owned by this test.</summary>
    private const int FirstId = 701;

    /// <summary>Second identifier owned by this test.</summary>
    private const int SecondId = 702;

    /// <summary>Third identifier owned by this test.</summary>
    private const int ThirdId = 703;

    /// <summary>Column and parameter name for identifiers.</summary>
    private const string Id = "id";

    /// <summary>Column and parameter name for devices.</summary>
    private const string Device = "device";

    /// <summary>Column and parameter name for readings.</summary>
    private const string Reading = "reading";

    /// <summary>Checks insert and repeated update batches, including reset of omitted nullable values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreparedBatchesCommitAndResetNullValues()
    {
        var fixture = await ServerFixture.OpenAsync();
        var database = fixture.Database;
        await DeleteRowsAsync(database);
        try
        {
            const int firstReading = 11;
            const int thirdReading = 33;
            const int replacement = 99;
            const int intermediate = 42;
            (int Id, string Device, int? Reading)[] inserts =
            [
                (FirstId, "first", firstReading),
                (SecondId, "second", null),
                (ThirdId, "third", thirdReading),
            ];
            var inserted = await database.ExecuteBatchAsync(ConfigureInsert, inserts.ToAsyncEnumerable(), BindInsert, CancellationToken.None);
            await Assert.That(inserted).IsEqualTo(BatchSize);
            await AssertRowsAsync(database, firstReading, null, thirdReading);

            (int Id, int? Reading)[] updates =
            [
                (FirstId, intermediate),
                (SecondId, replacement),
                (FirstId, null),
            ];
            var updated = await database.ExecuteBatchAsync(ConfigureUpdate, updates.ToAsyncEnumerable(), BindUpdate, CancellationToken.None);
            await Assert.That(updated).IsEqualTo(BatchSize);
            await AssertRowsAsync(database, null, replacement, thirdReading);
        }
        finally
        {
            await DeleteRowsAsync(database);
        }
    }

    /// <summary>Defines a reusable parameterized insert.</summary>
    /// <param name="command">Provider command.</param>
    private static void ConfigureInsert(DbCommand command)
    {
        command.CommandText = "INSERT INTO rx_writes (id, device, reading) VALUES (@id, @device, @reading)";
        AddParameter(command, Id, DbType.Int32);
        AddParameter(command, Device, DbType.String);
        AddParameter(command, Reading, DbType.Int32);
    }

    /// <summary>Defines a reusable parameterized update.</summary>
    /// <param name="command">Provider command.</param>
    private static void ConfigureUpdate(DbCommand command)
    {
        command.CommandText = "UPDATE rx_writes SET reading = @reading WHERE id = @id";
        AddParameter(command, Id, DbType.Int32);
        AddParameter(command, Reading, DbType.Int32);
    }

    /// <summary>Adds a typed parameter with a null initial value.</summary>
    /// <param name="command">Provider command.</param>
    /// <param name="name">Parameter name.</param>
    /// <param name="type">Provider-neutral type.</param>
    private static void AddParameter(DbCommand command, string name, DbType type)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = $"@{name}";
        parameter.DbType = type;
        if (type == DbType.String)
        {
            const int maximumDeviceLength = 128;
            parameter.Size = maximumDeviceLength;
        }

        parameter.Value = DBNull.Value;
        _ = command.Parameters.Add(parameter);
    }

    /// <summary>Binds one inserted row, omitting a null reading to exercise parameter reset.</summary>
    /// <param name="parameters">Prepared parameter collection.</param>
    /// <param name="row">Input row.</param>
    private static void BindInsert(DbParameterCollection parameters, (int Id, string Device, int? Reading) row)
    {
        parameters["@id"].Value = row.Id;
        parameters["@device"].Value = row.Device;
        if (row.Reading.HasValue)
        {
            parameters["@reading"].Value = row.Reading.Value;
        }
    }

    /// <summary>Binds one update, leaving a null reading unset after reset.</summary>
    /// <param name="parameters">Prepared parameter collection.</param>
    /// <param name="row">Input row.</param>
    private static void BindUpdate(DbParameterCollection parameters, (int Id, int? Reading) row)
    {
        parameters["@id"].Value = row.Id;
        if (row.Reading.HasValue)
        {
            parameters["@reading"].Value = row.Reading.Value;
        }
    }

    /// <summary>Checks committed rows using a fresh query connection.</summary>
    /// <param name="database">Server database.</param>
    /// <param name="first">Expected first reading.</param>
    /// <param name="second">Expected second reading.</param>
    /// <param name="third">Expected third reading.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertRowsAsync(RelationalDatabase database, int? first, int? second, int? third)
    {
        var rows = await database.QueryAsync(
            static command => command.CommandText = "SELECT id, device, reading FROM rx_writes WHERE id BETWEEN @first AND @last ORDER BY id",
            new Dictionary<string, object?> { ["@first"] = FirstId, ["@last"] = ThirdId },
            CancellationToken.None).ToArrayAsync();
        const int expectedCount = 3;
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        await Assert.That(Convert.ToInt32(rows[0][Id], CultureInfo.InvariantCulture)).IsEqualTo(FirstId);
        await Assert.That(Convert.ToInt32(rows[1][Id], CultureInfo.InvariantCulture)).IsEqualTo(SecondId);
        await Assert.That(Convert.ToInt32(rows[2][Id], CultureInfo.InvariantCulture)).IsEqualTo(ThirdId);
        await Assert.That(rows[0][Device]).IsEqualTo("first");
        await Assert.That(rows[1][Device]).IsEqualTo("second");
        await Assert.That(rows[2][Device]).IsEqualTo("third");
        await Assert.That(rows[0][Reading]).IsEqualTo(first);
        await Assert.That(rows[1][Reading]).IsEqualTo(second);
        await Assert.That(rows[2][Reading]).IsEqualTo(third);
    }

    /// <summary>Removes only this test's reserved rows.</summary>
    /// <param name="database">Server database.</param>
    /// <returns>Deletion completion.</returns>
    private static async Task DeleteRowsAsync(RelationalDatabase database) =>
        _ = await database.ExecuteAsync(
            static command => command.CommandText = "DELETE FROM rx_writes WHERE id BETWEEN @first AND @last",
            new Dictionary<string, object?> { ["@first"] = FirstId, ["@last"] = ThirdId },
            CancellationToken.None);
}
