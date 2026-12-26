// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Checks failures that the CSV reject tables must not hide.</summary>
public sealed class CsvRejectFailureTests
{
    /// <summary>Reader options that store rejects.</summary>
    private const string Options = "columns={'id':'INTEGER'}, ignore_errors=true, store_rejects=true";

    /// <summary>Record numbers of the stored rejects.</summary>
    private const string Stored = "SELECT record_number AS r FROM reactivedb_rejects()";

    /// <summary>Stored reject of the second record.</summary>
    private const string SecondRecord = "r=Int64:2;";

    /// <summary>Invalid values and combinations fail before a file is read.</summary>
    /// <param name="options">Reader options.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("store_rejects=true")]
    [Arguments("store_rejects=true, ignore_errors=false")]
    [Arguments("ignore_errors=true, store_rejects=1")]
    [Arguments("ignore_errors=true, store_rejects='true'")]
    [Arguments("ignore_errors=true, store_rejects=true, store_rejects=true")]
    public async Task InvalidOptionsFail(string options) =>
        await Assert.That(() => SqlFileOptions.Parse($"'data.csv', {options}")).Throws<FormatException>();

    /// <summary>Only CSV files support the option.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OtherReadersReject()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("a.json"), "[{\"id\":1}]");
        await Assert.That(async () => await CsvOptionFile.QueryAsync(root, "SELECT * FROM read_json('a.json', ignore_errors=true, store_rejects=true)")).Throws<FormatException>();
        using var reader = new StringReader("id\n1\n");
        await Assert.That(async () => await reader.QueryCsvAutoAsync("SELECT * FROM read_csv('input', ignore_errors=true, store_rejects=true)", CancellationToken.None).CountAsync())
            .Throws<FormatException>();
    }

    /// <summary>Malformed quoting stays fatal and keeps the rejects before it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MalformedQuotingFails()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(CsvOptionFile.Name), "id\nx\n\"1");
        await Assert.That(async () => await LoadAsync(root)).Throws<FormatException>();
        await Assert.That(string.Join('|', await TransferRoot.RowsAsync(root.Database.Current, Stored))).IsEqualTo(SecondRecord);
    }

    /// <summary>Damaged compressed data ends the query instead of becoming a reject.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DamagedCompressionFails()
    {
        const int trailerLength = 8;
        using var root = new TransferRoot();
        await using var buffer = new MemoryStream();
        await using (var gzip = new GZipStream(buffer, CompressionLevel.Fastest, true))
        {
            await gzip.WriteAsync("id\nx\n1\n"u8.ToArray());
        }

        var bytes = buffer.ToArray();
        bytes[^trailerLength] ^= 1;
        await File.WriteAllBytesAsync(root.Combine("data.csv.gz"), bytes);
        await Assert.That(async () => await CsvOptionFile.QueryAsync(root, $"SELECT * FROM read_csv('data.csv.gz', {Options})")).Throws<InvalidDataException>();
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT * FROM reactivedb_rejects() WHERE error_code <> 'CSV_CONVERSION'")).IsEmpty();
    }

    /// <summary>Cancellation propagates and is not stored as a reject.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationPropagates()
    {
        const int byteLimit = 1024;
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(CsvOptionFile.Name), "id\nx\ny\n");
        using var cancellation = new CancellationTokenSource();
        var options = new FileQueryOptions(byteLimit) { CsvRejected = (_, _) => cancellation.Cancel() };
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync($"SELECT * FROM read_csv('data.csv', {Options})", options, cancellation.Token).CountAsync())
            .Throws<OperationCanceledException>();
        await Assert.That(string.Join('|', await TransferRoot.RowsAsync(root.Database.Current, Stored))).IsEqualTo(SecondRecord);
    }

    /// <summary>A failing callback ends the query after its record was stored.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CallbackFailurePropagates()
    {
        const int byteLimit = 1024;
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(CsvOptionFile.Name), "id\nx\ny\n");
        var options = new FileQueryOptions(byteLimit) { CsvRejected = static (_, _) => throw new InvalidOperationException("observer") };
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync($"SELECT * FROM read_csv('data.csv', {Options})", options, CancellationToken.None).CountAsync())
            .Throws<InvalidOperationException>().WithMessage("observer");
        await Assert.That(string.Join('|', await TransferRoot.RowsAsync(root.Database.Current, Stored))).IsEqualTo(SecondRecord);
    }

    /// <summary>Reads the test file.</summary>
    /// <param name="root">Granted directory.</param>
    /// <returns>Formatted rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<string> LoadAsync(TransferRoot root) => CsvOptionFile.QueryAsync(root, $"SELECT * FROM read_csv('{CsvOptionFile.Name}', {Options})");
}
