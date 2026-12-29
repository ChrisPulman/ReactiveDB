// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks every managed child-resource opening route against the host grant.</summary>
public sealed class ManagedSqlGrantTests
{
    /// <summary>Relative path of the test table.</summary>
    private const string TablePath = "table";

    /// <summary>Fixture SQL type.</summary>
    private const string IntegerType = "INTEGER";

    /// <summary>Duplicate-name decoder scenario.</summary>
    private const int DuplicateScenario = 2;

    /// <summary>Only Open accepts null to select the original input.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RequiresChildReference()
    {
        using var root = new TransferRoot();
        var context = new SqlFileReaderContext(SqlFileAccess.Grant(root.Path)!, TablePath);
        await Assert.That(() => context.Resolve(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => context.OpenTableResource(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => context.Open(" ")).Throws<ArgumentException>();
        await Assert.That(() => context.OpenTableResource(string.Empty)).Throws<ArgumentException>();
    }

    /// <summary>Workbook metadata-style child paths never escape the grant.</summary>
    /// <param name="reference">Forbidden child reference.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("https://example.invalid/file")]
    [Arguments("file:///outside")]
    [Arguments("//server/share/file")]
    [Arguments("s3:bucket/file")]
    public async Task RejectsRemoteChildResources(string reference)
    {
        using var root = new TransferRoot();
        var grant = SqlFileAccess.Grant(root.Path)!;
        var context = new SqlFileReaderContext(grant, TablePath);
        await Assert.That(() => context.Open(reference)).Throws<NotSupportedException>();
        await Assert.That(() => context.OpenTableResource(reference)).Throws<NotSupportedException>();
    }

    /// <summary>All resource open routes check traversal and existing junctions or symbolic links.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsTraversalAndLinks()
    {
        using var root = new TransferRoot();
        using var outside = new TransferRoot();
        var context = new SqlFileReaderContext(SqlFileAccess.Grant(root.Path)!, TablePath);
        await Assert.That(() => context.Open("../outside")).Throws<UnauthorizedAccessException>();
        await Assert.That(() => context.OpenTableResource("../../outside")).Throws<UnauthorizedAccessException>();
        var link = root.Combine("linked");
        _ = Directory.CreateSymbolicLink(link, outside.Path);
        await Assert.That(() => context.Open("linked/file")).Throws<UnauthorizedAccessException>();
        await Assert.That(() => context.OpenTableResource("../linked/file")).Throws<UnauthorizedAccessException>();
        Directory.Delete(link);
    }

    /// <summary>Declared names are captured and validated before host registration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ValidatesExplicitSchemas()
    {
        await Assert.That(static () => AvroFile.CreateSqlReader(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => AvroFile.CreateSqlReader(new Dictionary<string, string>())).Throws<ArgumentException>();
        await Assert.That(static () => AvroFile.CreateSqlReader(new Dictionary<string, string> { [" "] = IntegerType })).Throws<ArgumentException>();
        var duplicate = new Dictionary<string, string>(StringComparer.Ordinal) { ["a"] = IntegerType, ["A"] = IntegerType };
        await Assert.That(() => OrcFile.CreateSqlReader(duplicate)).Throws<ArgumentException>();
        await Assert.That(static () => DeltaLakeSnapshot.CreateSqlReader(new Dictionary<string, string> { ["id"] = IntegerType }, -1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ExcelWorkbook.CreateSqlReader(null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Readers cannot return an ambiguous or mismatched SQL layout.</summary>
    /// <param name="scenario">Invalid decoder layout.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task ValidatesDecoderLayouts(int scenario)
    {
        using var root = new TransferRoot();
        var names = scenario switch
        {
            0 => Array.Empty<string>(),
            1 => new[] { "id" },
            DuplicateScenario => new[] { "id", "ID" },
            _ => new[] { " " },
        };
        string?[] types = scenario == DuplicateScenario ? [IntegerType, IntegerType] : [IntegerType];
        if (scenario == 1)
        {
            types = [];
        }

        SqlFileReader reader = (_, _) => ValueTask.FromResult(new SqlFileTable(names, types, AsyncEnumerable.Empty<object?[]>()));
        var options = new FileQueryOptions(0) { Readers = new Dictionary<string, SqlFileReader> { ["read_avro"] = reader } };
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync("SELECT * FROM read_avro('missing')", options, CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>();
    }
}
