// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks conservative normalization of bound local file sources.</summary>
public sealed class FilePredicateTests
{
    /// <summary>Private source name supplied by the file call binder.</summary>
    private const string Source = "__file_source_0";

    /// <summary>Replaces only the source and its alias while retaining the predicate.</summary>
    /// <param name="statement">Bound SQL statement.</param>
    /// <param name="expected">Statement for the Parquet pruning parser.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT COUNT(*) AS n FROM __file_source_0 AS p WHERE x > 5", "SELECT COUNT(*) AS n FROM input WHERE x > 5")]
    [Arguments("SELECT id FROM __file_source_0 WHERE id = 12", "SELECT id FROM input WHERE id = 12")]
    [Arguments("SELECT * FROM __file_source_0 AS p WHERE id >= 12", "SELECT * FROM input WHERE id >= 12")]
    [Arguments("SELECT id FROM __file_source_0 p WHERE id = 12 ORDER BY id DESC", "SELECT id FROM input WHERE id = 12 ORDER BY id DESC")]
    [Arguments("SELECT COUNT(*) FROM __file_source_0 AS p WHERE p.id = 12", "SELECT COUNT(*) FROM input WHERE p.id = 12")]
    [Arguments("SELECT id FROM __file_source_0 AS p WHERE note = 'FROM __file_source_0'", "SELECT id FROM input WHERE note = 'FROM __file_source_0'")]
    public async Task NormalizesOnlyTheBoundSource(string statement, string expected) =>
        await Assert.That(SqlFilePredicate.Normalize(statement, Source)).IsEqualTo(expected);

    /// <summary>Does not offer complex queries or a different relation to the pruning parser.</summary>
    /// <param name="statement">Unsupported or mismatched bound SQL.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT id FROM __file_source_1 WHERE id = 12")]
    [Arguments("SELECT id FROM __file_source_0_extra WHERE id = 12")]
    [Arguments("SELECT id FROM __file_source_0 AS p JOIN other AS q ON p.id = q.id WHERE id = 12")]
    [Arguments("SELECT id FROM __file_source_0, other WHERE id = 12")]
    [Arguments("SELECT id FROM (SELECT id FROM __file_source_0) AS p WHERE id = 12")]
    [Arguments("SELECT id FROM __file_source_0 WHERE id IN (SELECT id FROM other)")]
    [Arguments("SELECT id FROM __file_source_0 WHERE id = 12 UNION SELECT id FROM other")]
    [Arguments("SELECT id FROM __file_source_0 WHERE id = 12; SELECT 1")]
    [Arguments("SELECT DISTINCT id FROM __file_source_0 WHERE id = 12")]
    public async Task UnsupportedShapesDoNotProducePruningSql(string statement) =>
        await Assert.That(SqlFilePredicate.Normalize(statement, Source)).IsEqualTo(string.Empty);

    /// <summary>The default alias emitted by file-call binding is removed before pruning.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NormalizesRealFileCallBinding()
    {
        var bound = SqlFileCalls.Bind("SELECT id FROM read_parquet('items.parquet') WHERE id = 12");
        await Assert.That(bound.Sources.Count).IsEqualTo(1);
        await Assert.That(bound.Sources.ContainsKey(Source)).IsTrue();
        await Assert.That(SqlFilePredicate.Normalize(bound.Sql, Source)).IsEqualTo("SELECT id FROM input WHERE id = 12");
    }
}
