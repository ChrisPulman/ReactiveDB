// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies COPY FROM leaf glob expansion through a granted root.</summary>
public sealed class SqlCopyGlobTests
{
    /// <summary>Create Table fixture.</summary>
    private const string CreateTable = "CREATE TABLE t (id INTEGER)";

    /// <summary>Read Ids fixture.</summary>
    private const string ReadIds = "SELECT id FROM t";

    /// <summary>First Input fixture.</summary>
    private const string FirstInput = "id\n1\n";

    /// <summary>Second Input fixture.</summary>
    private const string SecondInput = "id\n2\n";

    /// <summary>Star expansion sorts names ordinally, matches case sensitively and does not recurse.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task StarMatchesOnlyLeafFilesInOrdinalOrder()
    {
        const long expectedRows = 3;
        using var root = new TransferRoot();
        _ = Directory.CreateDirectory(root.Combine("nested"));
        await File.WriteAllTextAsync(root.Combine("b.csv"), "id\n3\n");
        await File.WriteAllTextAsync(root.Combine("A.csv"), FirstInput);
        await File.WriteAllTextAsync(root.Combine("a1.csv"), SecondInput);
        await File.WriteAllTextAsync(root.Combine("z.CSV"), "id\n4\n");
        await File.WriteAllTextAsync(root.Combine("nested/x.csv"), "id\n5\n");
        _ = await root.ExecuteAsync(CreateTable);

        await Assert.That(await root.ExecuteAsync("COPY t FROM '*.csv' (HEADER true)")).IsEqualTo(expectedRows);
        var rows = await TransferRoot.RowsAsync(root.Database.Current, ReadIds);
        await Assert.That(string.Join("|", rows)).IsEqualTo("id=Int32:1;|id=Int32:2;|id=Int32:3;");
    }

    /// <summary>Question marks match exactly one character in a subdirectory leaf.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task QuestionMarkMatchesOneCharacterInSubdirectory()
    {
        const long expectedRows = 2;
        using var root = new TransferRoot();
        _ = Directory.CreateDirectory(root.Combine("sub"));
        await File.WriteAllTextAsync(root.Combine("sub/part2.csv"), SecondInput);
        await File.WriteAllTextAsync(root.Combine("sub/part1.csv"), FirstInput);
        await File.WriteAllTextAsync(root.Combine("sub/part10.csv"), "id\n10\n");
        await File.WriteAllTextAsync(root.Combine("sub/part.csv"), "id\n11\n");
        _ = await root.ExecuteAsync(CreateTable);

        await Assert.That(await root.ExecuteAsync("COPY t FROM 'sub/part?.csv' (HEADER true)")).IsEqualTo(expectedRows);
        var rows = await TransferRoot.RowsAsync(root.Database.Current, ReadIds);
        await Assert.That(string.Join("|", rows)).IsEqualTo("id=Int32:1;|id=Int32:2;");
    }

    /// <summary>Literal and glob list entries preserve list order and repeated paths.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MixedListPreservesExpansionAndRepetitionOrder()
    {
        const long expectedRows = 4;
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("literal.csv"), "id\n9\n");
        await File.WriteAllTextAsync(root.Combine("part2.csv"), SecondInput);
        await File.WriteAllTextAsync(root.Combine("part1.csv"), FirstInput);
        _ = await root.ExecuteAsync(CreateTable);

        await Assert.That(await root.ExecuteAsync("COPY t FROM ['literal.csv', 'part*.csv', 'literal.csv'] (HEADER true)")).IsEqualTo(expectedRows);
        var rows = await TransferRoot.RowsAsync(root.Database.Current, ReadIds);
        await Assert.That(string.Join("|", rows)).IsEqualTo("id=Int32:9;|id=Int32:1;|id=Int32:2;|id=Int32:9;");
    }

    /// <summary>A glob without matches fails without inserting rows.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MissingGlobRaisesFileNotFound()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("present.csv"), FirstInput);
        _ = await root.ExecuteAsync(CreateTable);
        var version = root.Database.Current.Version;

        await Assert.That(async () => await root.ExecuteAsync("COPY t FROM 'missing*.csv' (HEADER true)")).Throws<FileNotFoundException>();
        await Assert.That(root.Database.Current.Version).IsEqualTo(version);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, ReadIds)).IsEmpty();
    }
}
