// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks multiple-result enumeration within savepoint child sessions.</summary>
public sealed class RelationalResultsSavepointTests
{
    /// <summary>Completes or rolls back a child enumeration and reuses the parent session.</summary>
    /// <param name="fail">Whether to throw after reading the child result sets.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ChildResultsLeaveParentReusable(bool fail)
    {
        var connection = RelationalResultsFixture.Create();
        var database = new RelationalDatabase(() => connection);
        var failure = new IOException("child action failed");
        var childCount = 0;
        var parentCount = 0;
        await database.TransactionAsync(
            async (parent, token) =>
            {
                try
                {
                    await parent.SavepointAsync(
                        async (child, childToken) =>
                        {
                            var rows = await child.QueryMultipleAsync(RelationalResultsFixture.Configure, null, childToken).ToArrayAsync(childToken);
                            childCount = rows.Length;
                            const int finalSet = 2;
                            await Assert.That(rows[^1].ResultIndex).IsEqualTo(finalSet);
                            await Assert.That(rows[^1].Value["Name"]).IsNull();
                            if (fail)
                            {
                                throw failure;
                            }
                        },
                        token);
                }
                catch (IOException error)
                {
                    await Assert.That(fail).IsTrue();
                    await Assert.That(error).IsSameReferenceAs(failure);
                }

                var resumed = await parent.QueryMultipleAsync(RelationalResultsFixture.Configure, null, token).ToArrayAsync(token);
                parentCount = resumed.Length;
                const int firstValue = 10;
                await Assert.That(resumed[0].Value["Id"]).IsEqualTo(firstValue);
                await Assert.That(resumed[0].ResultIndex).IsEqualTo(0);
                await Assert.That(resumed[0].RowIndex).IsEqualTo(0L);
            },
            CancellationToken.None);
        const int totalRows = 4;
        await Assert.That(childCount).IsEqualTo(totalRows);
        await Assert.That(parentCount).IsEqualTo(totalRows);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.LastTransaction.RolledBack).IsFalse();
        await Assert.That(connection.LastTransaction.Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }
}
