// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks commit information and optional history metadata.</summary>
public sealed class DeltaHistoryMetadataTests
{
    /// <summary>Fixture log version.</summary>
    private const long Version = 12;

    /// <summary>Commit timestamp.</summary>
    private const long Timestamp = 1_700_000_000_123;

    /// <summary>Timestamp assigned during commit.</summary>
    private const long InCommitTimestamp = 1_700_000_000_456;

    /// <summary>Read version reported by the commit.</summary>
    private const long ReadVersion = 4;

    /// <summary>Maximum line size for the explicit-limit overload.</summary>
    private const int LineLimit = 4096;

    /// <summary>Expected number of actions in the complete fixture.</summary>
    private const long ActionCount = 5;

    /// <summary>Index and value of the nested fixture element.</summary>
    private const int NestedIndex = 2;

    /// <summary>Numeric operation value in the malformed fixture.</summary>
    private const int InvalidOperation = 42;

    /// <summary>Complete commit information followed by file actions.</summary>
    private static readonly byte[] FullLog =
    [
        .. "{\"commitInfo\":{\"timestamp\":1700000000123,\"inCommitTimestamp\":1700000000456,\"operation\":\"MERGE\",\"userName\":\"Ada\",\"userId\":\"u-42\","u8,
        .. "\"userMetadata\":\"job\",\"engineInfo\":\"engine-1\",\"isolationLevel\":\"Serializable\",\"readVersion\":4,\"isBlindAppend\":false,"u8,
        .. "\"operationParameters\":{\"predicate\":\"x > 1\",\"nested\":{\"items\":[1,null,{\"key\":\"inside\"}]}},"u8,
        .. "\"operationMetrics\":{\"numOutputRows\":\"4\",\"files\":2},\"custom\":{\"details\":[true,\"keep\"]}}}\n"u8,
        .. "{\"add\":{\"path\":\"a.parquet\"}}\n{\"remove\":{\"path\":\"b.parquet\"}}\n"u8,
        .. "{\"cdc\":{\"path\":\"c.parquet\"}}\n{\"protocol\":{\"minReaderVersion\":1}}"u8,
    ];

    /// <summary>All convenience properties and nested raw information survive stream disposal.</summary>
    /// <param name="explicitLimit">Whether to use the explicit line-size overload.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CompleteCommitInfo(bool explicitLimit)
    {
        var opened = new List<MemoryStream>();
        var requested = new List<string>();
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            requested.Add(path);
            var stream = new MemoryStream(FullLog, writable: false);
            opened.Add(stream);
            return ValueTask.FromResult<Stream>(stream);
        }

