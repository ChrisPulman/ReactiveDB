// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks random version four UUID generation.</summary>
public sealed class UuidFourTests
{
    /// <summary>Each alias generates a fresh RFC variant version four identifier per row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GeneratesPerRow()
    {
        const int count = 32;
        const int version = 4;
        foreach (var name in new[] { "uuid", "uuidv4", "gen_random_uuid" })
        {
            var rows = await new Database().Current.QuerySql($"SELECT {name}() AS value FROM range(32) r(i)", CancellationToken.None).ToArrayAsync();
            var values = new HashSet<Guid>();
            await Assert.That(rows.Length).IsEqualTo(count);
            foreach (var row in rows)
            {
                var value = (Guid)row["value"]!;
                await Assert.That(values.Add(value)).IsTrue();
                await Assert.That(value.Version).IsEqualTo(version);
                await Assert.That("89ab".Contains(value.ToString()[19], StringComparison.Ordinal)).IsTrue();
            }
        }
    }

    /// <summary>Rejects arguments for all generator aliases.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsArguments()
    {
        foreach (var name in new[] { "uuid", "uuidv4", "gen_random_uuid" })
        {
            foreach (var argument in new[] { "1", "NULL" })
            {
                await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {name}({argument})", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
            }
        }
    }
}
