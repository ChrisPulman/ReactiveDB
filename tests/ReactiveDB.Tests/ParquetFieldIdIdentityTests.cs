// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exact identity regressions for identifier projection.</summary>
public sealed class ParquetFieldIdIdentityTests
{
    /// <summary>Fixture upper id.</summary>
    private const int UpperId = 2;

    /// <summary>Fixture lower value.</summary>
    private const int LowerValue = 11;

    /// <summary>Fixture upper value.</summary>
    private const int UpperValue = 22;

    /// <summary>Case-distinct siblings retain their own values when bound by identifier.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CaseDistinctSiblingsUseOrdinalNames()
    {
        await using var stream = new MemoryStream();
        var schema = new[]
        {
            ParquetField.Struct("root", [ParquetField.Scalar("a", typeof(int)).WithFieldId(1), ParquetField.Scalar("A", typeof(int)).WithFieldId(UpperId)]),
        };
        await Parquet.WriteFieldsAsync(Rows(), schema, stream, CancellationToken.None);
        var count = 0;
        await foreach (var row in Parquet.ReadByFieldIdAsync(stream, new Dictionary<string, int> { ["lower"] = 1, ["upper"] = UpperId }, CancellationToken.None))
        {
            await Assert.That(row["lower"]).IsEqualTo(LowerValue);
            await Assert.That(row["upper"]).IsEqualTo(UpperValue);
            count++;
        }

        await Assert.That(count).IsEqualTo(1);
    }

    /// <summary>Produces case-distinct stored fields.</summary>
    /// <returns>Fixture rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["root"] = new Dictionary<string, object?> { ["a"] = LowerValue, ["A"] = UpperValue } };
    }
}
