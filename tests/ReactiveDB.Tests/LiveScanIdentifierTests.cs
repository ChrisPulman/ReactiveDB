// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks live scan identifiers are rejected before any provider work.</summary>
public sealed class LiveScanIdentifierTests
{
    /// <summary>Valid source table.</summary>
    private const string Table = "records";

    /// <summary>Valid source schema.</summary>
    private const string Schema = "main";

    /// <summary>Every identifier location rejects empty, whitespace and embedded NUL values.</summary>
    /// <param name="invalid">Invalid identifier.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments("a\0b")]
    public async Task InvalidIdentifiersAreRejected(string invalid)
    {
        foreach (var dialect in Enum.GetValues<RelationalDialect>())
        {
            await Assert.That(() => RelationalScanSql.Build(dialect, invalid, Schema, new())).Throws<ArgumentException>();
            await Assert.That(() => RelationalScanSql.Build(dialect, Table, invalid, new())).Throws<ArgumentException>();
            var projection = new RelationalScan { Columns = [invalid] };
            var filter = new RelationalScan { Filters = [new(invalid, RelationalComparison.Equal, 1)] };
            var ordering = new RelationalScan { OrderBy = [new(invalid, false)] };
            await Assert.That(() => RelationalScanSql.Build(dialect, Table, Schema, projection)).Throws<ArgumentException>();
            await Assert.That(() => RelationalScanSql.Build(dialect, Table, Schema, filter)).Throws<ArgumentException>();
            await Assert.That(() => RelationalScanSql.Build(dialect, Table, Schema, ordering)).Throws<ArgumentException>();
        }
    }

    /// <summary>Only the current-database dialect accepts an omitted schema.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullSchemaRequiresCurrentDatabaseDialect()
    {
        foreach (var dialect in new[] { RelationalDialect.Sqlite, RelationalDialect.PostgreSql, RelationalDialect.SqlServer })
        {
            await Assert.That(() => RelationalScanSql.Build(dialect, Table, null, new())).Throws<ArgumentException>();
        }

        var built = RelationalScanSql.Build(RelationalDialect.MySql, Table, null, new());
        await Assert.That(built.Sql.Length > 0).IsTrue();
    }

    /// <summary>Empty projections and duplicate ordinal names are invalid for every dialect.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndDuplicateColumnsAreRejected()
    {
        foreach (var dialect in Enum.GetValues<RelationalDialect>())
        {
            var empty = new RelationalScan { Columns = [] };
            var duplicate = new RelationalScan { Columns = ["id", "id"] };
            var sorts = new RelationalScan { OrderBy = [new("id", false), new("id", true)] };
            await Assert.That(() => RelationalScanSql.Build(dialect, Table, Schema, empty)).Throws<ArgumentException>();
            await Assert.That(() => RelationalScanSql.Build(dialect, Table, Schema, duplicate)).Throws<ArgumentException>();
            await Assert.That(() => RelationalScanSql.Build(dialect, Table, Schema, sorts)).Throws<ArgumentException>();
        }
    }

    /// <summary>Null column names and filter or order entries are rejected as argument errors.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullIdentifierEntriesAreRejected()
    {
        RelationalScan[] options = [new() { Columns = [null!] }, new() { Filters = [null!] }, new() { OrderBy = [null!] }];
        foreach (var option in options)
        {
            await Assert.That(() => RelationalScanSql.Build(RelationalDialect.Sqlite, Table, Schema, option)).Throws<ArgumentException>();
        }
    }
}
