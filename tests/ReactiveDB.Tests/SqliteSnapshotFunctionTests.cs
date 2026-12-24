// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies deterministic SQLite application functions and snapshot-local binding.</summary>
public sealed class SqliteSnapshotFunctionTests
{
    /// <summary>Function used by the source schema.</summary>
    private const string Function = "calibrate";

    /// <summary>Source table.</summary>
    private const string Table = "readings";

    /// <summary>Virtual field.</summary>
    private const string Adjusted = "adjusted";

    /// <summary>Expression index.</summary>
    private const string IndexName = "ix_adjusted";

    /// <summary>Fixed argument count.</summary>
    private const int Pair = 2;

    /// <summary>Variable argument count.</summary>
    private const int Variable = -1;

    /// <summary>First virtual result.</summary>
    private const long First = 10;

    /// <summary>Second virtual result.</summary>
    private const long Second = 14;

    /// <summary>Checks function naming, signature limits and duplicate protection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Registration()
    {
        const int tooLong = 256;
        const int invalid = -2;
        await using var stream = new MemoryStream(SqliteFunctionFixture.Data());
        var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await using (snapshot)
        {
            await Assert.That(() => snapshot.RegisterFunction(string.Empty, Pair, Multiply)).Throws<ArgumentException>();
            await Assert.That(() => snapshot.RegisterFunction("a\0b", Pair, Multiply)).Throws<ArgumentException>();
            await Assert.That(() => snapshot.RegisterFunction(new('z', tooLong), Pair, Multiply)).Throws<ArgumentException>();
            await Assert.That(() => snapshot.RegisterFunction(Function, invalid, Multiply)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => snapshot.RegisterFunction(Function, SqliteFunctionScope.MaximumNodes, Multiply)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => snapshot.RegisterFunction(Function, Pair, null!)).Throws<ArgumentNullException>();
            snapshot.RegisterFunction("α", Pair, Multiply);
            snapshot.RegisterFunction("Α", Pair, Multiply);
            snapshot.RegisterFunction(Function, Pair, Multiply);
            await Assert.That(() => snapshot.RegisterFunction("CALIBRATE", Pair, Multiply)).Throws<ArgumentException>();
        }

        await Assert.That(() => snapshot.RegisterFunction(Function, Pair, Multiply)).Throws<ObjectDisposedException>();
    }

    /// <summary>Seeks validate the selected row and SQL reads see the same computed field.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SnapshotViews()
    {
        await using var stream = new MemoryStream(SqliteFunctionFixture.Data());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var seek = snapshot.SeekNamedIndexAsync(IndexName, [First], CancellationToken.None);
        await Assert.That(async () => await seek.SingleAsync()).Throws<NotSupportedException>();
        snapshot.RegisterFunction(Function, Variable, static (_, _) => throw new InvalidOperationException());
        snapshot.RegisterFunction("CaLiBrAtE", Pair, Multiply);
        var match = await seek.SingleAsync();
        await Assert.That(match[Adjusted]).IsEqualTo(First);
        const string query = "SELECT adjusted FROM sqlite_scan('input', 'readings') WHERE id = 2";
        var result = await snapshot.QuerySqliteAsync(query, CancellationToken.None).SingleAsync();
        await Assert.That(result[Adjusted]).IsEqualTo(Second);
    }

