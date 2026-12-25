// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data.Files;

/// <summary>Checks JSON files whose late objects have other members than the first ones.</summary>
public sealed class LateMemberTests
{
    /// <summary>Objects before the late one.</summary>
    private const int Before = 3000;

    /// <summary>Objects before the late one in a file that is not read twice by itself.</summary>
    private const int ManyBefore = 12_000;

    /// <summary>Length of the text that makes the large file large.</summary>
    private const int Filling = 800;

    /// <summary>A member that first appears in a late object becomes a column in lists, in lines and in compressed files.</summary>
    /// <param name="name">Name of the file.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("late.json")]
    [Arguments("late.jsonl")]
    [Arguments("late.jsonl.gz")]
    public async Task LateMembersAreColumns(string name)
    {
        using var directory = new TemporaryDirectory();
        await WriteAsync(directory.File(name), Before, 0);
        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        var item = (await SessionReader.ItemsAsync(session, null))[name];
        await Assert.That(string.Join(',', (await SessionReader.ItemsAsync(session, item)).Keys)).IsEqualTo("id,amount,city");
        await Assert.That(await SessionReader.TextAsync(session, $"SELECT * FROM {session.Source(item)} WHERE id >= {Before - 1}")).IsEqualTo($"{Before - 1}|1|NULL;{Before}|1.25|Rome");
        await Assert.That(await SessionReader.TextAsync(session, $"SELECT count(*) AS n FROM {session.Source(item)} WHERE city IS NULL")).IsEqualTo($"{Before}");
    }

    /// <summary>A large file is only examined at its beginning. The message then names the choice that reads all of it, and this choice stays when the folder is read again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LargeFilesAreReadCompletelyOnRequest()
    {
        const string name = "large.jsonl";
        using var directory = new TemporaryDirectory();
        var path = directory.File(name);
        await WriteAsync(path, ManyBefore, Filling);
        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        var item = (await SessionReader.ItemsAsync(session, null))[name];
        var refused = await Assert.That(async () => await SessionReader.TextAsync(session, $"SELECT max(id) AS n FROM {session.Source(item)}")).ThrowsException();
        await Assert.That(ErrorText.For(refused!)).StartsWith("A late object has the member 'city'").And.Contains("In JSON options");

        session.SetJson(item, JsonLayout.AllMembers);
        await Assert.That(session.Source(item)).IsEqualTo($"read_ndjson_auto('{name}', sample_size = -1)");
        await Assert.That(await SessionReader.TextAsync(session, $"SELECT city FROM {session.Source(item)} WHERE id = {ManyBefore}")).IsEqualTo("Rome");

        File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddMinutes(1));
        await File.AppendAllTextAsync(path, "{\"id\":1}\n");
        _ = await session.RefreshAsync(CancellationToken.None);
        await Assert.That(session.Find(item)!.Origin.Json).IsEqualTo(JsonLayout.AllMembers);
        session.SetJson(item, JsonLayout.Whole);
        await Assert.That(session.Source(item)).IsEqualTo($"read_ndjson_objects('{name}')");
        session.SetJson(item, JsonLayout.Members);
        await Assert.That(session.Source(item)).IsEqualTo($"read_ndjson_auto('{name}')");
    }

    /// <summary>A query that names the number of objects is not changed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChosenNumberIsKept()
    {
        using var directory = new TemporaryDirectory();
        await WriteAsync(directory.File("late.jsonl"), Before, 0);
        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        var refused = await Assert.That(async () => await SessionReader.TextAsync(session, "SELECT * FROM read_ndjson_auto('late.jsonl', sample_size = 5)")).ThrowsException();
        await Assert.That(ErrorText.For(refused!)).Contains("sample_size = -1");
    }

    /// <summary>Writes equal objects and a last one with a decimal number and another member.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="before">Number of equal objects.</param>
    /// <param name="filling">Spaces in each object.</param>
    /// <returns>Completion of the write.</returns>
    private static async Task WriteAsync(string path, int before, int filling)
    {
        var isList = path.EndsWith(".json", StringComparison.Ordinal);
        var separator = isList ? ",\n" : "\n";
        var text = new StringBuilder(isList ? "[" : string.Empty);
        for (var id = 0; id < before; id++)
        {
            _ = text.Append($"{{\"id\":{id},").Append(' ', filling).Append("\"amount\":1}").Append(separator);
        }

        _ = text.Append($"{{\"id\":{before},\"amount\":1.25,\"city\":\"Rome\"}}").Append(isList ? "]" : "\n");
        await using var file = File.Create(path);
        await using Stream stream = path.EndsWith(".gz", StringComparison.Ordinal)
            ? new System.IO.Compression.GZipStream(file, System.IO.Compression.CompressionLevel.Fastest)
            : file;
        await stream.WriteAsync(Encoding.UTF8.GetBytes(text.ToString()));
    }
}
