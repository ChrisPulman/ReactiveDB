// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Creates indexed Avro fixtures with several physical column types.</summary>
internal static class AvroColumnFixture
{
    /// <summary>Record schema used by the fixture.</summary>
    internal const string Schema = """
        {"type":"record","name":"Row","fields":[
          {"name":"id","type":"int"},
          {"name":"text","type":"string"},
          {"name":"blob","type":"bytes"},
          {"name":"flag","type":"boolean"}]}
        """;

    /// <summary>Number of records in the fixture.</summary>
    private const int Count = 5;

    /// <summary>Maximum records per container block.</summary>
    private const int BlockSize = 2;

    /// <summary>Divisor identifying even record identifiers.</summary>
    private const int EvenDivisor = 2;

    /// <summary>Writes sequential mixed-type rows and rewinds the container.</summary>
    /// <param name="codec">Container block codec.</param>
    /// <returns>An owned stream positioned at the beginning.</returns>
    internal static async Task<MemoryStream> OpenAsync(AvroCodec codec = AvroCodec.None)
    {
        var stream = new MemoryStream();
        try
        {
            await AvroFile.WriteAsync(stream, Schema, Rows(), codec, BlockSize, CancellationToken.None).ConfigureAwait(false);
            stream.Position = 0;
            return stream;
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Produces five sequential records with text, binary and Boolean fields.</summary>
    /// <returns>Asynchronous records.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        for (var index = 0; index < Count; index++)
        {
            byte[] blob = [(byte)index];
            yield return new Dictionary<string, object?>
            {
                ["id"] = index,
                ["text"] = string.Create(CultureInfo.InvariantCulture, $"row{index}"),
                ["blob"] = blob,
                ["flag"] = index % EvenDivisor == 0,
            };
        }
    }
}
