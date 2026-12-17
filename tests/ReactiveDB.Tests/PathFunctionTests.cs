// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace ReactiveDB.Tests;

/// <summary>Checks portable path readers.</summary>
public sealed class PathFunctionTests
{
    /// <summary>Checks components and separator selection.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task Components()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT parse_path('a/b/c')[2], parse_filename('a/b.csv'), parse_filename('a/b.csv',true), "
            + "parse_dirname('a/b/c'), parse_dirpath('a/b/c'), parse_dirname('a'), parse_dirpath('a'), "
            + "parse_filename('a',true), parse_filename('a',false), parse_filename('a/',true)",
            [["b", "b.csv", "b", "a", "a/b", string.Empty, string.Empty, "a", "a", string.Empty]]);
        await GroupingAssertions.CheckAsync(
            "SELECT parse_filename('a/b',false,'forward_slash'), parse_filename('a\\b',false,'backslash'), "
            + "parse_filename('a',false,'system'), parse_filename(NULL), parse_path(NULL)",
            [["b", "b", "a", null, null]]);
    }

    /// <summary>Checks root paths and default options.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Roots() =>
        GroupingAssertions.CheckAsync(
            "SELECT parse_path('/a//b/')[1], parse_path('/a//b/')[3], length(parse_path('')), parse_path('/')[1], parse_dirname('/a'), parse_dirpath('/'), "
            + "parse_dirpath('/a'), parse_filename('/a.txt',NULL,NULL), "
            + "parse_filename('a/b','forward_slash'), parse_path('a/b',NULL)[2], parse_path('a/b','other')[2]",
            [["/", "b", 0L, "/", "/", "/", string.Empty, "a.txt", "b", "b", "b"]]);

    /// <summary>Rejects invalid calls.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[] { "parse_path()", "parse_path('a','b','c')", "parse_filename('a',false,'bad','x')" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {sql}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
