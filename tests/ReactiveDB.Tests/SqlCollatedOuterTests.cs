// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks collation and row preservation in SQL outer joins.</summary>
public sealed class SqlCollatedOuterTests
{
    /// <summary>Left outer join keyword.</summary>
    private const string Left = "LEFT";

    /// <summary>Right outer join keyword.</summary>
    private const string Right = "RIGHT";

    /// <summary>Full outer join keyword.</summary>
    private const string Full = "FULL";

    /// <summary>Left row identifier column.</summary>
    private const string LeftId = "left_id";

    /// <summary>Left key column.</summary>
    private const string LeftKey = "left_key";

    /// <summary>Right row identifier column.</summary>
    private const string RightId = "right_id";

    /// <summary>Right key column.</summary>
    private const string RightKey = "right_key";

    /// <summary>Matches duplicates under the derived collation while preserving unmatched and null keys and original spelling.</summary>
    /// <param name="kind">The outer join direction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The join direction is not supported.</exception>
    [Test]
    [Arguments(Left)]
    [Arguments(Right)]
    [Arguments(Full)]
    public async Task CollatedEqualityPreservesOuterRows(string kind)
    {
        var sql = "SELECT l.id AS left_id, l.k AS left_key, r.id AS right_id, r.k AS right_key "
            + "FROM (SELECT id, k COLLATE nocase.noaccent AS k FROM (VALUES (1, 'É'), (2, 'é'), (3, 'left'), (4, NULL)) source(id, k)) l "
            + $"{kind} JOIN (SELECT id, k FROM (VALUES (11, 'e'), (12, 'E'), (13, 'right'), (14, NULL)) source(id, k)) r "
            + "ON l.k = r.k ORDER BY left_id NULLS LAST, right_id NULLS LAST";

        const int secondLeft = 2;
        const int unmatchedLeft = 3;
        const int nullLeft = 4;
        const int firstRight = 11;
        const int secondRight = 12;
        const int unmatchedRight = 13;
        const int nullRight = 14;
        (int? LeftId, string? LeftKey, int? RightId, string? RightKey)[] matched =
        [
            (1, "É", firstRight, "e"),
            (1, "É", secondRight, "E"),
            (secondLeft, "é", firstRight, "e"),
            (secondLeft, "é", secondRight, "E"),
        ];
        (int? LeftId, string? LeftKey, int? RightId, string? RightKey)[] leftOnly = [(unmatchedLeft, "left", null, null), (nullLeft, null, null, null)];
        (int? LeftId, string? LeftKey, int? RightId, string? RightKey)[] rightOnly = [(null, null, unmatchedRight, "right"), (null, null, nullRight, null)];
        (int? LeftId, string? LeftKey, int? RightId, string? RightKey)[] expected = kind switch
        {
            Left => [.. matched, .. leftOnly],
            Right => [.. matched, .. rightOnly],
            Full => [.. matched, .. leftOnly, .. rightOnly],
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][LeftId]).IsEqualTo(expected[index].LeftId);
            await Assert.That(rows[index][LeftKey]).IsEqualTo(expected[index].LeftKey);
            await Assert.That(rows[index][RightId]).IsEqualTo(expected[index].RightId);
            await Assert.That(rows[index][RightKey]).IsEqualTo(expected[index].RightKey);
        }
    }
}
