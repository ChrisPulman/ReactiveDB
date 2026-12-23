// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks multi-result parameter binding and trusted configuration boundaries.</summary>
public sealed class RelationalResultsBindingTests
{
    /// <summary>Null input parameter name.</summary>
    private const string Missing = "@missing";

    /// <summary>Text input parameter name.</summary>
    private const string TextParameter = "@text";

    /// <summary>Text that must be bound rather than interpolated.</summary>
    private const string Text = "x'; DROP TABLE records; --";

    /// <summary>Both owned dictionary and transactional typed streams retain bound values including null.</summary>
    /// <param name="transactional">Whether to use the typed session API.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BindsParametersForEveryResult(bool transactional)
    {
        var connection = RelationalResultsFixture.Create();
        var database = new RelationalDatabase(() => connection);
        var parameters = new Dictionary<string, object?> { [Missing] = null, [TextParameter] = Text };
        if (transactional)
        {
            await database.TransactionAsync(
                async (session, token) =>
                {
                    _ = await session.QueryMultipleAsync(RelationalResultsFixture.Configure, parameters, static (_, row) => row.FieldCount, token).ToArrayAsync(token);
                },
                CancellationToken.None);
        }
        else
        {
            _ = await database.QueryMultipleAsync(RelationalResultsFixture.Configure, parameters, CancellationToken.None).ToArrayAsync();
        }

        var command = connection.Commands[0];
        await Assert.That(command.Parameters[Missing].Value).IsSameReferenceAs(DBNull.Value);
        await Assert.That(command.Parameters[TextParameter].Value).IsEqualTo(Text);
        await Assert.That(command.CommandText.Contains(Text, StringComparison.Ordinal)).IsFalse();
        await Assert.That(command.Disposed).IsTrue();
    }

    /// <summary>A configuration callback cannot replace the operation's provider connection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsConnectionReplacement()
    {
        var connection = RelationalResultsFixture.Create();
        var database = new RelationalDatabase(() => connection);
        await Assert.That(async () => await database.QueryMultipleAsync(
            static command =>
            {
                RelationalResultsFixture.Configure(command);
                command.Connection = null;
            },
            null,
            CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>A blank configured command is rejected before executing a reader.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsBlankCommandInsideTransaction()
    {
        var connection = RelationalResultsFixture.Create();
        var database = new RelationalDatabase(() => connection);
        await Assert.That(() => database.TransactionAsync(
            static async (session, token) =>
            {
                _ = await session.QueryMultipleAsync(static command => command.CommandText = " ", null, token).ToArrayAsync(token);
            },
            CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        await Assert.That(connection.Events.Contains("ExecuteReader")).IsFalse();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
    }
}
