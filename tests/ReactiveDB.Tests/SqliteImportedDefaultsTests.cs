// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Checks safe literal defaults on SQL tables imported from SQLite.</summary>
public sealed class SqliteImportedDefaultsTests
{
    /// <summary>Original physical integer value.</summary>
    private const long SourceInteger = 5;

    /// <summary>Original physical computed-default column value.</summary>
    private const long SourceExpressionValue = 9;

    /// <summary>Imported integer default.</summary>
    private const long DefaultInteger = -42;

    /// <summary>Imported real default.</summary>
    private const double DefaultReal = 1.5;

    /// <summary>Expression-default column.</summary>
    private const string ExpressionColumn = "unsafe";

    /// <summary>Text-default column.</summary>
    private const string TextColumn = "t";

    /// <summary>Literal defaults remain usable on later writes while unsupported expressions are omitted.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ImportedDefaultsApplyToOmittedFields()
    {
        await using var stream = Fixture();
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var destination = new Database();
        var result = await SqliteMigration.ImportTablesAsync(destination, source, ["samples"], 1, CancellationToken.None);
        await Assert.That(result.Rows).IsEqualTo(1L);

        _ = await destination.ExecuteSqlAsync("INSERT INTO samples(id) VALUES (2)", CancellationToken.None);
        _ = await destination.ExecuteSqlAsync("INSERT INTO samples(id, i, r, t) VALUES (3, NULL, NULL, NULL)", CancellationToken.None);
        var rows = await destination.Current.QuerySql("SELECT id, i, r, t, empty_text, n, unsafe FROM samples ORDER BY id", CancellationToken.None).ToArrayAsync();
        const int expectedRows = 3;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0]["i"]).IsEqualTo(SourceInteger);
        await Assert.That(rows[0][TextColumn]).IsEqualTo("source");
        await Assert.That(rows[0][ExpressionColumn]).IsEqualTo(SourceExpressionValue);
        await Assert.That(rows[1]["i"]).IsEqualTo(DefaultInteger);
        await Assert.That(rows[1]["r"]).IsEqualTo(DefaultReal);
        await Assert.That(rows[1][TextColumn]).IsEqualTo("O'Brien");
        await Assert.That(rows[1]["empty_text"]).IsEqualTo(string.Empty);
        await Assert.That(rows[1]["n"]).IsNull();
        await Assert.That(rows[1][ExpressionColumn]).IsNull();
        await Assert.That(rows[2]["i"]).IsNull();
        await Assert.That(rows[2]["r"]).IsNull();
        await Assert.That(rows[2][TextColumn]).IsNull();
    }

    /// <summary>Returns a SQLite snapshot with typed literal and unsupported expression defaults.</summary>
    /// <returns>Independent snapshot stream.</returns>
    /// <remarks>The source contains one explicit row and defaults for integer, real, escaped text, empty text,
    /// null and <c>abs(-7)</c>; the expression must never become a destination default.</remarks>
    private static MemoryStream Fixture()
    {
        const string encoded = "G/8DAMT3fz+9aTsgDRj3/h+hLWUrouKUQe5M6Fk34fv0QCjxhEILJeJaW1sctYg74EH4QHSoG974G8srSmatdDLSnik3hpN+ZcavcIAIbmYADkgIAXABSPiWDjz8/R8BIDoDnYHlT412js/P6ffygS6fVvqjnk4jcfhS4skIZzzeiLA/sNp1DsYy8i0pTqSCUU+qyGEp3nHbqvjly5ONZPj+7eWOJ5wST0Te88P7Hc84I4UMd5q4Md5JWwfmjrU/mq1LM13VyeaOB12Ox7KRyB3PB9NKQ0dQrEp1at1/2ra9n+e4AW2QzGvaBe2cnoO23PcbTIfzSU1HE53qYLYH";
        using var input = new MemoryStream(Convert.FromBase64String(encoded));
        using var compressed = new BrotliStream(input, CompressionMode.Decompress);
        var output = new MemoryStream();
        compressed.CopyTo(output);
        output.Position = 0;
        return output;
    }
}
