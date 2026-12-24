// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks composite automatic indexes from table constraints.</summary>
public sealed class SqliteAutoCompositeTests
{
    /// <summary>Table name in each schema entry.</summary>
    private const string TableName = "sample";

    /// <summary>Built-in binary collation.</summary>
    private const string Binary = "BINARY";

    /// <summary>Built-in case-insensitive collation.</summary>
    private const string NoCase = "NOCASE";

    /// <summary>Built-in trailing-space collation.</summary>
    private const string RTrim = "RTRIM";

    /// <summary>Second automatic index slot.</summary>
    private const int Second = 2;

    /// <summary>Unavailable third slot in the deduplication fixture.</summary>
    private const int Third = 3;

    /// <summary>Nonzero schema root page.</summary>
    private const uint RootPage = 3;

    /// <summary>Preserves per-term collation and direction for named primary and unique constraints with conflict clauses.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NamedConstraintsPreserveCompositeTerms()
    {
        const string sql = """
            CREATE TABLE sample (
                a TEXT COLLATE NOCASE,
                b TEXT COLLATE RTRIM,
                c TEXT,
                CONSTRAINT "primary name" PRIMARY KEY (a DESC, b COLLATE BINARY ASC) ON CONFLICT FAIL,
                CONSTRAINT `unique name` UNIQUE (c COLLATE RTRIM DESC, a ASC, b COLLATE NOCASE DESC) ON CONFLICT REPLACE
            )
            """;
        await AssertTermsAsync(sql, 1, [(NoCase, true), (Binary, false)]);
        await AssertTermsAsync(sql, Second, [(RTrim, true), (NoCase, false), (NoCase, true)]);
    }

    /// <summary>Equivalent ordered keys share a slot even when their declared directions differ.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DuplicateCompositeKeyKeepsFirstDirections()
    {
        const string sql = """
            CREATE TABLE sample (
                a TEXT COLLATE NOCASE,
                b TEXT COLLATE RTRIM,
                c TEXT,
                CONSTRAINT first UNIQUE (a DESC, b ASC) ON CONFLICT IGNORE,
                CONSTRAINT second UNIQUE (a COLLATE NOCASE ASC, b COLLATE RTRIM DESC) ON CONFLICT IGNORE,
                CONSTRAINT third UNIQUE (b COLLATE BINARY DESC, c COLLATE NOCASE ASC) ON CONFLICT ABORT
            )
            """;
        await AssertTermsAsync(sql, 1, [(NoCase, true), (RTrim, false)]);
        await AssertTermsAsync(sql, Second, [(Binary, true), (NoCase, false)]);
        await Assert.That(static () => SqliteAutoIndex.Resolve(Entry(Third), sql)).Throws<NotSupportedException>();
    }

    /// <summary>Checks each ordered collation and direction in a resolved slot.</summary>
    /// <param name="sql">Source table declaration.</param>
    /// <param name="slot">Automatic index slot.</param>
    /// <param name="expected">Expected ordered key terms.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertTermsAsync(string sql, int slot, (string Collation, bool Descending)[] expected)
    {
        var actual = SqliteAutoIndex.Resolve(Entry(slot), sql);
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(actual[index].Collation).IsEqualTo(expected[index].Collation);
            await Assert.That(actual[index].Descending).IsEqualTo(expected[index].Descending);
        }
    }

    /// <summary>Creates an automatic-index schema entry for the supplied slot.</summary>
    /// <param name="slot">One-based index slot.</param>
    /// <returns>Schema entry.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static SqliteSchemaEntry Entry(int slot) => new("index", $"sqlite_autoindex_{TableName}_{slot}", TableName, RootPage, null);
}
