// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks individual Delta history actions and detached payloads.</summary>
public sealed class DeltaHistoryActionsTests
{
    /// <summary>First commit containing every supported file action and an unknown action.</summary>
    private const string FirstCommit = """
        {"commitInfo":{"operation":"WRITE"}}
        {"add":{"path":"raw/../part%20name","dataChange":true,"unknown":{"inside":17}}}
        {"remove":{"path":"old.parquet","dataChange":false}}
        {"cdc":{"path":"change.parquet","dataChange":true}}
        {"futureAction":{"path":"untrusted","dataChange":true,"nested":{"text":"retained"}}}
        """;

    /// <summary>Second commit with absent or incorrectly typed convenience fields.</summary>
    private const string SecondCommit = """
        {"add":{"dataChange":"true"}}
        {"remove":{"path":123,"dataChange":null}}
        {"cdc":{"path":null,"dataChange":0}}
        """;

    /// <summary>Action version, ordinal, name, convenience fields and raw payload survive stream disposal.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadsActionsAndRetainsDetachedValues()
    {
        const long firstVersion = 4;
        const long secondVersion = 5;
        const string firstPath = "_delta_log/00000000000000000004.json";
        const string secondPath = "_delta_log/00000000000000000005.json";
        var requested = new List<string>();
        var opened = new List<MemoryStream>();
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            requested.Add(path);
            var text = path == firstPath ? FirstCommit : SecondCommit;
            var stream = new MemoryStream(Encoding.UTF8.GetBytes(text), writable: false);
            opened.Add(stream);
            return ValueTask.FromResult<Stream>(stream);
        }

        var actions = await DeltaLakeHistory.ReadActionsAsync(firstVersion, secondVersion, Resolve, CancellationToken.None).ToArrayAsync();
        const int actionCount = 8;
        const int removeIndex = 2;
        const int cdcIndex = 3;
        const int unknownIndex = 4;
        const int nextAddIndex = 5;
        const int nextRemoveIndex = 6;
        const int nextCdcIndex = 7;
        await Assert.That(actions.Length).IsEqualTo(actionCount);
        await Assert.That(requested).IsEquivalentTo([firstPath, secondPath]);
        await Assert.That(requested[0]).IsEqualTo(firstPath);
        await Assert.That(requested[1]).IsEqualTo(secondPath);
        foreach (var stream in opened)
        {
            await Assert.That(stream.CanRead).IsFalse();
        }

        await AssertActionAsync(actions[0], firstVersion, 0, "commitInfo", null, null);
        await AssertActionAsync(actions[1], firstVersion, 1, "add", "raw/../part%20name", true);
        await AssertActionAsync(actions[removeIndex], firstVersion, removeIndex, "remove", "old.parquet", false);
        await AssertActionAsync(actions[cdcIndex], firstVersion, cdcIndex, "cdc", "change.parquet", true);
        await AssertActionAsync(actions[unknownIndex], firstVersion, unknownIndex, "futureAction", null, null);
        await AssertActionAsync(actions[nextAddIndex], secondVersion, 0, "add", null, null);
        await AssertActionAsync(actions[nextRemoveIndex], secondVersion, 1, "remove", null, null);
        await AssertActionAsync(actions[nextCdcIndex], secondVersion, removeIndex, "cdc", null, null);
        const int inside = 17;
        await Assert.That(actions[1].Value.GetProperty("unknown").GetProperty(nameof(inside)).GetInt32()).IsEqualTo(inside);
        await Assert.That(actions[unknownIndex].Value.GetProperty("nested").GetProperty("text").GetString()).IsEqualTo("retained");
        await Assert.That(actions[nextAddIndex].Value.GetProperty("dataChange").GetString()).IsEqualTo("true");
    }

    /// <summary>Checks a single action's public metadata and retained JSON object.</summary>
    /// <param name="action">Decoded action.</param>
    /// <param name="version">Expected commit version.</param>
    /// <param name="ordinal">Expected action index within the commit.</param>
    /// <param name="name">Expected action name.</param>
    /// <param name="path">Expected convenience path.</param>
    /// <param name="dataChange">Expected convenience flag.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    private static async Task AssertActionAsync(DeltaLakeAction action, long version, long ordinal, string name, string? path, bool? dataChange)
    {
        await Assert.That(action.Version).IsEqualTo(version);
        await Assert.That(action.Ordinal).IsEqualTo(ordinal);
        await Assert.That(action.Name).IsEqualTo(name);
        await Assert.That(action.Path).IsEqualTo(path);
        await Assert.That(action.DataChange).IsEqualTo(dataChange);
        await Assert.That(action.Value.ValueKind).IsEqualTo(JsonValueKind.Object);
    }
}
