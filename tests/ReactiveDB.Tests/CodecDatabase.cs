// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ReactiveDB.Tests;

/// <summary>Owns one database file that tests reopen with different codecs.</summary>
internal sealed class CodecDatabase : IDisposable
{
    /// <summary>Extension envelope in checkpoint content.</summary>
    private static readonly Regex Envelope = new(
        "\\{\"[^\"]*extension\":\"[^\"]+\",\"version\":\\d+,\"payload\":\"[^\"]*\"\\}",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Temporary directory.</summary>
    private readonly TransferRoot _root = new();

    /// <summary>Gets the database file.</summary>
    internal string Path => _root.Combine("codec.dbrx");

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _root.Dispose();

    /// <summary>Opens the file with the supplied codecs.</summary>
    /// <param name="codecs">Registered codecs.</param>
    /// <returns>Open database.</returns>
    internal ValueTask<DatabaseFile> OpenAsync(params ExtensionCodec[] codecs)
    {
        var schema = new DatabaseSchema();
        foreach (var codec in codecs)
        {
            schema = schema.RegisterCodec(codec);
        }

        return DatabaseFile.OpenAsync(Path, schema, CancellationToken.None);
    }

    /// <summary>Opens the file, runs statements and closes it again.</summary>
    /// <param name="codec">Optional codec.</param>
    /// <param name="statements">SQL statements.</param>
    /// <returns>Completion.</returns>
    internal async Task RunAsync(ExtensionCodec? codec, params string[] statements)
    {
        await using var database = await (codec is null ? OpenAsync() : OpenAsync(codec));
        foreach (var statement in statements)
        {
            _ = await database.ExecuteSqlAsync(statement, CancellationToken.None);
        }
    }

    /// <summary>Writes a checkpoint without changing any row.</summary>
    /// <param name="codecs">Registered codecs.</param>
    /// <returns>Completion.</returns>
    internal async Task CheckpointAsync(params ExtensionCodec[] codecs)
    {
        await using var database = await OpenAsync(codecs);
        await database.CheckpointAsync(CancellationToken.None);
    }

    /// <summary>Reads the verified checkpoint content.</summary>
    /// <returns>JSON text.</returns>
    internal async Task<string> ReadAsync()
    {
        using var document = await JournalFiles.ReadAsync(Path, CancellationToken.None);
        return document.RootElement.GetRawText();
    }

    /// <summary>Replaces the checkpoint content and its checksum.</summary>
    /// <param name="change">Produces the new JSON text.</param>
    /// <returns>Completion.</returns>
    internal async Task RewriteAsync(Func<string, string> change)
    {
        var before = await ReadAsync();
        var after = change(before);
        await Assert.That(after).IsNotEqualTo(before);
        var payload = Encoding.UTF8.GetBytes(after);
        byte[] image = [.. SHA256.HashData(payload), .. payload];
        await File.WriteAllBytesAsync(Path, image, CancellationToken.None);
    }

    /// <summary>Extracts every extension envelope in stored order.</summary>
    /// <returns>Envelope texts.</returns>
    internal async Task<string[]> EnvelopesAsync()
    {
        var json = await ReadAsync();
        var matches = Envelope.Matches(json);
        var envelopes = new string[matches.Count];
        for (var index = 0; index < envelopes.Length; index++)
        {
            envelopes[index] = matches[index].Value;
        }

        Array.Sort(envelopes, StringComparer.Ordinal);
        return envelopes;
    }
}
