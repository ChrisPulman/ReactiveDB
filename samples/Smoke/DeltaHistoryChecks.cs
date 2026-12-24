// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using System.Text;
using ReactiveDB;

namespace Smoke;

/// <summary>Checks Delta commit summaries and raw actions in the Native AOT package consumer.</summary>
internal static class DeltaHistoryChecks
{
    /// <summary>First commit in the inclusive history window.</summary>
    private const long FirstVersion = 4L;

    /// <summary>Final commit in the inclusive history window.</summary>
    private const long LastVersion = 5L;

    /// <summary>Verifies commit counters, metadata, action ordinals and retained JSON payloads.</summary>
    /// <returns>Whether summary and action enumeration preserve the fixture history.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        const int maximumLineBytes = 1_024;
        const int expectedOpens = 4;
        const string first = """
            {"commitInfo":{"operation":"WRITE","userName":"sensor","timestamp":123,"operationMetrics":{"numOutputRows":1}}}
            {"add":{"path":"part-1.parquet","dataChange":true}}
            {"custom":{"future":true}}
            """;
        const string last = """
            {"remove":{"path":"part-1.parquet","dataChange":false}}
            {"cdc":{"path":"changes.parquet","dataChange":true}}
            """;
        var logs = new Dictionary<string, string>(StringComparer.Ordinal) { ["_delta_log/00000000000000000004.json"] = first, ["_delta_log/00000000000000000005.json"] = last };
        var opened = new List<string>();
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            opened.Add(path);
            return new(new MemoryStream(Encoding.UTF8.GetBytes(logs[path]), writable: false));
        }

        var commits = new List<DeltaLakeCommit>();
        await foreach (var commit in DeltaLakeHistory.ReadAsync(FirstVersion, LastVersion, Resolve, maximumLineBytes, CancellationToken.None).ConfigureAwait(false))
        {
            commits.Add(commit);
        }

        var actions = new List<DeltaLakeAction>();
        await foreach (var action in DeltaLakeHistory.ReadActionsAsync(FirstVersion, LastVersion, Resolve, CancellationToken.None).ConfigureAwait(false))
        {
            actions.Add(action);
        }

        return opened.Count == expectedOpens && ValidCommits(commits) && ValidActions(actions);
    }

    /// <summary>Checks typed summary fields and JSON surviving completed stream enumeration.</summary>
    /// <param name="commits">Summaries in version order.</param>
    /// <returns>Whether counters and commit metadata match.</returns>
    private static bool ValidCommits(List<DeltaLakeCommit> commits)
    {
        const int expectedCount = 2;
        const long lastActions = 2L;
        if (commits.Count != expectedCount || commits[0].Version != FirstVersion || commits[1].Version != LastVersion)
        {
            return false;
        }

        var last = commits[1];
        return ValidFirstCommit(commits[0]) && last.ActionCount == lastActions && last.RemovedFiles == 1 && last.ChangeFiles == 1;
    }

    /// <summary>Checks the added-file commit's convenience fields and retained metrics.</summary>
    /// <param name="commit">First summary.</param>
    /// <returns>Whether its raw and typed fields agree.</returns>
    private static bool ValidFirstCommit(DeltaLakeCommit commit)
    {
        const long expectedActions = 3L;
        const long timestamp = 123L;
        return commit.ActionCount == expectedActions && commit.AddedFiles == 1 && commit.RemovedFiles == 0 && commit.ChangeFiles == 0
            && commit.Operation == "WRITE" && commit.UserName == "sensor" && commit.Timestamp == timestamp
            && commit.OperationMetrics?.GetProperty("numOutputRows").GetInt32() == 1;
    }

    /// <summary>Checks version-local action ordinals and format-independent raw paths.</summary>
    /// <param name="actions">Actions retained after all streams close.</param>
    /// <returns>Whether action payloads and ordinal reset match.</returns>
    private static bool ValidActions(List<DeltaLakeAction> actions)
    {
        const int expectedCount = 5;
        const int removePosition = 3;
        const int changePosition = 4;
        if (actions.Count != expectedCount)
        {
            return false;
        }

        return ValidFirstActions(actions) && actions[removePosition].Version == LastVersion && actions[removePosition].Ordinal == 0
            && actions[removePosition].Path == "part-1.parquet" && actions[removePosition].DataChange is false
            && actions[changePosition].Name == "cdc" && actions[changePosition].Path == "changes.parquet";
    }

    /// <summary>Checks the first commit's actions including an unknown payload.</summary>
    /// <param name="actions">Complete ordered history.</param>
    /// <returns>Whether the first action group preserves its metadata.</returns>
    private static bool ValidFirstActions(List<DeltaLakeAction> actions)
    {
        const int customPosition = 2;
        return actions[0].Name == "commitInfo" && actions[0].Ordinal == 0
            && actions[1].Name == "add" && actions[1].Ordinal == 1 && actions[1].DataChange is true
            && actions[customPosition].Value.GetProperty("future").GetBoolean();
    }
}
#endif
