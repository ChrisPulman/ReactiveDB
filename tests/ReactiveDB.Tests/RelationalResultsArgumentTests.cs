// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks multi-result query arguments before enumeration.</summary>
public sealed class RelationalResultsArgumentTests
{
    /// <summary>Required command configuration parameter name.</summary>
    private const string Configure = "configure";

    /// <summary>Required projection parameter name.</summary>
    private const string Project = "project";

    /// <summary>Database overloads reject missing callbacks before acquiring a connection.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DatabaseRejectsNullDelegatesImmediately()
    {
        var acquired = false;
        var database = new RelationalDatabase(() =>
        {
            acquired = true;
            return RelationalResultsFixture.Create();
        });
        var untyped = await Assert.That(() => database.QueryMultipleAsync(null!, null, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(untyped!.ParamName).IsEqualTo(Configure);
        var typed = await Assert.That(() => database.QueryMultipleAsync(null!, null, static (_, record) => record.GetInt32(0), CancellationToken.None))
            .Throws<ArgumentNullException>();
        await Assert.That(typed!.ParamName).IsEqualTo(Configure);
        var projector = await Assert.That(() => database.QueryMultipleAsync<int>(RelationalResultsFixture.Configure, null, null!, CancellationToken.None))
            .Throws<ArgumentNullException>();
        await Assert.That(projector!.ParamName).IsEqualTo(Project);
        await Assert.That(acquired).IsFalse();
    }

    /// <summary>Session overloads validate eagerly without occupying the session operation slot.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SessionRejectsNullDelegatesImmediately()
    {
        var connection = RelationalResultsFixture.Create();
        var database = new RelationalDatabase(() => connection);
        await database.TransactionAsync(
            async (session, token) =>
            {
                var untyped = await Assert.That(() => session.QueryMultipleAsync(null!, null, token)).Throws<ArgumentNullException>();
                await Assert.That(untyped!.ParamName).IsEqualTo(Configure);
                var typed = await Assert.That(() => session.QueryMultipleAsync(null!, null, static (_, record) => record.GetInt32(0), token))
                    .Throws<ArgumentNullException>();
                await Assert.That(typed!.ParamName).IsEqualTo(Configure);
                var projector = await Assert.That(() => session.QueryMultipleAsync<int>(RelationalResultsFixture.Configure, null, null!, token))
                    .Throws<ArgumentNullException>();
                await Assert.That(projector!.ParamName).IsEqualTo(Project);
                await Assert.That(connection.Commands.Count).IsEqualTo(0);
                _ = await session.ExecuteAsync(RelationalResultsFixture.Configure, null, token);
            },
            CancellationToken.None);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }
}
