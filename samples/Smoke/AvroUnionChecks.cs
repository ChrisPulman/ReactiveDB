// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Checks general Avro union branches without depending on the SQL engine.</summary>
internal static class AvroUnionChecks
{
    /// <summary>Round trips explicit null, integer and string branches plus singleton and nullable unions.</summary>
    /// <returns>Completion of Avro union verification.</returns>
    /// <exception cref="InvalidOperationException">Branch wrappers, values or row counts are incorrect.</exception>
    internal static async Task VerifyAsync()
    {
        const int integerBranch = 1;
        const int stringBranch = 2;
        const int integerValue = 42;
        const long singletonValue = 7L;
        const string schema = """
            {"type":"record","name":"UnionSmoke","fields":[
              {"name":"choice","type":["null","int","string"]},
              {"name":"singleton","type":["long"]},
              {"name":"optional","type":["null","int"]}]}
            """;
        IReadOnlyDictionary<string, object?>[] expected =
        [
            Row(new(0, null), singletonValue, null),
            Row(new(integerBranch, integerValue), singletonValue, integerValue),
            Row(new(stringBranch, "hello"), singletonValue, null),
        ];
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, schema, Records(expected), cancellationToken: CancellationToken.None).ConfigureAwait(false);
        stream.Position = 0;
        var position = 0;
        await foreach (var actual in AvroFile.ReadAsync(stream, CancellationToken.None).ConfigureAwait(false))
        {
            if (position >= expected.Length)
            {
                throw new InvalidOperationException("Avro union smoke returned extra rows.");
            }

            foreach (var field in expected[position])
            {
                if (!Equals(actual[field.Key], field.Value))
                {
                    throw new InvalidOperationException("Avro union smoke lost branch or value information.");
                }
            }

            position++;
        }

        if (position != expected.Length)
        {
            throw new InvalidOperationException("Avro union smoke returned too few rows.");
        }
    }

    /// <summary>Creates a record with independently wrapped general and singleton unions.</summary>
    /// <param name="choice">Explicit general-union branch.</param>
    /// <param name="singleton">Singleton payload.</param>
    /// <param name="optional">Raw nullable-pair value.</param>
    /// <returns>The record to encode.</returns>
    private static Dictionary<string, object?> Row(AvroUnion choice, long singleton, int? optional) => new()
    {
        ["choice"] = choice,
        ["singleton"] = new AvroUnion(0, singleton),
        ["optional"] = optional,
    };

    /// <summary>Streams records using only framework and Avro APIs.</summary>
    /// <param name="rows">Independent source records.</param>
    /// <returns>The asynchronous record stream.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records(IReadOnlyDictionary<string, object?>[] rows)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        foreach (var row in rows)
        {
            yield return row;
        }
    }
}
#endif
