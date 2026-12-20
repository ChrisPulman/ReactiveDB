namespace ReactiveDB.Tests;

/// <summary>TIME writer interoperability regressions.</summary>
public sealed class ParquetTimeWritingTests
{
    /// <summary>Preserves all supported units and nullable values.</summary>
    /// <param name="unit">Declared unit.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ParquetTimeUnit.Milliseconds)]
    [Arguments(ParquetTimeUnit.Microseconds)]
    [Arguments(ParquetTimeUnit.Nanoseconds)]
    public async Task RoundTrip(ParquetTimeUnit unit)
    {
        var time = TimeOnly.FromTimeSpan(TimeSpan.FromHours(1));
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["t"] = time }, new Dictionary<string, object?> { ["t"] = null }];
        await using var output = new MemoryStream();
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), [ParquetField.Time("t", unit)], output, CancellationToken.None);
        output.Position = 0;
        var actual = await Parquet.ReadAsync(output, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual[0]["t"]).IsEqualTo(time);
        await Assert.That(actual[1]["t"]).IsNull();
    }
}
