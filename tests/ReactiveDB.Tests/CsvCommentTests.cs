// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks CSV comments next to quotes, line endings and buffer boundaries.</summary>
public sealed class CsvCommentTests
{
    /// <summary>Enables comments that start with a number sign.</summary>
    private const string Option = "comment='#'";

    /// <summary>Characters in one read of the parser.</summary>
    private const int BufferSize = 4096;

    /// <summary>Ignores comment lines and the rest of a line after a comment character.</summary>
    /// <param name="content">File text.</param>
    /// <param name="expected">Formatted rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("#top, \"open\nid,v#head\n  # indented\n1,a#b,c\n#end", "id=Int64:1;v='a'")]
    [Arguments("#top\r\nid,v\r\n1,\"a#b\"#c\r\n#end\r\n", "id=Int64:1;v='a#b'")]
    [Arguments("#top\rid,v\r1,#c\r#end\r", "id=Int64:1;v=null")]
    [Arguments("v\nx#c\n\"\"#c\n\"#\"\"#\"\ny#", "v='x'|v=''|v='#\"#'|v='y'")]
    [Arguments("v\nx \n", "v='x '")]
    [Arguments("#only\n", "")]
    public async Task IgnoresComments(string content, string expected) =>
        await Assert.That(await CsvOptionFile.ReadAsync(content, Option)).IsEqualTo(expected);

    /// <summary>Without the option, the character is data.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CharacterIsDataByDefault() =>
        await Assert.That(await CsvOptionFile.ReadAsync("v\n#a\nb#c\n", "header=true")).IsEqualTo("v='#a'|v='b#c'");

    /// <summary>Gives the same records when any character of the comments and quotes starts a new read.</summary>
    /// <param name="newline">Line ending.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\n")]
    [Arguments("\r\n")]
    public async Task EveryBufferBoundary(string newline)
    {
        var content = $"id,v{newline} # \"x{newline}1,\"a#\"\"{newline}b\"#\"c{newline}2,d#e{newline}#f";
        var options = SqlFileOptions.Parse($"'data.csv', {Option}");
        for (var offset = 0; offset <= content.Length; offset++)
        {
            var filler = $"#{new string('x', BufferSize - offset - 1 - newline.Length)}{newline}";
            await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(filler + content));
            var data = await SqlFileCsv.ReadAsync(stream, options, CancellationToken.None);
            var rows = await data.Rows.Select(static row => string.Join(';', row)).ToArrayAsync();
            await Assert.That(string.Join('|', data.Names)).IsEqualTo("id|v");
            await Assert.That(string.Join('|', rows)).IsEqualTo($"1;a#\"{newline}b|2;d");
        }
    }

    /// <summary>Comment lines are not records, for skipping and for reject positions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CommentLinesAreNotRecords()
    {
        await using var stream = new MemoryStream("#a\npreamble\n#b\nid\n#c\nx\n1\n"u8.ToArray());
        var rejects = new List<CsvReject>();
        var options = SqlFileOptions.Parse($"'data.csv', {Option}, skip=1, ignore_errors=true, columns={{'id':'INTEGER'}}");
        var data = await SqlFileCsv.ReadAsync(stream, options, CancellationToken.None, observer: (_, reject) => rejects.Add(reject), path: "data.csv");
        await Assert.That(await data.Rows.CountAsync()).IsEqualTo(1);
        const long record = 3;
        await Assert.That(rejects.Count).IsEqualTo(1);
        await Assert.That(rejects[0].RecordNumber).IsEqualTo(record);
    }

    /// <summary>A comment cannot hide malformed quoting before it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MalformedQuotesFail()
    {
        await Assert.That(static async () => await CsvOptionFile.ReadAsync("v\n\"a#b\n", Option)).Throws<FormatException>();
        await Assert.That(static async () => await CsvOptionFile.ReadAsync("v\n\"a\" #b\n", Option)).Throws<FormatException>();
    }
}
