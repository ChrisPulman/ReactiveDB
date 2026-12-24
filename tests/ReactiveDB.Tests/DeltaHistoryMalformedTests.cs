// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks malformed history envelopes and forward-compatible actions.</summary>
public sealed class DeltaHistoryMalformedTests
{
    /// <summary>The log version read by each test.</summary>
    private const long Version = 0;

    /// <summary>Exactly one nonblank action name and object payload are required.</summary>
    /// <param name="json">Malformed action envelope.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments(" \t\r\n\n  ")]
    [Arguments("null")]
    [Arguments("[]")]
    [Arguments("1")]
    [Arguments("{}")]
    [Arguments("{\"\":{}}")]
    [Arguments("{\"  \":{}}")]
    [Arguments("{\"add\":null}")]
    [Arguments("{\"add\":[]}")]
    [Arguments("{\"add\":1}")]
    [Arguments("{\"add\":\"file\"}")]
    [Arguments("{\"add\":{},\"remove\":{}}")]
    [Arguments("{\"add\":{},\"add\":{}}")]
    public async Task MalformedEnvelopeFailsBothStreams(string json)
    {
        var resolve = Resolver(json);
        await Assert.That(async () => await ReadCommitsAsync(resolve)).Throws<FormatException>();
        await Assert.That(async () => await ReadActionsAsync(resolve)).Throws<FormatException>();
    }

    /// <summary>Each commit permits at most one commitInfo action.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DuplicateCommitInfoFailsBothStreams()
    {
        const string json = "{\"commitInfo\":{\"operation\":\"WRITE\"}}\n{\"add\":{}}\n{\"commitInfo\":{}}";
        var resolve = Resolver(json);
        await Assert.That(async () => await ReadCommitsAsync(resolve)).Throws<FormatException>();
        await Assert.That(async () => await ReadActionsAsync(resolve)).Throws<FormatException>();
    }

    /// <summary>Malformed JSON retains its parser exception for both streams.</summary>
    /// <param name="json">Invalid JSON line.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("{")]
    [Arguments("{\"add\":")]
    [Arguments("{\"add\":{}} trailing")]
    public async Task MalformedJsonFailsBothStreams(string json)
    {
        var resolve = Resolver(json);
        await Assert.That(async () => await ReadCommitsAsync(resolve)).Throws<JsonException>();
        await Assert.That(async () => await ReadActionsAsync(resolve)).Throws<JsonException>();
    }

    /// <summary>Rejects invalid UTF-8 even in a file payload skipped by a summary scan.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidUtf8FailsBothStreams()
    {
        byte[] bytes = [.. "{\"add\":{\"path\":\""u8, byte.MaxValue, .. "\"}}"u8];
        Func<string, CancellationToken, ValueTask<Stream>> open = (_, _) => ValueTask.FromResult<Stream>(new MemoryStream(bytes, writable: false));
        await Assert.That(async () => await ReadCommitsAsync(open)).Throws<JsonException>();
        await Assert.That(async () => await ReadActionsAsync(open)).Throws<JsonException>();
    }

    /// <summary>Unknown object actions survive both streams and remain readable after enumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnknownActionIsRetained()
    {
        const string json = "{\"futureAction\":{\"nested\":{\"value\":\"kept\"}}}";
        var resolve = Resolver(json);
        var commits = await DeltaLakeHistory.ReadAsync(Version, Version, resolve, CancellationToken.None).ToArrayAsync();
        var actions = await DeltaLakeHistory.ReadActionsAsync(Version, Version, resolve, CancellationToken.None).ToArrayAsync();
        await Assert.That(commits.Length).IsEqualTo(1);
        await Assert.That(commits[0].Version).IsEqualTo(Version);
        await Assert.That(commits[0].ActionCount).IsEqualTo(1);
        await Assert.That(actions.Length).IsEqualTo(1);
        await Assert.That(actions[0].Version).IsEqualTo(Version);
        await Assert.That(actions[0].Ordinal).IsEqualTo(0);
        await Assert.That(actions[0].Name).IsEqualTo("futureAction");
        await Assert.That(actions[0].Value.GetProperty("nested").GetProperty("value").GetString()).IsEqualTo("kept");
    }

    /// <summary>Creates a fresh log stream for each enumeration.</summary>
    /// <param name="json">UTF-8 log contents.</param>
    /// <returns>Resolver for the requested log version.</returns>
    private static Func<string, CancellationToken, ValueTask<Stream>> Resolver(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        return (_, _) => ValueTask.FromResult<Stream>(new MemoryStream(bytes, writable: false));
    }

    /// <summary>Fully enumerates commit summaries.</summary>
    /// <param name="resolve">Log stream resolver.</param>
    /// <returns>Enumeration completion.</returns>
    private static async Task ReadCommitsAsync(Func<string, CancellationToken, ValueTask<Stream>> resolve) =>
        _ = await DeltaLakeHistory.ReadAsync(Version, Version, resolve, CancellationToken.None).ToArrayAsync();

    /// <summary>Fully enumerates history actions.</summary>
    /// <param name="resolve">Log stream resolver.</param>
    /// <returns>Enumeration completion.</returns>
    private static async Task ReadActionsAsync(Func<string, CancellationToken, ValueTask<Stream>> resolve) =>
        _ = await DeltaLakeHistory.ReadActionsAsync(Version, Version, resolve, CancellationToken.None).ToArrayAsync();
}
