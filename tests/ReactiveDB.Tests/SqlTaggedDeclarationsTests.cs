// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks malformed tuple and tagged union declarations.</summary>
public sealed class SqlTaggedDeclarationsTests
{
    /// <summary>Rejects malformed declarations, including nested declarations.</summary>
    /// <param name="type">Invalid column type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("TUPLE()")]
    [Arguments("TUPLE(INTEGER,)")]
    [Arguments("TUPLE(,INTEGER)")]
    [Arguments("TUPLE(INTEGER,,VARCHAR)")]
    [Arguments("TUPLE(INTEGER NOT NULL)")]
    [Arguments("TUPLE(INTEGER DEFAULT 1)")]
    [Arguments("TUPLE(INTEGER")]
    [Arguments("UNION()")]
    [Arguments("UNION(a INTEGER, A VARCHAR)")]
    [Arguments("UNION(a)")]
    [Arguments("UNION(a INTEGER, b)")]
    [Arguments("UNION(a INTEGER,)")]
    [Arguments("UNION(,a INTEGER)")]
    [Arguments("UNION(a INTEGER,,b VARCHAR)")]
    [Arguments("UNION(a INTEGER NOT NULL)")]
    [Arguments("UNION(a INTEGER PRIMARY KEY)")]
    [Arguments("UNION(a INTEGER UNIQUE)")]
    [Arguments("UNION(a INTEGER DEFAULT 1)")]
    [Arguments("UNION(a INTEGER CHECK(a > 0))")]
    [Arguments("UNION(a INTEGER REFERENCES other(id))")]
    [Arguments("UNION(a INTEGER")]
    [Arguments("TUPLE(UNION(a INTEGER, A VARCHAR))")]
    [Arguments("UNION(a TUPLE(INTEGER,))")]
    [Arguments("UNION(a TUPLE(UNION(x INTEGER, X VARCHAR)))")]
    public async Task Invalid(string type) =>
        await Assert.That(() => new SqlColumn($"v {type}", [], [])).Throws<FormatException>();

    /// <summary>Rejects excessive direct and combined aggregate nesting.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Depth()
    {
        const int cycle = 3;
        const string scalar = "INTEGER";
        var tuple = scalar;
        var union = scalar;
        var mixed = scalar;
        for (var i = 0; i <= SqlListType.MaximumDepth; i++)
        {
            tuple = $"TUPLE({tuple})";
            union = $"UNION(a {union})";
            mixed = (i % cycle) switch
            {
                0 => $"TUPLE({mixed})",
                1 => $"UNION(a {mixed})",
                _ => $"{mixed}[]",
            };
        }

        await Assert.That(() => new SqlColumn($"v {tuple}", [], [])).Throws<FormatException>();
        await Assert.That(() => new SqlColumn($"v {union}", [], [])).Throws<FormatException>();
        await Assert.That(() => new SqlColumn($"v {mixed}", [], [])).Throws<FormatException>();
    }
}