    /// <summary>Registration during profiling cannot alter the insertion pass.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StableImport()
    {
        const long count = 3;
        await using var stream = new MemoryStream(SqliteFunctionFixture.Data());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var installed = false;
        snapshot.RegisterFunction(Function, Variable, (args, token) =>
        {
            if (!installed)
            {
                installed = true;
                snapshot.RegisterFunction(Function, Pair, static (_, _) => 0L);
            }

            return Multiply(args, token);
        });
        var destination = new Database();
        var result = await SqliteMigration.ImportTablesAsync(destination, snapshot, [Table], 1, CancellationToken.None);
        await Assert.That(result.Rows).IsEqualTo(count);
        var rows = await destination.Current.QuerySql("SELECT adjusted FROM readings ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0][Adjusted]).IsEqualTo(First);
        await Assert.That(rows[1][Adjusted]).IsEqualTo(Second);
        await Assert.That(rows[^1][Adjusted]).IsNull();
        var later = await snapshot.ReadNamedRowsAsync(Table, CancellationToken.None).FirstAsync();
        await Assert.That(later[Adjusted]).IsEqualTo(0L);
        await Assert.That(async () => await snapshot.SeekNamedIndexAsync(IndexName, [Second], CancellationToken.None)
            .SingleAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Checks detached blob arguments and results, nested calls and SQLite storage classes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StorageValues()
    {
        await using var stream = new MemoryStream(SqliteFunctionFixture.Data());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        byte[] bytes = [1];
        snapshot.RegisterFunction("blob_source", 0, (_, _) => bytes);
        snapshot.RegisterFunction("change", 1, static (args, _) =>
        {
            var data = (byte[])args[0]!;
            data[0] = 0;
            return data;
        });
        snapshot.RegisterFunction("nan", 0, static (_, _) => double.NaN);
        snapshot.RegisterFunction("invalid", 0, static (_, _) => false);
        snapshot.RegisterFunction("copy", 1, static (args, _) => args[0]);
        var functions = snapshot.CaptureFunctions(CancellationToken.None);
        var row = new SqliteLogicalRow(1, [bytes]);
        var output = (byte[])Evaluate("blob_source()", functions, row)!;
        output[0] = 0;
        var changed = (byte[])Evaluate("change(v)", functions, row)!;
        await Assert.That(changed[0]).IsEqualTo((byte)0);
        await Assert.That(bytes[0]).IsEqualTo((byte)1);
        await Assert.That(Evaluate("copy(nan())", functions, row)).IsNull();
        await Assert.That(Evaluate("copy(1.0)", functions, row)).IsEqualTo(1.0);
        await Assert.That(Evaluate("copy('text')", functions, row)).IsEqualTo("text");
        await Assert.That(() => Evaluate("invalid()", functions, row)).Throws<InvalidOperationException>();
    }

    /// <summary>Short and wide callbacks each receive exactly their own arguments.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SignatureBoundaries()
    {
        const int maximum = SqliteFunctionScope.MaximumNodes - 1;
        const long shortValue = 4;
        const long wideValue = 5;
        await using var stream = new MemoryStream(SqliteFunctionFixture.Data());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        snapshot.RegisterFunction("last_arg", Variable, static (args, _) => args[^1]);
        snapshot.RegisterFunction("arity", Variable, static (args, _) => (long)args.Length);
        var functions = snapshot.CaptureFunctions(CancellationToken.None);
        var row = new SqliteLogicalRow(1, []);
        await Assert.That(Evaluate("last_arg(1,2,3,4)", functions, row)).IsEqualTo(shortValue);
        await Assert.That(Evaluate("last_arg(1,2,3,4,5)", functions, row)).IsEqualTo(wideValue);
        await Assert.That(Evaluate("last_arg(1,2,3,4,arity(1,2,3,4))", functions, row)).IsEqualTo(shortValue);
        var expression = $"arity({string.Join(',', Enumerable.Repeat("1", maximum))})";
        await Assert.That(Evaluate(expression, functions, row)).IsEqualTo((long)maximum);
    }

    /// <summary>Cancellation from the delegate prevents yielding the affected record.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CallbackCancellation()
    {
        await using var stream = new MemoryStream(SqliteFunctionFixture.Data());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        snapshot.RegisterFunction(Function, Pair, (_, token) =>
        {
            if (token == cancellation.Token)
            {
                cancellation.Cancel();
            }

            return 1L;
        });
        var rows = snapshot.ReadNamedRowsAsync(Table, cancellation.Token);
        await Assert.That(async () => await rows.FirstAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Evaluates one bound test expression.</summary>
    /// <param name="sql">Expression text.</param>
    /// <param name="scope">Captured functions.</param>
    /// <param name="row">Input record.</param>
    /// <returns>SQLite result.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static object? Evaluate(string sql, SqliteFunctionScope scope, SqliteLogicalRow row) =>
        SqliteGeneratedExpression.Bind(sql, static _ => static source => source.Values[0], scope)(row);

    /// <summary>Applies the fixture calibration.</summary>
    /// <param name="args">Input and scale.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Calibrated integer or null.</returns>
    private static object? Multiply(ReadOnlySpan<object?> args, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return (long?)args[0] * (long?)args[1];
    }
}
