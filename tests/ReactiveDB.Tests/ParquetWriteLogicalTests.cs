// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Logical writer wire boundaries.</summary>
public sealed class ParquetWriteLogicalTests
{
    /// <summary>Fixture row count.</summary>
    private const int RowCount = 2;

    /// <summary>Checks physical payloads and nullable definition levels.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PhysicalValues()
    {
        var values = new object[] { (sbyte)-1, byte.MaxValue, short.MinValue, ushort.MaxValue, uint.MaxValue, ulong.MaxValue, DateOnly.MinValue, DateOnly.MaxValue };
        foreach (var value in values)
        {
            await using var output = new MemoryStream();
            await Assert.That(await Parquet.WriteAsync(Rows(value), new Dictionary<string, Type> { ["x"] = value.GetType() }, output, CancellationToken.None)).IsEqualTo((long)RowCount);
            var bytes = output.ToArray();
            await Assert.That(Convert.ToHexString(bytes).Contains("50415231", StringComparison.Ordinal)).IsTrue();
            var annotation = new Dictionary<Type, string>
            {
                [typeof(sbyte)] = "251E4CAC1308110000",
                [typeof(byte)] = "25164CAC1308120000",
                [typeof(short)] = "25204CAC1310110000",
                [typeof(ushort)] = "25184CAC1310120000",
                [typeof(uint)] = "251A4CAC1320120000",
                [typeof(ulong)] = "251C4CAC1340120000",
                [typeof(DateOnly)] = "250C4C6C0000",
            };
            await Assert.That(Convert.ToHexString(bytes).Contains(annotation[value.GetType()], StringComparison.Ordinal)).IsTrue();
        }
    }

    /// <summary>Yields a value and a null.</summary>
    /// <param name="value">Boundary value.</param>
    /// <returns>Rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows(object value)
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["x"] = value };
        yield return new Dictionary<string, object?> { ["x"] = null };
    }
}
