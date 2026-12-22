// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks table function schema binding through SQL.</summary>
public sealed class ApplicationTableSchemaTests
{
    /// <summary>Integer field value.</summary>
    private const int IntegerValue = 7;

    /// <summary>Big integer field value.</summary>
    private const long LongValue = 12_345_678_901L;

    /// <summary>Double field value.</summary>
    private const double DoubleValue = 1.5;

    /// <summary>Decimal field value.</summary>
    private const decimal DecimalValue = 2.5M;

    /// <summary>Projects all supported scalar column types without changing their CLR values.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task AllScalarTypesBindAndProject()
    {
        var database = await CreateAsync(false);
        var row = await database.Current.QuerySql("SELECT i, l, d, n, b, s FROM app_schema()", CancellationToken.None).SingleAsync();
        await Assert.That(row["i"]).IsEqualTo(IntegerValue);
        await Assert.That(row["l"]).IsEqualTo(LongValue);
        await Assert.That(row["d"]).IsEqualTo(DoubleValue);
        await Assert.That(row["n"]).IsEqualTo(DecimalValue);
        await Assert.That(row["b"]).IsTrue();
        await Assert.That(row["s"]).IsEqualTo("hello");
    }

    /// <summary>An empty reader still binds every declared column and returns no rows.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EmptyReaderReturnsNoRows()
    {
        var database = await CreateAsync(true);
        var rows = await database.Current.QuerySql("SELECT i, l, d, n, b, s FROM app_schema()", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
    }

    /// <summary>Activates a table function with all supported scalar column types.</summary>
    /// <param name="empty">Whether the reader returns no batches.</param>
    /// <returns>Activated database.</returns>
    private static async Task<Database> CreateAsync(bool empty)
    {
        ApplicationTableColumn[] columns =
        [
            new("i", typeof(int)),
            new("l", typeof(long)),
            new("d", typeof(double)),
            new("n", typeof(decimal)),
            new("b", typeof(bool)),
            new("s", typeof(string)),
        ];
        ApplicationTableReader reader = empty
            ? static (_, _) => Array.Empty<IReadOnlyList<object?[]>>().ToAsyncEnumerable()
            : static (_, _) => new IReadOnlyList<object?[]>[] { new object?[][] { [IntegerValue, LongValue, DoubleValue, DecimalValue, true, "hello"] } }.ToAsyncEnumerable();
        var function = new ApplicationTableFunction("app_schema", [], columns, reader);
        var database = new Database([], [new ApplicationTableExtension("schema_ext", "1.0.0", [function])]);
        _ = await database.ExecuteSqlAsync("LOAD schema_ext", CancellationToken.None);
        return database;
    }
}
