// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks filename predicates against files held exclusively open.</summary>
public sealed class FileNamePruningTests
{
    /// <summary>Uses the projected relative path for both table and whole-file readers.</summary>
    /// <param name="reader">Source expression.</param>
    /// <param name="column">Virtual column.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_csv('log/*.csv', filename=true)", "filename")]
    [Arguments("read_csv('log/*.csv', filename='origin', hive_partitioning=true)", "origin")]
    [Arguments("read_text('log/*.csv')", "filename")]
    [Arguments("read_blob('log/*.csv')", "filename")]
    public async Task LeavesOtherFilesClosed(string reader, string column)
    {
        using var files = await PartitionedFiles.CreateAsync();
        await using var denied = PartitionedFiles.Deny(await files.WriteAsync("log/a.csv", "id\n1\n"));
        _ = await files.WriteAsync("log/b.csv", "id\n2\n");
        var rows = await files.QueryAsync($"SELECT {column} FROM {reader} AS f WHERE f.{column} = 'log/b.csv'");
        await Assert.That(rows).IsEquivalentTo([$"{column}=log/b.csv"]);
    }

    /// <summary>Rejects ambiguous virtual names even before pruning.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsShadowing()
    {
        using var files = await PartitionedFiles.CreateAsync();
        _ = await files.WriteAsync("filename=x/data.csv", "id\n2\n");
        await Assert.That(() => files.QueryAsync("SELECT * FROM read_csv('filename=x/data.csv', filename=true, hive_partitioning=true) WHERE filename='x'")).Throws<FormatException>();
    }
}