        var history = explicitLimit
            ? DeltaLakeHistory.ReadAsync(Version, Version, Resolve, LineLimit, CancellationToken.None)
            : DeltaLakeHistory.ReadAsync(Version, Version, Resolve, CancellationToken.None);
        var commits = await history.ToArrayAsync();
        await Assert.That(commits.Length).IsEqualTo(1);
        await Assert.That(requested.Count).IsEqualTo(1);
        await Assert.That(requested[0]).IsEqualTo("_delta_log/00000000000000000012.json");
        await Assert.That(opened[0].CanRead).IsFalse();
        var commit = commits[0];
        await Assert.That(commit.Version).IsEqualTo(Version);
        await Assert.That(commit.ActionCount).IsEqualTo(ActionCount);
        await Assert.That(commit.AddedFiles).IsEqualTo(1L);
        await Assert.That(commit.RemovedFiles).IsEqualTo(1L);
        await Assert.That(commit.ChangeFiles).IsEqualTo(1L);
        await Assert.That(commit.Timestamp).IsEqualTo((long?)Timestamp);
        await Assert.That(commit.InCommitTimestamp).IsEqualTo((long?)InCommitTimestamp);
        await Assert.That(commit.ReadVersion).IsEqualTo((long?)ReadVersion);
        await Assert.That(commit.Operation).IsEqualTo("MERGE");
        await Assert.That(commit.UserName).IsEqualTo("Ada");
        await Assert.That(commit.UserId).IsEqualTo("u-42");
        await Assert.That(commit.UserMetadata).IsEqualTo("job");
        await Assert.That(commit.EngineInfo).IsEqualTo("engine-1");
        await Assert.That(commit.IsolationLevel).IsEqualTo("Serializable");
        await Assert.That(commit.IsBlindAppend.HasValue).IsTrue();
        await Assert.That(commit.IsBlindAppend.GetValueOrDefault()).IsFalse();
        await Assert.That(commit.OperationParameters.HasValue).IsTrue();
        var parameters = commit.OperationParameters.GetValueOrDefault();
        await Assert.That(parameters.GetProperty("predicate").GetString()).IsEqualTo("x > 1");
        await Assert.That(parameters.GetProperty("nested").GetProperty("items")[NestedIndex].GetProperty("key").GetString()).IsEqualTo("inside");
        await Assert.That(commit.OperationMetrics.HasValue).IsTrue();
        var metrics = commit.OperationMetrics.GetValueOrDefault();
        await Assert.That(metrics.GetProperty("numOutputRows").GetString()).IsEqualTo("4");
        await Assert.That(metrics.GetProperty("files").GetInt32()).IsEqualTo(NestedIndex);
        await Assert.That(commit.Info.HasValue).IsTrue();
        var info = commit.Info.GetValueOrDefault();
        await Assert.That(info.GetProperty("custom").GetProperty("details")[1].GetString()).IsEqualTo("keep");
    }

    /// <summary>Absent commit information and absent fields remain null.</summary>
    /// <param name="log">Log with no information or an empty information object.</param>
    /// <param name="hasInfo">Whether the raw information object is present.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("{\"add\":{}}", false)]
    [Arguments("{\"commitInfo\":{}}", true)]
    public async Task AbsentFields(string log, bool hasInfo)
    {
        var commit = await ReadSingleAsync(log);
        await Assert.That(commit.Info.HasValue).IsEqualTo(hasInfo);
        if (hasInfo)
        {
            await Assert.That(commit.Info.GetValueOrDefault().ValueKind).IsEqualTo(JsonValueKind.Object);
        }

        await AssertMissingAsync(commit);
    }

    /// <summary>Wrongly typed optional fields are ignored in convenience properties but retained in raw information.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MistypedFields()
    {
        const string log = "{\"commitInfo\":{\"timestamp\":\"123\",\"inCommitTimestamp\":1.25,\"readVersion\":9223372036854775808,"
            + "\"operation\":42,\"userName\":true,\"userId\":{},\"userMetadata\":[],\"engineInfo\":null,\"isolationLevel\":1,"
            + "\"isBlindAppend\":\"true\",\"operationParameters\":[],\"operationMetrics\":\"bad\",\"custom\":{\"ok\":true}}}";
        var commit = await ReadSingleAsync(log);
        await AssertMissingAsync(commit);
        await Assert.That(commit.Info.HasValue).IsTrue();
        var info = commit.Info.GetValueOrDefault();
        await Assert.That(info.GetProperty("operation").GetInt32()).IsEqualTo(InvalidOperation);
        await Assert.That(info.GetProperty("operationParameters").ValueKind).IsEqualTo(JsonValueKind.Array);
        await Assert.That(info.GetProperty("custom").GetProperty("ok").GetBoolean()).IsTrue();
    }

    /// <summary>Checks all projected properties for absent or incompatible values.</summary>
    /// <param name="commit">History entry.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertMissingAsync(DeltaLakeCommit commit)
    {
        await Assert.That(commit.Timestamp).IsNull();
        await Assert.That(commit.InCommitTimestamp).IsNull();
        await Assert.That(commit.ReadVersion).IsNull();
        await Assert.That(commit.Operation).IsNull();
        await Assert.That(commit.UserName).IsNull();
        await Assert.That(commit.UserId).IsNull();
        await Assert.That(commit.UserMetadata).IsNull();
        await Assert.That(commit.EngineInfo).IsNull();
        await Assert.That(commit.IsolationLevel).IsNull();
        await Assert.That(commit.IsBlindAppend).IsNull();
        await Assert.That(commit.OperationParameters).IsNull();
        await Assert.That(commit.OperationMetrics).IsNull();
    }

    /// <summary>Reads a single commit from an in-memory resolver.</summary>
    /// <param name="log">JSON Lines commit.</param>
    /// <returns>The detached commit summary.</returns>
    private static async Task<DeltaLakeCommit> ReadSingleAsync(string log)
    {
        var bytes = Encoding.UTF8.GetBytes(log);
        ValueTask<Stream> Resolve(string _, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(bytes, writable: false));
        }

        return await DeltaLakeHistory.ReadAsync(0, 0, Resolve, CancellationToken.None).SingleAsync();
    }
}
