// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks strict file-source argument and option parsing.</summary>
public sealed class FileOptionTests
{
    /// <summary>Number of paths in the quoted-list fixture.</summary>
    private const int PathCount = 2;

    /// <summary>Parses a single path with the documented defaults.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SinglePathDefaults()
    {
        var options = SqlFileOptions.Parse("'data.csv'");
        await Assert.That(options.Paths.Length).IsEqualTo(1);
        await Assert.That(options.Paths[0]).IsEqualTo("data.csv");
        await Assert.That(options.Filename).IsNull();
        await Assert.That(options.HivePartitioning).IsFalse();
        await Assert.That(options.UnionByName).IsFalse();
        await Assert.That(options.Header).IsTrue();
        await Assert.That(options.AllVarchar).IsFalse();
        await Assert.That(options.Delimiter).IsEqualTo(',');
    }

    /// <summary>Preserves escaped paths and recognizes mixed-case options and assignment styles.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FileListAndExplicitOptions()
    {
        const string arguments = "['a,b.csv','it''s.csv'], FILENAME:=true, hive_partitioning=true, "
            + "union_by_name=true, HEADER=false, all_varchar=true, sep=';'";
        var options = SqlFileOptions.Parse(arguments);
        await Assert.That(options.Paths.Length).IsEqualTo(PathCount);
        await Assert.That(options.Paths[0]).IsEqualTo("a,b.csv");
        await Assert.That(options.Paths[1]).IsEqualTo("it's.csv");
        await Assert.That(options.Filename).IsEqualTo("filename");
        await Assert.That(options.HivePartitioning).IsTrue();
        await Assert.That(options.UnionByName).IsTrue();
        await Assert.That(options.Header).IsFalse();
        await Assert.That(options.AllVarchar).IsTrue();
        await Assert.That(options.Delimiter).IsEqualTo(';');
    }

    /// <summary>Supports disabling or naming the filename column explicitly.</summary>
    /// <param name="value">Filename option literal.</param>
    /// <param name="expected">Expected filename column name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("false", null)]
    [Arguments("'source_file'", "source_file")]
    public async Task FilenamePolicy(string value, string? expected)
    {
        var options = SqlFileOptions.Parse($"'input', filename={value}");
        await Assert.That(options.Filename).IsEqualTo(expected);
    }

    /// <summary>Preserves explicit CSV column names and type declarations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplicitColumns()
    {
        var options = SqlFileOptions.Parse("'input', columns={'id':'INTEGER','name':'VARCHAR'}");
        await Assert.That(options.Columns).IsNotNull();
        await Assert.That(options.Columns!.Count).IsEqualTo(PathCount);
        await Assert.That(options.Columns["id"]).IsEqualTo("INTEGER");
        await Assert.That(options.Columns["name"]).IsEqualTo("VARCHAR");
        var escaped = SqlFileOptions.Parse("'input', columns:={'it''s':'DECIMAL(10,2)'}");
        await Assert.That(escaped.Columns!["it's"]).IsEqualTo("DECIMAL(10,2)");
        await Assert.That(SqlFileOptions.Parse("'input'").Columns).IsNull();
    }

    /// <summary>Rejects invalid and repeated explicit CSV column schemas.</summary>
    /// <param name="arguments">Malformed file arguments.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("'input', columns={}")]
    [Arguments("'input', columns={'id':'INTEGER','id':'VARCHAR'}")]
    [Arguments("'input', columns={'':'INTEGER'}")]
    [Arguments("'input', columns={'id':'invalid_type'}")]
    [Arguments("'input', columns={'id':INTEGER}")]
    [Arguments("'input', columns={'id':'INTEGER'")]
    [Arguments("'input', columns={'id':'INTEGER'}, COLUMNS={'name':'VARCHAR'}")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsMalformedColumns(string arguments) =>
        RejectsMalformedArguments(arguments);

    /// <summary>Tracks explicit CSV options even when their values match defaults.</summary>
    /// <param name="suffix">Optional reader settings.</param>
    /// <param name="expected">Whether CSV settings were explicitly supplied.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("", false)]
    [Arguments(", filename=true", false)]
    [Arguments(", header=true", true)]
    [Arguments(", all_varchar=false", true)]
    [Arguments(", delim=','", true)]
    [Arguments(", sep=','", true)]
    [Arguments(", columns={'id':'INTEGER'}", true)]
    public async Task TracksCsvOptions(string suffix, bool expected)
    {
        var options = SqlFileOptions.Parse($"'input'{suffix}");
        await Assert.That(options.HasCsvOptions).IsEqualTo(expected);
    }

    /// <summary>Rejects malformed paths, duplicate aliases, options and trailing syntax.</summary>
    /// <param name="arguments">Raw arguments inside the source function call.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("''")]
    [Arguments("'a', filename=''")]
    [Arguments("'a', header=maybe")]
    [Arguments("'a', hive_partitioning=maybe")]
    [Arguments("'a', union_by_name=maybe")]
    [Arguments("'a', all_varchar=maybe")]
    [Arguments("files.csv")]
    [Arguments("NULL")]
    [Arguments("[]")]
    [Arguments("[NULL]")]
    [Arguments("['a', 1]")]
    [Arguments("['a',]")]
    [Arguments("['a'")]
    [Arguments("'unterminated")]
    [Arguments("'a',")]
    [Arguments("'a', unknown=true")]
    [Arguments("'a', filename=maybe")]
    [Arguments("'a', filename=true, FILENAME=false")]
    [Arguments("'a', delim=';', sep=','")]
    [Arguments("'a', delim='xx'")]
    [Arguments("'a', filename")]
    [Arguments("'a', =true")]
    [Arguments("'a'); DROP TABLE articles; --")]
    public async Task RejectsMalformedArguments(string arguments) =>
        await Assert.That(() => SqlFileOptions.Parse(arguments)).Throws<FormatException>();
}
