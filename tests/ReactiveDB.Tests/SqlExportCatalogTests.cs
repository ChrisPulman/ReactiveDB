// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks which objects a database export can represent and that file errors do not reveal host paths.</summary>
public sealed class SqlExportCatalogTests
{
    /// <summary>Export statement.</summary>
    private const string Export = "EXPORT DATABASE 'out' (FORMAT json)";

    /// <summary>Import statement.</summary>
    private const string Import = "IMPORT DATABASE 'out'";

    /// <summary>Views that use the name of another view as a column name have no dependency on it.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ColumnNamesAreNotDependencies()
    {
        using var root = new TransferRoot();
        await SqlCatalogTestHelpers.SetupAsync(root.Database, "CREATE VIEW a AS SELECT 1 AS b; CREATE VIEW b AS SELECT 2 AS a; CREATE VIEW \"0 c\" AS SELECT a FROM b");
        _ = await root.ExecuteAsync(Export);
        var copy = root.Create();
        _ = await copy.ExecuteSqlAsync(Import, CancellationToken.None);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(copy.Current, "SELECT a FROM \"0 c\"")).IsEqualTo("2");
    }

    /// <summary>Temporary objects belong to the session and are not exported.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TemporaryObjectsAreNotExported()
    {
        using var root = new TransferRoot();
        await SqlCatalogTestHelpers.SetupAsync(
            root.Database,
            "CREATE TABLE kept (id INTEGER); CREATE TEMP TABLE private (id INTEGER); INSERT INTO private VALUES (1); CREATE TEMP VIEW hidden AS SELECT 1 AS one");
        await Assert.That(await root.ExecuteAsync(Export)).IsEqualTo(0);
        await Assert.That(await File.ReadAllTextAsync(root.Combine("out/schema.sql"))).IsEqualTo("CREATE TABLE kept (id INTEGER);\n");
    }

    /// <summary>A manifest cannot name an unknown sequence or a value outside its range.</summary>
    /// <param name="before">Manifest text.</param>
    /// <param name="after">Replacement.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("\"name\": \"ids\"", "\"name\": \"other\"")]
    [Arguments("\"current\": 3", "\"current\": 11")]
    [Arguments("\"current\": 3", "\"current\": 2")]
    public async Task SequenceValuesAreValidated(string before, string after)
    {
        using var root = new TransferRoot();
        await SqlCatalogTestHelpers.SetupAsync(root.Database, "CREATE SEQUENCE ids START 3 MINVALUE 3 MAXVALUE 10; CREATE TABLE t AS SELECT nextval('ids') AS id");
        _ = await root.ExecuteAsync(Export);
        var manifest = root.Combine("out/manifest.json");
        var text = await File.ReadAllTextAsync(manifest);
        await Assert.That(text).Contains(before);
        await File.WriteAllTextAsync(manifest, text.Replace(before, after, StringComparison.Ordinal));
        var copy = root.Create();
        await Assert.That(async () => await copy.ExecuteSqlAsync(Import, CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(copy.Current.Version).IsEqualTo(0L);
    }

    /// <summary>An input that cannot be opened keeps its error kind and hides the host path.</summary>
    /// <param name="input">Input literal.</param>
    /// <param name="error">Expected error.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("missing.csv", typeof(FileNotFoundException))]
    [Arguments("missing/in.csv", typeof(DirectoryNotFoundException))]
    [Arguments("missing/*.csv", typeof(DirectoryNotFoundException))]
    [Arguments("folder", typeof(UnauthorizedAccessException))]
    [Arguments("locked.csv", typeof(IOException))]
    public async Task InputErrorsHideThePath(string input, Type error)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE t (id INTEGER)");
        _ = Directory.CreateDirectory(root.Combine("folder"));
        await using var locked = new FileStream(root.Combine("locked.csv"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        var thrown = await Assert.That(async () => await root.ExecuteAsync($"COPY t FROM '{input}' (FORMAT csv)")).Throws<Exception>();
        await Assert.That(thrown!.GetType()).IsEqualTo(error);
        await Assert.That(thrown.ToString()).DoesNotContain(Path.GetFileName(root.Path));
    }

    /// <summary>Only a colon under the root is rejected, and only where it names a stream.</summary>
    /// <param name="relative">Path under the root.</param>
    /// <param name="streams">Whether the file system names streams with a colon.</param>
    /// <param name="rejected">Expected decision.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("folder/in.csv:notes", true, true)]
    [Arguments("folder/in.csv", true, false)]
    [Arguments("folder/in.csv:notes", false, false)]
    public async Task StreamNamesDependOnTheFileSystem(string relative, bool streams, bool rejected)
    {
        IOException? thrown = null;
        try
        {
            SqlFileAccess.RejectStream(relative, streams);
        }
        catch (IOException error)
        {
            thrown = error;
        }

        await Assert.That(thrown is not null).IsEqualTo(rejected);
    }

    /// <summary>A colon names an alternate data stream on Windows and an ordinary file elsewhere.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task AlternateStreamIsNotAFileName()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE t (id INTEGER)");
        await File.WriteAllTextAsync(root.Combine("in.csv"), "id\n1\n");
        var thrown = await Assert.That(async () => await root.ExecuteAsync("COPY t FROM './in.csv::$DATA' (FORMAT csv)")).Throws<Exception>();
        await Assert.That(thrown!.GetType()).IsEqualTo(OperatingSystem.IsWindows() ? typeof(IOException) : typeof(FileNotFoundException));
    }
}
