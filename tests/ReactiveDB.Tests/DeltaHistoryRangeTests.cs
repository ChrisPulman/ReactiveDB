// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks inclusive Delta history ranges and summary counts.</summary>
public sealed class DeltaHistoryRangeTests
{
    /// <summary>First nonzero commit in the fixture.</summary>
    private const long FirstVersion = 7;

    /// <summary>Second commit in the fixture.</summary>
    private const long SecondVersion = 8;

    /// <summary>Last commit in the fixture.</summary>
    private const long LastVersion = 9;

    /// <summary>Number of commits in the first fixture.</summary>
    private const int CommitCount = 3;

    /// <summary>Number of actions in the first commit.</summary>
    private const int FirstActions = 6;

    /// <summary>Number of actions in the second commit.</summary>
    private const int SecondActions = 3;

    /// <summary>Number of additions or removals in the respective commits.</summary>
    private const int Pair = 2;

    /// <summary>Reads every commit in a nonzero inclusive range without opening data files.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SummariesIncludeBothRangeEndpoints()
    {
        const string firstPath = "_delta_log/00000000000000000007.json";
        const string secondPath = "_delta_log/00000000000000000008.json";
        const string lastPath = "_delta_log/00000000000000000009.json";
        var logs = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [firstPath] = """
                {"commitInfo":{"operation":"WRITE","timestamp":123}}
                {"add":{"path":"data/a.parquet"}}
                {"add":{"path":"data/b.parquet"}}
                {"remove":{"path":"data/old.parquet"}}
                {"cdc":{"path":"data/change.parquet"}}
                {"futureAction":{"key":"value"}}
                """,
            [secondPath] = """
                {"protocol":{"minReaderVersion":1}}
                {"remove":{"path":"data/a.parquet"}}
                {"remove":{"path":"data/b.parquet"}}
                """,
            [lastPath] = """{"add":{"path":"data/new.parquet"}}""",
        };
        var opened = new List<string>();
        var streams = new List<MemoryStream>();
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            opened.Add(path);
            if (!logs.TryGetValue(path, out var content))
            {
                throw new InvalidOperationException("Only commit logs may be opened.");
            }

            var stream = new MemoryStream(Encoding.UTF8.GetBytes(content), writable: false);
            streams.Add(stream);
            return ValueTask.FromResult<Stream>(stream);
        }

        var summaries = new List<DeltaLakeCommit>();
        await foreach (var summary in DeltaLakeHistory.ReadAsync(FirstVersion, LastVersion, Resolve, CancellationToken.None))
        {
            await Assert.That(streams[^1].CanRead).IsFalse();
            summaries.Add(summary);
        }

        await Assert.That(string.Join(",", opened)).IsEqualTo($"{firstPath},{secondPath},{lastPath}");
        await CheckSummariesAsync(summaries);
    }

    /// <summary>Stops at the largest version without overflowing after the final commit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InclusiveMaximumVersion()
    {
        const string previousPath = "_delta_log/09223372036854775806.json";
        const string maximumPath = "_delta_log/09223372036854775807.json";
        var opened = new List<string>();
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            opened.Add(path);
            if (path is not (previousPath or maximumPath))
            {
                throw new InvalidOperationException("Unexpected history path.");
            }

            return ValueTask.FromResult<Stream>(new MemoryStream("{\"add\":{\"path\":\"data\"}}"u8.ToArray(), writable: false));
        }

        var summaries = await DeltaLakeHistory.ReadAsync(long.MaxValue - 1, long.MaxValue, Resolve, CancellationToken.None).ToArrayAsync();
        await Assert.That(summaries.Length).IsEqualTo(Pair);
        await Assert.That(summaries[0].Version).IsEqualTo(long.MaxValue - 1);
        await Assert.That(summaries[1].Version).IsEqualTo(long.MaxValue);
        await Assert.That(summaries[0].AddedFiles).IsEqualTo(1);
        await Assert.That(summaries[1].AddedFiles).IsEqualTo(1);
        await Assert.That(string.Join(",", opened)).IsEqualTo($"{previousPath},{maximumPath}");
    }

    /// <summary>Checks action counts and optional commit metadata for each version.</summary>
    /// <param name="summaries">Summaries in version order.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckSummariesAsync(List<DeltaLakeCommit> summaries)
    {
        await Assert.That(summaries.Count).IsEqualTo(CommitCount);
        await Assert.That(summaries[0].Version).IsEqualTo(FirstVersion);
        await Assert.That(summaries[0].ActionCount).IsEqualTo(FirstActions);
        await Assert.That(summaries[0].AddedFiles).IsEqualTo(Pair);
        await Assert.That(summaries[0].RemovedFiles).IsEqualTo(1);
        await Assert.That(summaries[0].ChangeFiles).IsEqualTo(1);
        await Assert.That(summaries[0].Operation).IsEqualTo("WRITE");
        await Assert.That(summaries[0].Info).IsNotNull();
        await Assert.That(summaries[1].Version).IsEqualTo(SecondVersion);
        await Assert.That(summaries[1].ActionCount).IsEqualTo(SecondActions);
        await Assert.That(summaries[1].AddedFiles).IsEqualTo(0);
        await Assert.That(summaries[1].RemovedFiles).IsEqualTo(Pair);
        await Assert.That(summaries[1].ChangeFiles).IsEqualTo(0);
        await Assert.That(summaries[1].Info).IsNull();
        await Assert.That(summaries[1].Operation).IsNull();
        await Assert.That(summaries[Pair].Version).IsEqualTo(LastVersion);
        await Assert.That(summaries[Pair].ActionCount).IsEqualTo(1);
        await Assert.That(summaries[Pair].AddedFiles).IsEqualTo(1);
        await Assert.That(summaries[Pair].RemovedFiles).IsEqualTo(0);
        await Assert.That(summaries[Pair].ChangeFiles).IsEqualTo(0);
        await Assert.That(summaries[Pair].Info).IsNull();
    }
}
