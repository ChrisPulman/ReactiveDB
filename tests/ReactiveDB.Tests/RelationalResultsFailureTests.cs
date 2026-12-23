// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks provider failures and session recovery during multiple-result queries.</summary>
public sealed class RelationalResultsFailureTests
{
    /// <summary>Number of rows across the populated result sets.</summary>
    private const int RowCount = 4;

    /// <summary>Third result-set index, after an empty set.</summary>
    private const int ThirdSet = 2;

    /// <summary>First integer returned by the fixture.</summary>
    private const int FirstId = 10;

    /// <summary>Provider reader failures propagate and release owned resources.</summary>
    /// <param name="typed">Whether to use typed projection.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ProviderFailureReleasesResources(bool typed)
    {
        var failure = new DataException("execute failed");
        var connection = new RecordingConnection { ExecuteFailure = failure };
        var database = new RelationalDatabase(() => connection);
        var thrown = await Assert.That(() => ReadAsync(database, typed)).Throws<DataException>();
        await Assert.That(thrown).IsSameReferenceAs(failure);
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Connection opening failures propagate before a command is created.</summary>
    /// <param name="typed">Whether to use typed projection.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task OpenFailureReleasesConnection(bool typed)
    {
        var failure = new DataException("open failed");
        var connection = new RecordingConnection { OpenFailure = failure };
        var database = new RelationalDatabase(() => connection);
        var thrown = await Assert.That(() => ReadAsync(database, typed)).Throws<DataException>();
        await Assert.That(thrown).IsSameReferenceAs(failure);
        await Assert.That(connection.Commands.Count).IsEqualTo(0);
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>A caught execution failure releases the session for a successful subsequent query.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SessionRecoversAfterProviderFailure()
    {
        var failure = new DataException("execute failed");
        var connection = RelationalResultsFixture.Create();
        connection.ExecuteFailure = failure;
        var database = new RelationalDatabase(() => connection);
        await database.TransactionAsync(
            async (session, token) =>
            {
                var thrown = await Assert.That(async () => await session.QueryMultipleAsync(RelationalResultsFixture.Configure, null, token).ToArrayAsync(token)).Throws<DataException>();
                await Assert.That(thrown).IsSameReferenceAs(failure);
                await Assert.That(connection.Commands[0].Disposed).IsTrue();
                connection.ExecuteFailure = null;
                var rows = await session.QueryMultipleAsync(RelationalResultsFixture.Configure, null, token).ToArrayAsync(token);
                await Assert.That(rows.Length).IsEqualTo(RowCount);
                await Assert.That(rows[0].ResultIndex).IsEqualTo(0);
                await Assert.That(rows[0].RowIndex).IsEqualTo(0L);
                await Assert.That(rows[0].Value["Id"]).IsEqualTo(FirstId);
                await Assert.That(rows[ThirdSet].ResultIndex).IsEqualTo(ThirdSet);
                await Assert.That(rows[ThirdSet].RowIndex).IsEqualTo(0L);
                await Assert.That(rows[ThirdSet].Value["Name"]).IsEqualTo("third");
                await Assert.That(connection.Commands[1].Transaction).IsSameReferenceAs(connection.LastTransaction);
                await Assert.That(connection.Commands[1].Reader!.IsClosed).IsTrue();
                await Assert.That(connection.Commands[1].Disposed).IsTrue();
            },
            CancellationToken.None);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.LastTransaction.RolledBack).IsFalse();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Enumerates either public database overload.</summary>
    /// <param name="database">Database to query.</param>
    /// <param name="typed">Whether to project typed rows.</param>
    /// <returns>Test completion.</returns>
    private static async Task ReadAsync(RelationalDatabase database, bool typed)
    {
        if (typed)
        {
            _ = await database.QueryMultipleAsync(
                RelationalResultsFixture.Configure,
                null,
                static (_, record) => record.GetInt32(0),
                CancellationToken.None).ToArrayAsync();
            return;
        }

        _ = await database.QueryMultipleAsync(RelationalResultsFixture.Configure, null, CancellationToken.None).ToArrayAsync();
    }
}
