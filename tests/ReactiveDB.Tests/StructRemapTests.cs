// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks target directed struct remapping.</summary>
public sealed class StructRemapTests
{
    /// <summary>Converted value.</summary>
    private const long Seven = 7;

    /// <summary>Nested value.</summary>
    private const int Three = 3;

    /// <summary>Applies names, defaults and target casts.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Remap() => GroupingAssertions.CheckAsync(
        "SELECT struct_extract(remap_struct(struct_pack(a := 7, b := NULL), CAST(NULL AS STRUCT(x BIGINT, b INTEGER, z VARCHAR)), struct_pack(x := 'a'), struct_pack(z := 'default')), 'x'), "
        + "struct_extract(remap_struct(struct_pack(a := NULL), CAST(NULL AS STRUCT(a INTEGER)), NULL, struct_pack(a := 42)), 'a'), "
        + "remap_struct(NULL, CAST(NULL AS STRUCT(a INTEGER)), NULL, NULL)",
        [[Seven, null, null]]);

    /// <summary>Remaps nested records and collection children.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Nested() => GroupingAssertions.CheckAsync(
        "SELECT struct_extract(struct_extract(remap_struct(struct_pack(old := struct_pack(a := 3)), CAST(NULL AS STRUCT(new STRUCT(b INTEGER))), struct_pack(new := row('old', "
        + "struct_pack(b := 'a'))), NULL), 'new'), 'b'), "
        + "struct_extract(remap_struct([struct_pack(a := 3)], CAST(NULL AS STRUCT(b INTEGER)[1]), struct_pack(list := struct_pack(b := 'a')), NULL)[1], 'b')",
        [[Three, Three]]);

    /// <summary>Materializes a declared composite cast.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TargetCast() => GroupingAssertions.CheckAsync(
        "SELECT struct_extract(CAST(struct_pack(a := 1) AS STRUCT(a INTEGER)), 'a')",
        [[1]]);

    /// <summary>Rejects malformed bindings and invalid conversions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[]
        {
            "SELECT remap_struct(1, ABS(1.5), NULL, NULL)",
            "SELECT remap_struct(struct_pack(a := 1), CAST(NULL AS STRUCT(a INTEGER)), NULL, 4)",
            "SELECT remap_struct(1, CAST(NULL AS INTEGER[]), NULL, NULL)",
            "SELECT remap_struct('x', CAST(NULL AS INTEGER[]), NULL, NULL)",
            "SELECT remap_struct(1, CAST(NULL AS INTEGER), struct_pack(a := 'x'), NULL)",
            "SELECT remap_struct(1, CAST(NULL AS INTEGER), NULL, struct_pack(a := 1))",
            "SELECT CAST(NULL AS STRUCT(a INTEGER",
            "SELECT remap_struct()",
            "SELECT remap_struct(1, NULL, NULL, NULL)",
            "SELECT remap_struct(struct_pack(a := 1), CAST(NULL AS STRUCT(b INTEGER)), NULL, NULL)",
            "SELECT remap_struct(struct_pack(a := 1), CAST(NULL AS STRUCT(a INTEGER)), struct_pack(a := 1), NULL)",
            "SELECT remap_struct(struct_pack(a := 1), CAST(NULL AS STRUCT(a INTEGER)), struct_pack(z := 'a'), NULL)",
            "SELECT remap_struct(struct_pack(a := 'bad'), CAST(NULL AS STRUCT(a INTEGER)), NULL, NULL)",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }
}
