// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks typed projection across heterogeneous relational result sets.</summary>
public sealed class RelationalResultsTypedTests
{
    /// <summary>Number of returned records.</summary>
    private const int RowCount = 4;

    /// <summary>Second result row's identifier.</summary>
    private const int SecondId = 20;

    /// <summary>First result row's identifier.</summary>
    private const int FirstId = 10;

    /// <summary>Index of the final result set after an empty set.</summary>
    private const int LastSet = 2;

    /// <summary>Index of the final output record.</summary>
    private const int LastRow = 3;

    /// <summary>Length of the final result set's non-null string.</summary>
    private const int TextLength = 5;

    /// <summary>Typed projectors receive set indexes and can return unrelated CLR values and null.</summary>
    /// <param name="transactional">Whether to read through a session inside a transaction.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task HeterogeneousValues(bool transactional)
    {
        var connection = RelationalResultsFixture.Create();
        var database = new RelationalDatabase(() => connection);
        var calls = new List<int>();
        object? Project(int set, IDataRecord record)
        {
            calls.Add(set);
            if (set == 0)
            {
                return record.GetInt32(0);
            }

            return record.IsDBNull(0) ? null : record.GetString(0);
        }

        var rows = await CollectAsync(database, transactional, Project);
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(string.Join(",", calls)).IsEqualTo("0,0,2,2");
        await Assert.That(rows[0].ResultIndex).IsEqualTo(0);
        await Assert.That(rows[0].RowIndex).IsEqualTo(0L);
        await Assert.That(rows[0].Value).IsEqualTo((object)FirstId);
        await Assert.That(rows[1].ResultIndex).IsEqualTo(0);
        await Assert.That(rows[1].RowIndex).IsEqualTo(1L);
        await Assert.That(rows[1].Value).IsEqualTo((object)SecondId);
        await Assert.That(rows[LastSet].ResultIndex).IsEqualTo(LastSet);
        await Assert.That(rows[LastSet].RowIndex).IsEqualTo(0L);
        await Assert.That(rows[LastSet].Value).IsEqualTo("third");
        await Assert.That(rows[LastRow].ResultIndex).IsEqualTo(LastSet);
        await Assert.That(rows[LastRow].RowIndex).IsEqualTo(1L);
        await Assert.That(rows[LastRow].Value).IsNull();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Null and default nullable values are returned as rows rather than terminating the stream.</summary>
    /// <param name="transactional">Whether to read through a session inside a transaction.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task NullableAndDefaultValues(bool transactional)
    {
        var connection = RelationalResultsFixture.Create();
        var database = new RelationalDatabase(() => connection);
        static int? Project(int set, IDataRecord record)
        {
            if (set == 0)
            {
                return record.GetInt32(0) == FirstId ? null : 0;
            }

            return record.IsDBNull(0) ? null : record.GetString(0).Length;
        }

        var rows = await CollectAsync(database, transactional, Project);
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0].Value).IsNull();
        await Assert.That(rows[1].Value).IsEqualTo((int?)0);
        await Assert.That(rows[LastSet].Value).IsEqualTo((int?)TextLength);
        await Assert.That(rows[LastRow].Value).IsNull();
        await Assert.That(rows[LastSet].ResultIndex).IsEqualTo(LastSet);
        await Assert.That(rows[LastRow].RowIndex).IsEqualTo(1L);
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Collects projected records from either database or transactional session.</summary>
    /// <typeparam name="T">Projected value type.</typeparam>
    /// <param name="database">Database under test.</param>
    /// <param name="transactional">Whether to use a session.</param>
    /// <param name="project">Result-set-aware projector.</param>
    /// <returns>Materialized result records.</returns>
    private static async Task<RelationalResult<T>[]> CollectAsync<T>(RelationalDatabase database, bool transactional, Func<int, IDataRecord, T> project)
    {
        if (!transactional)
        {
            return await database.QueryMultipleAsync(RelationalResultsFixture.Configure, null, project, CancellationToken.None).ToArrayAsync();
        }

        RelationalResult<T>[] rows = [];
        await database.TransactionAsync(
            async (session, token) => rows = await session.QueryMultipleAsync(RelationalResultsFixture.Configure, null, project, token).ToArrayAsync(token),
            CancellationToken.None);
        return rows;
    }
}
