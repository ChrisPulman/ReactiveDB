// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks provider parameters preserve hostile-looking text and database nulls.</summary>
public sealed class ServerParameterTests
{
    /// <summary>Name of the device parameter.</summary>
    private const string DeviceParameter = "@device";

    /// <summary>First exclusively owned write identifier.</summary>
    private const int FirstId = 1501;

    /// <summary>Second exclusively owned write identifier.</summary>
    private const int SecondId = 1502;

    /// <summary>Text that must remain data.</summary>
    private const string Device = "sensor' OR 1=1 --";

    /// <summary>Device parameter capacity matching the table.</summary>
    private const int DeviceSize = 128;

    /// <summary>Non-null reading sample.</summary>
    private const int Reading = 42;

    /// <summary>Parameterized writes and dictionary-bound reads preserve exact values and restrict predicates.</summary>
    /// <param name="missing">Whether the reading is SQL NULL.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InjectionShapedTextAndNullRemainParameterValues(bool missing)
    {
        var fixture = await ServerFixture.OpenAsync();
        var database = fixture.Database;
        var id = missing ? SecondId : FirstId;
        var identity = new Dictionary<string, object?> { ["@id"] = id };
        try
        {
            var affected = await database.ExecuteAsync(
                command =>
                {
                    command.CommandText = "INSERT INTO rx_writes (id, device, reading) VALUES (@id, @device, @reading)";
                    Add(command, "@id", DbType.Int32, id);
                    Add(command, DeviceParameter, DbType.String, Device, DeviceSize);
                    Add(command, "@reading", DbType.Int32, missing ? DBNull.Value : Reading);
                },
                null,
                CancellationToken.None);
            await Assert.That(affected).IsEqualTo(1);
            var parameters = new Dictionary<string, object?> { ["@id"] = id, [DeviceParameter] = Device };
            var row = await database.QueryAsync(
                static command => command.CommandText = "SELECT device, reading FROM rx_writes WHERE id=@id AND device=@device",
                parameters,
                CancellationToken.None).SingleAsync();
            await Assert.That(row["device"]).IsEqualTo(Device);
            await Assert.That(row["reading"]).IsEqualTo(missing ? (object?)null : Reading);
            parameters[DeviceParameter] = "absent' OR 1=1 --";
            var absent = await database.QueryAsync(
                static command => command.CommandText = "SELECT id FROM rx_writes WHERE id=@id AND device=@device",
                parameters,
                CancellationToken.None).ToArrayAsync();
            await Assert.That(absent.Length).IsEqualTo(0);
        }
        finally
        {
            _ = await database.ExecuteAsync(
                static command => command.CommandText = "DELETE FROM rx_writes WHERE id=@id",
                identity,
                CancellationToken.None);
        }
    }

    /// <summary>Adds an explicitly typed provider parameter.</summary>
    /// <param name="command">Owned command.</param>
    /// <param name="name">Parameter name.</param>
    /// <param name="type">Provider-independent type.</param>
    /// <param name="value">Provider value.</param>
    /// <param name="size">Optional string capacity.</param>
    private static void Add(DbCommand command, string name, DbType type, object value, int size = 0)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.DbType = type;
        parameter.Size = size;
        parameter.Value = value;
        _ = command.Parameters.Add(parameter);
    }
}
