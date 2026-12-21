// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Checks invalid foreign-key bindings during SQLite table import.</summary>
public sealed class SqliteImportInvalidKeyTests
{
    /// <summary>Offline SQLite snapshot with foreign key enforcement disabled at creation.
    /// parent_loose.loose is not unique, child_type.ref is text while its parent key is integer,
    /// and child_missing references an absent parent column. All source tables are empty.</summary>
    private const string Fixture =
        "G/8RQJ4Htq1jLUTbGGdWQwObf/HQd6M/7TZbEI+GWhH3PAw8o1M9I7b5D16KzX8meZ40q9Ydca3QKrlUyZyBc23/czOQBij8f"
        + "m2KA+lFAa0lHHhgEzjywFJZ+w7Q7t0wveQBuJJxHctv4nugFj0YGEZ7BEiwAoDpnpHgqlOzZxDxh6XlOT+wMXsCzpaVz7PNZHa"
        + "4eD6q1g7Zih5hiAhN6yCt8n1k40/WX8zmxXyrvzHmqhpSONTKOSyBVhw3oWWQJ6jXo9/zFRObFt8l4+rgpNAskm4cVSySu1E4"
        + "jr0rzdgsP6sAw//PRoBsGzApJ9/OgB5qMvExQObiVYyY8+4+Ko5p8NoE0NIet5VlSODvTDjlVy29AcJKHL6CP5omFS/rSEHHZ3"
        + "FGlcu0uQrx94C9M82/EnGgd4vGrWCnt8QLRlEi7e0siVvLWA7dae5F6WdtVqj75rB7BwA=";

    /// <summary>Invalid references reject the complete import before publishing any table.</summary>
    /// <param name="parent">Selected source parent.</param>
    /// <param name="child">Selected source child.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("parent_loose", "child_loose")]
    [Arguments("parent_type", "child_type")]
    [Arguments("parent_missing", "child_missing")]
    public async Task InvalidSelectedReferenceDoesNotPublish(string parent, string child)
    {
        await using var stream = OpenFixture();
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var destination = new Database();
        _ = await destination.ExecuteSqlAsync("CREATE TABLE existing (id INTEGER)", CancellationToken.None);
        _ = await destination.ExecuteSqlAsync("INSERT INTO existing VALUES (1)", CancellationToken.None);
        var before = destination.Current;
        await Assert.That(async () => await SqliteMigration.ImportTablesAsync(destination, source, [parent, child], 1, CancellationToken.None))
            .Throws<FormatException>();
        await Assert.That(destination.Current).IsSameReferenceAs(before);
        await Assert.That(destination.Current.Names).DoesNotContain(parent);
        await Assert.That(destination.Current.Names).DoesNotContain(child);
        var retained = await destination.Current.QuerySql("SELECT id FROM existing", CancellationToken.None).SingleAsync();
        await Assert.That(retained["id"]).IsEqualTo(1);
        var info = await source.DescribeTableAsync(child, CancellationToken.None);
        await Assert.That(info.Name).IsEqualTo(child);
    }

    /// <summary>Creates an independent snapshot stream from the portable fixture.</summary>
    /// <returns>Readable source stream.</returns>
    private static MemoryStream OpenFixture()
    {
        using var compressed = new MemoryStream(Convert.FromBase64String(Fixture));
        using var decoder = new BrotliStream(compressed, CompressionMode.Decompress);
        var output = new MemoryStream();
        decoder.CopyTo(output);
        output.Position = 0;
        return output;
    }
}
