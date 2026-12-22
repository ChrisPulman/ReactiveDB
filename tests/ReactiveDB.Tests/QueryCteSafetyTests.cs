// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks CTE safety classification and application source replay.</summary>
public sealed class QueryCteSafetyTests
{
    /// <summary>Version of the application table bundle.</summary>
    private const string BundleVersion = "1.0.0";

    /// <summary>Expected number of consumers of a shared source.</summary>
    private const int Consumers = 2;

    /// <summary>Distinguishes actual volatile calls and application sources from quoted or unrelated text.</summary>
    /// <param name="sql">Definition body.</param>
    /// <param name="expected">Expected materialization decision.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT 1", false)]
    [Arguments("SELECT 'RANDOM()'", false)]
    [Arguments("SELECT \"__application_table_0\"", false)]
    [Arguments("SELECT unrelated(1), 'nextval(''x'')'", false)]
    [Arguments("SELECT random, 'random()'", false)]
    [Arguments("SELECT RANDOM()", true)]
    [Arguments("SELECT nextval('ids')", true)]
    [Arguments("SELECT id FROM __application_table_0", true)]
    public async Task Classification_RespectsQuotedTokens(string sql, bool expected) =>
        await Assert.That(SqlCteSafety.RequiresMaterialization(sql, null)).IsEqualTo(expected);

    /// <summary>Quoted volatile-looking text does not prevent a pure source from stopping at a limit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QuotedCall_DoesNotForceMaterialization()
    {
        var source = new CountingSource();
        IReadOnlyDictionary<string, Func<int, object?>> columns = new Dictionary<string, Func<int, object?>> { ["id"] = static row => row };
        const string sql = "WITH q AS NOT MATERIALIZED (SELECT id, 'RANDOM()' AS text FROM input) SELECT id FROM q LIMIT 1";
        var rows = await source.Read().QuerySql(sql, columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(source.Yields).IsEqualTo(1);
    }

    /// <summary>Shares a single application-table scan across two CTE references.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ApplicationTable_IsReadOncePerExecution()
    {
        var calls = 0;
        var function = new ApplicationTableFunction("app_rows", [], [new("id", typeof(int))], Read);
        var db = new Database([], [new ApplicationTableExtension("rows", BundleVersion, [function])]);
        _ = await db.ExecuteSqlAsync("LOAD rows", CancellationToken.None);
        const string sql = "WITH q AS NOT MATERIALIZED (SELECT id FROM app_rows()) SELECT id FROM q UNION ALL SELECT id FROM q";
        var query = db.Current.QuerySql(sql, CancellationToken.None);
        var first = await query.ToArrayAsync();
        await Assert.That(first.Length).IsEqualTo(Consumers);
        await Assert.That(first[0]["id"]).IsEqualTo(1);
        await Assert.That(first[1]["id"]).IsEqualTo(1);
        await Assert.That(calls).IsEqualTo(1);
        var second = await query.ToArrayAsync();
        await Assert.That(second.Length).IsEqualTo(Consumers);
        await Assert.That(second[0]["id"]).IsEqualTo(Consumers);
        await Assert.That(second[1]["id"]).IsEqualTo(Consumers);
        await Assert.That(calls).IsEqualTo(Consumers);

        async IAsyncEnumerable<IReadOnlyList<object?[]>> Read(ApplicationTableScan _, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.CompletedTask;
            calls++;
            yield return new object?[][] { [calls] };
        }
    }

    /// <summary>Counts values consumed from a reusable input.</summary>
    private sealed class CountingSource
    {
        /// <summary>Gets the number of values yielded.</summary>
        public int Yields { get; private set; }

        /// <summary>Produces two values.</summary>
        /// <returns>Source values.</returns>
        public async IAsyncEnumerable<int> Read()
        {
            await Task.CompletedTask;
            Yields++;
            yield return 1;
            Yields++;
            yield return Consumers;
        }
    }
}
