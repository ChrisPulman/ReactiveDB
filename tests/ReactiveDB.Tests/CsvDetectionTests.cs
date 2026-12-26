// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks opt-in detection of CSV delimiters, quotes, escapes and headers.</summary>
public sealed class CsvDetectionTests
{
    /// <summary>Enables detection.</summary>
    private const string Option = "auto_detect=true";

    /// <summary>Characters that detection reads.</summary>
    private const int SampleCharacters = 65_536;

    /// <summary>Detects the settings that the query does not name. A first row is not a header only because it is text.</summary>
    /// <param name="content">File text.</param>
    /// <param name="options">Additional reader options.</param>
    /// <param name="expected">Formatted rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("id,v\n1,a\n", "", "id=Int64:1;v='a'")]
    [Arguments("id;v\n1;a\n", "", "id=Int64:1;v='a'")]
    [Arguments("id;v\n1;\"a\"", "", "id=Int64:1;v='a'")]
    [Arguments("id\tv\n1\ta\n", "", "id=Int64:1;v='a'")]
    [Arguments("id|v\n1|a\n", "", "id=Int64:1;v='a'")]
    [Arguments("id\n1\n", "", "id=Int64:1")]
    [Arguments("id,v\n1,'a,b'\n2,'c'\n", "", "id=Int64:1;v='a,b'|id=Int64:2;v='c'")]
    [Arguments("id,v\n1,O'Neil\n", "", "id=Int64:1;v='O'Neil'")]
    [Arguments("id,v\n1,\"a\\\",b\"\n", "", "id=Int64:1;v='a\",b'")]
    [Arguments("id,v\n1,\"C:\\dir\"\n", "", "id=Int64:1;v='C:\\dir'")]
    [Arguments("x;y\n1,5;2,5\n3,5;4,5\n", ", header=true", "x='1,5';y='2,5'|x='3,5';y='4,5'")]
    [Arguments("Smith, J\nfoo\nbar\n", "", "column0='Smith, J'|column0='foo'|column0='bar'")]
    [Arguments("a;b\n\n1;2\n", ", ignore_errors=true", "a=Int64:1;b=Int64:2")]
    [Arguments("a;b;c\n1;2;3\n4;5\n", ", null_padding=true", "a=Int64:1;b=Int64:2;c=Int64:3|a=Int64:4;b=Int64:5;c=null")]
    [Arguments("report, 2026\nid;v\n1;2\n", ", skip=1", "id=Int64:1;v=Int64:2")]
    [Arguments("id,v;x\n1,2;y\n", ", comment=';'", "id=Int64:1;v=Int64:2")]
    [Arguments("d;v\n01/02/2026;x\n", ", dateformat='%d/%m/%Y'", "d=DateOnly:2026-02-01;v='x'")]
    [Arguments("", "", "")]
    [Arguments("a;b\nc;d\n", "", "column0='a';column1='b'|column0='c';column1='d'")]
    [Arguments("a;b\n", "", "column0='a';column1='b'")]
    [Arguments(";5\n1;6\n", "", "column0=null;column1=Int64:5|column0=Int64:1;column1=Int64:6")]
    [Arguments("a;b\nc;d\n", ", names=['A','B']", "A='c';B='d'")]
    [Arguments("a;b\nc;d\n", ", names=['x','y']", "x='a';y='b'|x='c';y='d'")]
    [Arguments("a;b\nc;d\n", ", columns={'a':'VARCHAR','b':'VARCHAR'}", "a='c';b='d'")]
    [Arguments("k;v\nc;1\n", ", columns={'a':'VARCHAR','b':'INTEGER'}", "a='c';b=Int32:1")]
    public async Task DetectsDialectAndHeader(string content, string options, string expected) =>
        await Assert.That(await CsvOptionFile.ReadAsync(content, Option + options)).IsEqualTo(expected);

    /// <summary>Named settings restrict the candidates and the other settings are still detected.</summary>
    /// <param name="content">File text.</param>
    /// <param name="options">Reader options in either order.</param>
    /// <param name="expected">Formatted rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a;b,1\nc;d,2\n", "delim=',', auto_detect=true", "column0='a;b';column1=Int64:1|column0='c;d';column1=Int64:2")]
    [Arguments("id;v\n1;'a'\n", "auto_detect=true, quote='\"'", "id=Int64:1;v=''a''")]
    [Arguments("id;v\n1;\"a!\"b\"\n", "auto_detect=true, escape='!'", "id=Int64:1;v='a\"b'")]
    [Arguments("id;v\n1;2\n", "auto_detect=true, header=false", "column0='id';column1='v'|column0='1';column1='2'")]
    public async Task NamedSettingsWin(string content, string options, string expected) =>
        await Assert.That(await CsvOptionFile.ReadAsync(content, options)).IsEqualTo(expected);

    /// <summary>Without the option, or when it is false, the defaults apply.</summary>
    /// <param name="options">Reader options.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("auto_detect=false")]
    [Arguments("header=true")]
    public async Task DetectionIsOptIn(string options) =>
        await Assert.That(await CsvOptionFile.ReadAsync("a;b\n1;2\n", options)).IsEqualTo("a;b='1;2'");

    /// <summary>Each file has its own dialect and header, also in a compressed file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DetectsEachFile()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("a.csv"), "id;v\n1;x\n");
        await using (var stream = new GZipStream(File.Create(root.Combine("b.csv.gz")), CompressionLevel.Fastest))
        {
            await stream.WriteAsync("id|v\n2|y\n"u8.ToArray());
        }

        var rows = await CsvOptionFile.QueryAsync(root, $"SELECT * FROM read_csv(['a.csv','b.csv.gz'], {Option})");
        await Assert.That(rows).IsEqualTo("id=Int64:1;v='x'|id=Int64:2;v='y'");
    }

    /// <summary>Reads every record after a sample that ends inside a quoted field.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StreamsAfterTheSample()
    {
        const int count = 10_000;
        var content = new StringBuilder("id;v\n");
        for (var index = 0; index < count; index++)
        {
            _ = content.Append("1;\"a;\n#\"\n");
        }

        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(CsvOptionFile.Name), content.ToString());
        var rows = await CsvOptionFile.QueryAsync(root, $"SELECT COUNT(*) AS n, SUM(id) AS s FROM read_csv('{CsvOptionFile.Name}', {Option}) WHERE v = 'a;' || chr(10) || '#'");
        await Assert.That(rows).Contains("n=Int64:10000");
        await Assert.That(rows).EndsWith(":10000");
    }

    /// <summary>Reports a sample without a complete record and keeps the position of malformed quoting.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnreadableSampleFails()
    {
        var sample = await Assert.That(static async () => await CsvOptionFile.ReadAsync(new('x', SampleCharacters + 1), Option)).Throws<FormatException>();
        await Assert.That(sample!.Message).Contains("65536");
        var malformed = await Assert.That(static async () => await CsvOptionFile.ReadAsync("id,v\n1,\"a", Option)).Throws<FormatException>();
        await Assert.That(malformed!.Message).Contains("record 2, field 2");
    }

    /// <summary>Cancellation stops detection and leaves the stream open.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationStops()
    {
        await using var stream = new MemoryStream("id;v\n1;2\n"u8.ToArray());
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var options = SqlFileOptions.Parse($"'data.csv', {Option}");
        await Assert.That(async () => await SqlFileCsv.ReadAsync(stream, options, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(stream.CanRead).IsTrue();
    }
}
