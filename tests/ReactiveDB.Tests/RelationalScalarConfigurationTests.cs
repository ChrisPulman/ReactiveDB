// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks failed scalar configuration releases session admission and command ownership.</summary>
public sealed class RelationalScalarConfigurationTests
{
    /// <summary>Provider scalar used after a failed configuration.</summary>
    private const int ExpectedValue = 42;

    /// <summary>Selector for a throwing configure callback.</summary>
    private const int ThrowingConfiguration = 2;

    /// <summary>Each configuration failure disposes its command and permits subsequent work in the same transaction.</summary>
    /// <param name="kind">Connection replacement, blank SQL or throwing configuration.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(ThrowingConfiguration)]
    public async Task ConfigurationFailureLeavesSessionReusable(int kind)
    {
        var connection = new RecordingConnection();
        _ = connection.Results.Columns.Add("value", typeof(int));
        _ = connection.Results.Rows.Add(ExpectedValue);
        var database = new RelationalDatabase(() => connection);
        var failure = new InvalidOperationException("configuration failure");
        await database.TransactionAsync(
            async (session, token) =>
            {
                var operation = session.ExecuteScalarAsync(
                    command =>
                    {
                        if (kind == 0)
                        {
                            command.Connection = null;
                        }
                        else if (kind == 1)
                        {
                            command.CommandText = " \t ";
                        }
                        else
                        {
                            throw failure;
                        }
                    },
                    null,
                    token);
                if (kind == 1)
                {
                    await Assert.That(async () => await operation).Throws<ArgumentException>();
                }
                else
                {
                    var actual = await Assert.That(async () => await operation).Throws<InvalidOperationException>();
                    if (kind == ThrowingConfiguration)
                    {
                        await Assert.That(actual).IsSameReferenceAs(failure);
                    }
                }

                await Assert.That(connection.Commands.Count).IsEqualTo(1);
                await Assert.That(connection.Commands[0].Disposed).IsTrue();
                await Assert.That(connection.Events.Contains("ExecuteReader")).IsFalse();
                await Assert.That(connection.Disposed).IsFalse();
                var result = await session.ExecuteScalarAsync(static command => command.CommandText = "scalar", null, token);
                await Assert.That((int)result.Value!).IsEqualTo(ExpectedValue);
            },
            CancellationToken.None);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.LastTransaction.RolledBack).IsFalse();
        await Assert.That(connection.Disposed).IsTrue();
        await Assert.That(connection.Commands[1].Disposed).IsTrue();
    }
}
