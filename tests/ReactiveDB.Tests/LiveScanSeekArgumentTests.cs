// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks synchronous validation of relational seek pagination.</summary>
public sealed class LiveScanSeekArgumentTests
{
    /// <summary>Number of supported live adapters.</summary>
    private const int DialectCount = 4;

    /// <summary>MySQL adapter selector.</summary>
    private const int MySql = 2;

    /// <summary>Maximum supported seek key count.</summary>
    private const int MaximumKeys = 32;

    /// <summary>Table identifier.</summary>
    private const string Table = "t";

    /// <summary>Schema identifier.</summary>
    private const string Schema = "s";

    /// <summary>Single ascending ordering key.</summary>
    private static readonly RelationalOrder[] OneKey = [new("id", false)];

    /// <summary>Two ordering keys with mixed directions.</summary>
    private static readonly RelationalOrder[] TwoKeys = [new("id", false), new("name", true)];

    /// <summary>Invalid tuples, missing order, offset conflicts and excess keys fail before connection creation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidSeekOptionsSynchronously()
    {
        var opened = 0;
        var database = new RelationalDatabase(() =>
        {
            opened++;
            return new RecordingConnection();
        });
        foreach (var options in InvalidScans())
        {
            for (var dialect = 0; dialect < DialectCount; dialect++)
            {
                await Assert.That(() => Scan(database, options, dialect, false)).Throws<ArgumentException>();
                await Assert.That(() => Scan(database, options, dialect, true)).Throws<ArgumentException>();
            }
        }

        await Assert.That(opened).IsEqualTo(0);
    }

    /// <summary>Exactly thirty-two seek keys bind lazily on every adapter and projection overload.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AcceptsMaximumKeysWithoutOpeningConnection()
    {
        var opened = 0;
        var database = new RelationalDatabase(() =>
        {
            opened++;
            return new RecordingConnection();
        });
        var options = WideScan(MaximumKeys);
        for (var dialect = 0; dialect < DialectCount; dialect++)
        {
            await Assert.That(Scan(database, options, dialect, false)).IsNotNull();
            await Assert.That(Scan(database, options, dialect, true)).IsNotNull();
        }

        await Assert.That(opened).IsEqualTo(0);
    }

    /// <summary>Constructs invalid seek option combinations.</summary>
    /// <returns>Invalid scans.</returns>
    private static RelationalScan[] InvalidScans() =>
    [
        new() { After = [1] },
        new() { Before = [1] },
        new() { After = [] },
        new() { Before = [] },
        new() { OrderBy = OneKey, After = [] },
        new() { OrderBy = OneKey, After = [1, 1] },
        new() { OrderBy = OneKey, Before = [] },
        new() { OrderBy = OneKey, Before = [1, 1] },
        new() { OrderBy = OneKey, After = [1], Before = [] },
        new() { OrderBy = OneKey, After = [], Before = [1] },
        new() { OrderBy = TwoKeys, After = [1] },
        new() { OrderBy = TwoKeys, After = [1, 1, 1] },
        new() { OrderBy = TwoKeys, Before = [1] },
        new() { OrderBy = TwoKeys, Before = [1, 1, 1] },
        new() { OrderBy = OneKey, Offset = 1, After = [1] },
        new() { OrderBy = OneKey, Offset = 1, Before = [1] },
        new() { OrderBy = OneKey, Offset = 1, After = [1], Before = [1] },
        WideScan(MaximumKeys + 1),
    ];

    /// <summary>Creates matching seek and ordering tuples of the requested width.</summary>
    /// <param name="count">Number of keys.</param>
    /// <returns>Seek scan.</returns>
    private static RelationalScan WideScan(int count)
    {
        var order = new RelationalOrder[count];
        var after = new object?[count];
        var before = new object?[count];
        for (var index = 0; index < count; index++)
        {
            order[index] = new($"key{index}", false);
            after[index] = index;
            before[index] = index;
        }

        return new RelationalScan { OrderBy = order, After = after, Before = before };
    }

    /// <summary>Invokes either scan overload without enumerating the returned sequence.</summary>
    /// <param name="database">Live database.</param>
    /// <param name="options">Options to validate.</param>
    /// <param name="dialect">Adapter selector.</param>
    /// <param name="typed">Whether to use typed projection.</param>
    /// <returns>Deferred scan.</returns>
    private static object Scan(RelationalDatabase database, RelationalScan options, int dialect, bool typed) =>
        typed
            ? dialect switch
            {
                0 => SqliteLive.ScanAsync(database, Table, Schema, options, static row => row.GetInt32(0), CancellationToken.None),
                1 => PostgreSqlLive.ScanAsync(database, Table, Schema, options, static row => row.GetInt32(0), CancellationToken.None),
                MySql => MySqlLive.ScanAsync(database, Table, Schema, options, static row => row.GetInt32(0), CancellationToken.None),
                _ => SqlServerLive.ScanAsync(database, Table, Schema, options, static row => row.GetInt32(0), CancellationToken.None),
            }
            : dialect switch
            {
                0 => SqliteLive.ScanAsync(database, Table, Schema, options, CancellationToken.None),
                1 => PostgreSqlLive.ScanAsync(database, Table, Schema, options, CancellationToken.None),
                MySql => MySqlLive.ScanAsync(database, Table, Schema, options, CancellationToken.None),
                _ => SqlServerLive.ScanAsync(database, Table, Schema, options, CancellationToken.None),
            };
}
