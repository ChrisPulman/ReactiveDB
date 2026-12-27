// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the lifetime of inputs owned by managed SQL readers.</summary>
public sealed class ManagedSqlReaderLifetimeTests
{
    /// <summary>Schema of the Avro fixture.</summary>
    private const string AvroSchema = """{"type":"record","name":"Row","fields":[{"name":"id","type":"int"}]}""";

    /// <summary>First fixture value.</summary>
    private const int First = 7;

    /// <summary>Second fixture value.</summary>
    private const int Second = 8;

    /// <summary>A stopped or cancelled scan releases its input and permits a fresh complete scan.</summary>
    /// <param name="format">Managed file format.</param>
    /// <param name="cancel">Whether the scan fails through cancellation after its first row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("avro", false)]
    [Arguments("avro", true)]
    [Arguments("orc", false)]
    [Arguments("orc", true)]
    [Arguments("xlsx", false)]
    [Arguments("xlsx", true)]
    public async Task PartialScanReleasesInput(string format, bool cancel)
    {
        using var root = new TransferRoot();
        var name = $"data.{format}";
        var path = root.Combine(name);
        await WriteFixtureAsync(path, format);
        var columns = new Dictionary<string, string> { ["id"] = "INTEGER" };
        var reader = format switch
        {
            "avro" => AvroFile.CreateSqlReader(columns),
            "orc" => OrcFile.CreateSqlReader(columns),
            _ => ExcelWorkbook.CreateSqlReader(columns),
        };
        var context = new SqlFileReaderContext(SqlFileAccess.Grant(root.Path)!, name);
        using var cancellation = new CancellationTokenSource();
        var table = await reader(context, cancellation.Token);
        using var consumer = new CancellationTokenSource();
        await using (var cursor = table.Rows.GetAsyncEnumerator(consumer.Token))
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current[0]).IsEqualTo(First);
            if (cancel)
            {
                await cancellation.CancelAsync();
                await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
            }
        }

        await using (var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await Assert.That(exclusive.Length).IsGreaterThan(0L);
        }

        var fresh = await reader(context, CancellationToken.None);
        var rows = await fresh.Rows.ToArrayAsync();
        const int expectedRows = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0][0]).IsEqualTo(First);
        await Assert.That(rows[1][0]).IsEqualTo(Second);
    }

    /// <summary>Writes a two-row fixture for the selected reader.</summary>
    /// <param name="path">Output file.</param>
    /// <param name="format">Managed file format.</param>
    /// <returns>Write completion.</returns>
    private static async Task WriteFixtureAsync(string path, string format)
    {
        await using var stream = File.Create(path);
        object?[][] values = [[First], [Second]];
        if (format == "avro")
        {
            IReadOnlyDictionary<string, object?>[] records =
            [
                new Dictionary<string, object?> { ["id"] = First },
                new Dictionary<string, object?> { ["id"] = Second },
            ];
            await AvroFile.WriteAsync(stream, AvroSchema, records.ToAsyncEnumerable());
        }
        else if (format == "orc")
        {
            await OrcFile.WriteAsync(stream, [new("id", OrcColumnKind.Int)], values.ToAsyncEnumerable(), CancellationToken.None);
        }
        else
        {
            await ExcelWorkbook.WriteTypedAsync(stream, values.ToAsyncEnumerable(), CancellationToken.None);
        }
    }
}
