// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks eager SQLite diagnostic argument validation.</summary>
public sealed class SqliteDiagnosticsValidationTests
{
    /// <summary>Valid attached schema.</summary>
    private const string Schema = "main";

    /// <summary>Valid table name.</summary>
    private const string Table = "items";

    /// <summary>Rejects null database arguments before any deferred enumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsNullDatabase()
    {
        await Assert.That(static () => SqliteLive.IntegrityCheckAsync(null!, Schema, 1, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => SqliteLive.QuickCheckAsync(null!, Schema, 1, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => SqliteLive.StorageAsync(null!, Schema, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => SqliteLive.ExplainScanAsync(null!, Table, Schema, new(), CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects null schemas synchronously without creating a connection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsNullSchema()
    {
        var opened = 0;
        var database = Database(() => opened++);
        await Assert.That(() => SqliteLive.IntegrityCheckAsync(database, null!, 1, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => SqliteLive.QuickCheckAsync(database, null!, 1, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => SqliteLive.StorageAsync(database, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => SqliteLive.ExplainScanAsync(database, Table, null!, new(), CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(opened).IsEqualTo(0);
    }

    /// <summary>Rejects empty and null-containing schema names synchronously.</summary>
    /// <param name="schema">Invalid schema identifier.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("bad\0schema")]
    public async Task RejectsInvalidSchema(string schema)
    {
        var opened = 0;
        var database = Database(() => opened++);
        await Assert.That(() => SqliteLive.IntegrityCheckAsync(database, schema, 1, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => SqliteLive.QuickCheckAsync(database, schema, 1, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => SqliteLive.StorageAsync(database, schema, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => SqliteLive.ExplainScanAsync(database, Table, schema, new(), CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(opened).IsEqualTo(0);
    }

    /// <summary>Integrity and quick checks require a positive error limit.</summary>
    /// <param name="limit">Invalid error limit.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    [Arguments(int.MinValue)]
    public async Task RejectsNonpositiveErrorLimit(int limit)
    {
        var opened = 0;
        var database = Database(() => opened++);
        var integrity = await Assert.That(() => SqliteLive.IntegrityCheckAsync(database, Schema, limit, CancellationToken.None))
            .Throws<ArgumentOutOfRangeException>();
        var quick = await Assert.That(() => SqliteLive.QuickCheckAsync(database, Schema, limit, CancellationToken.None))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(integrity!.ParamName).IsEqualTo("maximumErrors");
        await Assert.That(quick!.ParamName).IsEqualTo("maximumErrors");
        await Assert.That(opened).IsEqualTo(0);
    }

    /// <summary>Explain validates the scan table identifier eagerly.</summary>
    /// <param name="table">Invalid table identifier.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments("bad\0table")]
    public async Task RejectsInvalidExplainTable(string table)
    {
        var opened = 0;
        var database = Database(() => opened++);
        await Assert.That(() => SqliteLive.ExplainScanAsync(database, table, Schema, new(), CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(opened).IsEqualTo(0);
    }

    /// <summary>Explain validates required inputs and scan options before opening a provider.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidExplainOptions()
    {
        var opened = 0;
        var database = Database(() => opened++);
        await Assert.That(() => SqliteLive.ExplainScanAsync(database, null!, Schema, new(), CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => SqliteLive.ExplainScanAsync(database, Table, Schema, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => SqliteLive.ExplainScanAsync(database, Table, Schema, new() { Filters = null! }, CancellationToken.None))
            .Throws<ArgumentNullException>();
        await Assert.That(() => SqliteLive.ExplainScanAsync(database, Table, Schema, new() { Columns = [] }, CancellationToken.None))
            .Throws<ArgumentException>();
        await Assert.That(() => SqliteLive.ExplainScanAsync(database, Table, Schema, new() { Offset = 1 }, CancellationToken.None))
            .Throws<ArgumentException>();
        await Assert.That(() => SqliteLive.ExplainScanAsync(database, Table, Schema, new() { Limit = 0 }, CancellationToken.None))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(opened).IsEqualTo(0);
    }

    /// <summary>Valid arguments return deferred enumerables without creating a connection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ValidCallsAreLazy()
    {
        var opened = 0;
        var database = Database(() => opened++);
        await Assert.That(SqliteLive.IntegrityCheckAsync(database, Schema, int.MaxValue, CancellationToken.None)).IsNotNull();
        await Assert.That(SqliteLive.QuickCheckAsync(database, Schema, 1, CancellationToken.None)).IsNotNull();
        await Assert.That(SqliteLive.StorageAsync(database, Schema, CancellationToken.None)).IsNotNull();
        await Assert.That(SqliteLive.ExplainScanAsync(database, Table, Schema, new(), CancellationToken.None)).IsNotNull();
        await Assert.That(opened).IsEqualTo(0);
    }

    /// <summary>Creates a database whose factory records connection creation.</summary>
    /// <param name="opened">Callback when the factory is invoked.</param>
    /// <returns>A live database.</returns>
    private static RelationalDatabase Database(Action opened) => new(() =>
    {
        opened();
        return new RecordingConnection();
    });
}
