// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Creates multi-block Avro containers for indexed read tests.</summary>
internal static class AvroIndexFixture
{
    /// <summary>Record schema containing one integer identifier.</summary>
    internal const string Schema = """{"type":"record","name":"Row","fields":[{"name":"id","type":"int"}]}""";

    /// <summary>Default number of records.</summary>
    private const int DefaultCount = 5;

    /// <summary>Default maximum records in each block.</summary>
    private const int DefaultBlockSize = 2;

    /// <summary>Writes sequential identifiers into a seekable container.</summary>
    /// <param name="codec">Container block codec.</param>
    /// <param name="count">Number of records to write.</param>
    /// <param name="blockSize">Maximum number of records in each block.</param>
    /// <returns>An owned stream positioned at the beginning.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The record count is negative or the writer settings are invalid.</exception>
    internal static async Task<MemoryStream> OpenAsync(AvroCodec codec = AvroCodec.None, int count = DefaultCount, int blockSize = DefaultBlockSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var stream = new MemoryStream();
        try
        {
            await AvroFile.WriteAsync(stream, Schema, Rows(count), codec, blockSize, CancellationToken.None).ConfigureAwait(false);
            stream.Position = 0;
            return stream;
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Produces one record per identifier in ascending order.</summary>
    /// <param name="count">Record count.</param>
    /// <returns>Asynchronous record sequence.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows(int count)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        for (var index = 0; index < count; index++)
        {
            yield return new Dictionary<string, object?> { ["id"] = index };
        }
    }
}
