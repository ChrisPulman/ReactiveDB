// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies that multiple COPY sources form one atomic insertion.</summary>
public sealed class SqlCopyListAtomicityTests
{
    /// <summary>Missing fixture.</summary>
    private const string Missing = "missing";

    /// <summary>A multi-file import command.</summary>
    private const string Load = "COPY t FROM ['first.csv', 'second.csv'] (HEADER true)";

    /// <summary>Retains prior staged writes when a later source fails.</summary>
    /// <param name="failure">Failure to introduce in the second source.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("duplicate")]
    [Arguments(Missing)]
    [Arguments("conversion")]
    public async Task FailedListPreservesPriorTransactionWrites(string failure)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE t (id INTEGER PRIMARY KEY, memo VARCHAR)");
        _ = await root.ExecuteAsync("INSERT INTO t VALUES (1, 'committed')");
        await File.WriteAllTextAsync(root.Combine("first.csv"), "id,memo\n10,first\n11,next\n");
        if (failure != Missing)
        {
            var content = failure == "duplicate" ? "id,memo\n12,second\n10,duplicate\n" : "id,memo\n12,second\nprivate-source-value,rejected\n";
            await File.WriteAllTextAsync(root.Combine("second.csv"), content);
        }

        _ = await root.Database.WriteAsync(
            async (transaction, token) =>
            {
                _ = await transaction.ExecuteSqlAsync("INSERT INTO t VALUES (2, 'staged')", token);
                if (failure == Missing)
                {
                    await Assert.That(async () => await transaction.ExecuteSqlAsync(Load, token)).Throws<FileNotFoundException>();
                }
                else if (failure == "conversion")
                {
                    var error = await Assert.That(async () => await transaction.ExecuteSqlAsync(Load, token)).Throws<FormatException>();
                    await Assert.That(error!.Message).IsEqualTo("CSV record 4, column 'id' cannot be converted to its declared type.");
                    await Assert.That(error.InnerException).IsNull();
                    await Assert.That(error.ToString()).DoesNotContain("private-source-value");
                }
                else
                {
                    await Assert.That(async () => await transaction.ExecuteSqlAsync(Load, token)).Throws<InvalidOperationException>();
                }

                const int stagedId = 2;
                var staged = await transaction.QuerySql("SELECT id FROM t ORDER BY id", token).ToArrayAsync(token);
                await Assert.That(staged.Length).IsEqualTo(stagedId);
                await Assert.That(staged[0]["id"]).IsEqualTo(1);
                await Assert.That(staged[1]["id"]).IsEqualTo(stagedId);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO t VALUES (3, 'after failure')", token);
            },
            CancellationToken.None);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT id FROM t ORDER BY id"))
            .IsEquivalentTo(["id=Int32:1;", "id=Int32:2;", "id=Int32:3;"]);
    }
}
