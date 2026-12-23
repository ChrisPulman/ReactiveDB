// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies an independently written LZO stripe of nullable sensor readings.</summary>
public sealed class OrcLzoApacheTests
{
    /// <summary>Apache ORC Java 2.2.0, LZO, 4096-byte compression buffer, struct with int and string fields.</summary>
    private const string FileData =
        "T1JDEwAACgcSBQiABFAALwAAChUKAwAAABIOCIAEEgcIABAUGPQnUABaAAAWCjEKBwCgAAAEEiYI4QMiHwoMZGV2aWNl"
        + "LeKYgC0wEio0AAMyGJhaUAERAAA4AAAeT/8ADAIOBBAGEggUCiAA0CgAAgwCDgQQEQAAQAAAI8B//7//3//v//f/+//9"
        + "//7//yAJQAAC9//7//0RAAA4AAAfQ+BhhhhhGGGGGIYYYYYgRywAAoYYYYZAEQAABQAAAAxCAAAdZGV2aWNlLeKYgC0w"
        + "KSwACjFkZXZpY2Ut4piALTIRAACaAAAZCgYIBhAAGAycAAAJARgaCgYIBhACGDAKBggBEAEYHwoGCAAQAhgjnQECnAEA"
        + "CQIQAhgFCgYIAxACGCQSAggAEgIIAhIECAMQAxEAAIIAAEIKQwoFCIAEUAAKEAiABBIHCAAQFBj0J1AAWB8KKAjhAyIf"
        + "CgxkZXZpY2Ut4piALTASKjQABTIYmFpQAVhrEQAACgEAdwgDELMCGgwIAxBWGIoBIFAogAQiFwgMEgIBAhoHcmVhZGlu"
        + "ZxoGc2Vuc29yIgIIAyICCAcwgAQ6BQiABFAAOhAIgAQSBwgAEBQY9CdQAFgfOigI4QMiHwoMZGV2aWNlLeKYgC0wEio0"
        + "AAAEMhiYWlABWGtAkE5IAFgBYgUyLjIuMBEAAAiIARADGIAgIgIADChEMAmC9AMDT1JDFw==";

    /// <summary>Reads compressed metadata and a projected window across a null boundary.</summary>
    /// <returns>Completion after the selected batch.</returns>
    [Test]
    public async Task ProjectsApacheWindow()
    {
        const int start = 16;
        const int count = 3;
        const int last = 2;
        const ulong total = 512;
        await using var input = new MemoryStream(Convert.FromBase64String(FileData), writable: false);
        var metadata = await OrcFile.ReadMetadataAsync(input, CancellationToken.None);
        await Assert.That(metadata.RowCount).IsEqualTo(total);
        input.Position = 0;
        var options = new OrcReadOptions { Columns = ["sensor"], Offset = start, Limit = count };
        var batch = await OrcFile.ReadBatchesAsync(input, options, CancellationToken.None).SingleAsync();
        var values = batch.GetColumn(0).ToArray();
        await Assert.That(values.Length).IsEqualTo(count);
        await Assert.That(values[0]).IsEqualTo("device-☀-1");
        await Assert.That(values[1]).IsNull();
        await Assert.That(values[last]).IsEqualTo("device-☀-0");
    }

    /// <summary>Checks each decoded row against the generator formula.</summary>
    /// <returns>Completion after the entire stripe.</returns>
    [Test]
    public async Task ReadsIndependentLzoStripe()
    {
        const int rowCount = 512;
        const int period = 17;
        const int modulus = 11;
        const int devices = 3;
        await using var input = new MemoryStream(Convert.FromBase64String(FileData), writable: false);
        var index = 0;
        await foreach (var row in OrcFile.ReadAsync(input, CancellationToken.None))
        {
            var sensor = index % period == 0 ? null : $"device-☀-{index % devices}";
            await Assert.That(row["reading"]).IsEqualTo(index * period % modulus);
            await Assert.That(row["sensor"]).IsEqualTo(sensor);
            index++;
        }

        await Assert.That(index).IsEqualTo(rowCount);
    }
}
