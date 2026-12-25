// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Editing;

/// <summary>Checks what an undo does with rows that were changed again.</summary>
public sealed class UndoConflictTests
{
    /// <summary>Creates a table with four rows.</summary>
    private const string TableSql = "CREATE TABLE items (id INTEGER PRIMARY KEY, code VARCHAR, amount INTEGER);"
        + "INSERT INTO items VALUES (1, 'a', 1), (2, 'b', 2), (3, 'c', 3), (4, 'd', 4)";

    /// <summary>Later changes are replaced or kept, and the other rows return in both cases.</summary>
    /// <param name="policy">What happens to the later changes.</param>
    /// <param name="restored">Number of restored rows.</param>
    /// <param name="expected">Rows after the undo.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments(nameof(UndoConflictPolicy.Overwrite), 5, "1|a|1;2|b|2;3|c|3;4|d|4")]
    [Arguments(nameof(UndoConflictPolicy.Skip), 2, "1|later|9;2|b|2;3|again|7;4|d|4;5|new|6")]
    [Arguments(nameof(UndoConflictPolicy.Report), 0, "1|later|9;2|x|2;3|again|7;5|new|6")]
    public async Task LaterChangesFollowThePolicy(string policy, int restored, string expected)
    {
        await using var source = await NativeSource.OpenAsync(false, TableSql);
        var table = TestTable.Create("items", "id INTEGER!;code VARCHAR;amount INTEGER", "id", "main");
        using var log = new UndoLog(() => source.Current, source.WriteAsync, SqlDialects.Native, TimeProvider.System);
        _ = await log.WriteAsync(
            "Edit items",
            [table],
            static async (transaction, token) =>
            {
                _ = await transaction.ExecuteSqlAsync("UPDATE items SET code = 'x' WHERE id < 3", token);
                _ = await transaction.ExecuteSqlAsync("DELETE FROM items WHERE id > 2", token);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO items VALUES (5, 'y', 5)", token);
            },
            CancellationToken.None);
        _ = await source.ExecuteAsync("UPDATE items SET code = 'later', amount = 9 WHERE id = 1");
        _ = await source.ExecuteAsync("UPDATE items SET code = 'new', amount = 6 WHERE id = 5");
        _ = await source.ExecuteAsync("INSERT INTO items VALUES (3, 'again', 7)");
        var outcome = await log.UndoAsync(log.Entries.Value[0], Enum.Parse<UndoConflictPolicy>(policy), CancellationToken.None);
        await Assert.That(outcome.Restored).IsEqualTo(restored);
        await Assert.That(outcome.Conflicts.Count).IsEqualTo(policy == nameof(UndoConflictPolicy.Report) ? 1 + 1 + 1 : 0);
        await Assert.That(await source.TextAsync("SELECT * FROM items ORDER BY id")).IsEqualTo(expected);
    }
}
