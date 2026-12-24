// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks dictionary column selection and distinct-value limits on export.</summary>
public sealed class ArrowDictionaryGuardTests
{
    /// <summary>The selected column name.</summary>
    private const string Key = "key";

    /// <summary>The maximum number of distinct non-null values.</summary>
    private const int MaximumEntries = 2;

    /// <summary>The first distinct value.</summary>
    private const string First = "first";

    /// <summary>The second distinct value.</summary>
    private const string Second = "second";

    /// <summary>Gets the schema used by the guard tests.</summary>
    private static Dictionary<string, Type> Schema => new() { [Key] = typeof(string) };

    /// <summary>Rejects unknown or differently cased column names before writing any output.</summary>
    /// <param name="file">Whether to write an IPC file.</param>
    /// <param name="column">The invalid selected column name.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false, "missing")]
    [Arguments(true, "missing")]
    [Arguments(false, "Key")]
    [Arguments(true, "Key")]
    public async Task RejectsUnknownSelectedColumn(bool file, string column)
    {
        var encoding = new ArrowDictionaryEncoding([column], MaximumEntries);
        await using var destination = new MemoryStream();
        await Assert.That(async () => await WriteAsync([], encoding, destination, file)).Throws<ArgumentException>();
        await Assert.That(destination.Length).IsEqualTo(0L);
        await Assert.That(destination.CanWrite).IsTrue();
    }

    /// <summary>A duplicate timestamp must not bypass the time zone validation.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsDuplicateTimestampWithDifferentKind()
    {
        var schema = new Dictionary<string, Type> { [Key] = typeof(DateTime) };
        var encoding = new ArrowDictionaryEncoding([Key]);
        var timestamp = DateTime.SpecifyKind(DateTime.UnixEpoch, DateTimeKind.Unspecified);
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [Key] = timestamp },
            new Dictionary<string, object?> { [Key] = DateTime.UnixEpoch },
        ];
        await using var output = new MemoryStream();
        await Assert.That(async () => await ArrowIpc.WriteDictionaryStreamAsync(rows.ToAsyncEnumerable(), schema, encoding, output, CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Rejects a third distinct non-null value and leaves the destination open.</summary>
    /// <param name="file">Whether to write an IPC file.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RejectsMoreDistinctValuesThanTheLimit(bool file)
    {
        IReadOnlyDictionary<string, object?>[] rows = [Row(First), Row(Second), Row("third")];
        var encoding = new ArrowDictionaryEncoding([Key], MaximumEntries);
        await using var destination = new MemoryStream();
        await Assert.That(async () => await WriteAsync(rows, encoding, destination, file)).Throws<InvalidDataException>();
        await Assert.That(destination.CanWrite).IsTrue();
    }

    /// <summary>Nulls and repeated values do not use dictionary entries and all rows round trip.</summary>
    /// <param name="file">Whether to write an IPC file.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AllowsNullsAndRepeatedValuesAtTheLimit(bool file)
    {
        IReadOnlyDictionary<string, object?>[] rows = [Row(null), Row(First), Row(First), Row(null), Row(Second), Row(Second)];
        var encoding = new ArrowDictionaryEncoding([Key], MaximumEntries);
        await using var destination = new MemoryStream();
        await Assert.That(await WriteAsync(rows, encoding, destination, file)).IsEqualTo((long)rows.Length);
        await Assert.That(destination.CanWrite).IsTrue();
        destination.Position = 0;
        var actual = file
            ? await ArrowIpc.ReadFileAsync(destination, CancellationToken.None).ToArrayAsync()
            : await ArrowIpc.ReadStreamAsync(destination, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(rows.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(actual[index][Key]).IsEqualTo(rows[index][Key]);
        }
    }

    /// <summary>Creates a row containing the supplied key.</summary>
    /// <param name="value">The nullable key value.</param>
    /// <returns>A row with one column.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Dictionary<string, object?> Row(string? value) => new() { [Key] = value };

    /// <summary>Writes rows with dictionary encoding in the chosen format.</summary>
    /// <param name="rows">Rows to export.</param>
    /// <param name="encoding">Dictionary encoding options.</param>
    /// <param name="destination">The output stream.</param>
    /// <param name="file">Whether to write an IPC file.</param>
    /// <returns>The number of rows written.</returns>
    private static async Task<long> WriteAsync(IReadOnlyList<IReadOnlyDictionary<string, object?>> rows, ArrowDictionaryEncoding encoding, Stream destination, bool file) =>
        file
            ? await ArrowIpc.WriteDictionaryFileAsync(rows.ToAsyncEnumerable(), Schema, encoding, destination, CancellationToken.None)
            : await ArrowIpc.WriteDictionaryStreamAsync(rows.ToAsyncEnumerable(), Schema, encoding, destination, CancellationToken.None);
}
