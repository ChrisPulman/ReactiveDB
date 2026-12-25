// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Text;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data.Files;

/// <summary>Checks that a compressed file which was copied only in part is reported instead of being read as a shorter file.</summary>
public sealed class CutFileTests
{
    /// <summary>Records of the complete file.</summary>
    private const int Rows = 5000;

    /// <summary>Part of the file that is copied: one half.</summary>
    private const int CutPart = 2;

    /// <summary>A query and an import tell that the file ends too early, and the import stores nothing.</summary>
    /// <param name="name">Name of the file, whose ending selects the compression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("cut.csv.gz")]
    [Arguments("cut.csv.br")]
    [Arguments("cut.csv.zz")]
    [Arguments("cut.jsonl.gz")]
    public async Task TellsThatTheEndIsMissing(string name)
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File(name);
        await WriteAsync(path);
        await using (var complete = await FileSession.OpenAsync(path, CancellationToken.None))
        {
            await Assert.That(await SessionReader.TextAsync(complete, $"SELECT count(*) AS n FROM {await SourceAsync(complete)}")).IsEqualTo($"{Rows}");
        }

        await using (var file = new FileStream(path, FileMode.Open))
        {
            file.SetLength(file.Length / CutPart);
        }

        await using var session = await FileSession.OpenAsync(path, CancellationToken.None);
        var source = await SourceAsync(session);
        var refused = await Assert.That(async () => await SessionReader.TextAsync(session, $"SELECT count(*) AS n FROM {source}")).ThrowsException();
        await Assert.That(ErrorText.For(refused!)).Contains("Copy the file again from its source.");

        await using var memory = SourceFactory.CreateMemory(1);
        var failed = await Assert.That(() => ImportAsync(path, memory)).ThrowsException();
        await Assert.That(ErrorText.For(failed!)).Contains("too early");
        await Assert.That((await SessionReader.ItemsAsync(memory, null)).ContainsKey("items")).IsFalse();
    }

    /// <summary>Gets the SQL name of the only entry.</summary>
    /// <param name="session">Opened file.</param>
    /// <returns>Source of a query.</returns>
    private static async Task<string> SourceAsync(FileSession session) => session.Source((await SessionReader.ItemsAsync(session, null)).GetAt(0).Value);

    /// <summary>Imports a file into a new table.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="session">Destination.</param>
    /// <returns>Completion of the import.</returns>
    private static async Task ImportAsync(string path, IDataSession session)
    {
        await using var source = await ImportSource.OpenAsync([path], CancellationToken.None);
        var rows = await source.Items[0].OpenAsync(new(source.Items[0].Text), CancellationToken.None);
        var culture = ImportCulture.All[0].Culture;
        var plan = new ImportPlan(rows, ImportMapping.ForNew(rows, culture, null), session, new(CatalogKind.Table, "items"), ImportMode.Create, culture);
        _ = await Transfer.ImportFiles.RunAsync(plan);
    }

    /// <summary>Writes records that do not become much smaller, so that the half of them needs more than one block.</summary>
    /// <param name="path">Full path.</param>
    /// <returns>Completion of the write.</returns>
    private static async Task WriteAsync(string path)
    {
        var isText = path.Contains(".csv", StringComparison.Ordinal);
        var text = new StringBuilder(isText ? "id,code\n" : string.Empty);
        for (var row = 0; row < Rows; row++)
        {
            var code = Guid.NewGuid();
            _ = text.Append(isText ? $"{row},{code}\n" : $"{{\"id\":{row},\"code\":\"{code}\"}}\n");
        }

        await using var file = File.Create(path);
        await using Stream stream = Path.GetExtension(path) switch
        {
            ".gz" => new GZipStream(file, CompressionLevel.Fastest),
            ".br" => new BrotliStream(file, CompressionLevel.Fastest),
            _ => new ZLibStream(file, CompressionLevel.Fastest),
        };
        await stream.WriteAsync(Encoding.UTF8.GetBytes(text.ToString()));
    }
}
