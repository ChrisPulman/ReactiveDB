// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Bounds cooperative recovery work between asynchronous scheduling points.</summary>
internal static class JournalRecoveryWork
{
    /// <summary>Maximum files processed before yielding.</summary>
    private const int FileBatchSize = 256;

    /// <summary>Maximum bytes hashed before yielding.</summary>
    private const int HashBatchSize = 65_536;

    /// <summary>Moves large DOM parses off the caller before parsing verified bytes.</summary>
    /// <param name="payload">Verified JSON payload.</param>
    /// <param name="token">Cancels before and after parsing.</param>
    /// <returns>Owned JSON document.</returns>
    /// <exception cref="InvalidDataException">The payload is malformed JSON.</exception>
    internal static async ValueTask<JsonDocument> ParseAsync(ReadOnlyMemory<byte> payload, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (payload.Length > HashBatchSize)
        {
            await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        }

        return Parse(payload, token);
    }

    /// <summary>Discovers published commits without an unbounded synchronous prefix.</summary>
    /// <param name="path">Checkpoint path.</param>
    /// <param name="token">Cancels discovery.</param>
    /// <returns>All published segments in commit order.</returns>
    /// <exception cref="InvalidDataException">A segment name is invalid.</exception>
    internal static async ValueTask<SortedDictionary<long, string>> DiscoverAsync(string path, CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        token.ThrowIfCancellationRequested();
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        token.ThrowIfCancellationRequested();
        var directory = $"{path}.wal";
        var files = new SortedDictionary<long, string>();
        if (!Directory.Exists(directory))
        {
            return files;
        }

        var count = 0;
        foreach (var file in Directory.EnumerateFiles(directory, "*.wal"))
        {
            token.ThrowIfCancellationRequested();
            var name = Path.GetFileNameWithoutExtension(file);
            const int digits = 20;
            if (name.Length != digits || !long.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var version))
            {
                throw new InvalidDataException("Invalid ReactiveDB journal segment name.");
            }

            files.Add(version, file);
            count++;
            if (count != FileBatchSize)
            {
                continue;
            }

            count = 0;
            await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        }

        token.ThrowIfCancellationRequested();
        return files;
    }

    /// <summary>Hashes legacy payloads with bounded cancellable work.</summary>
    /// <param name="payload">Bytes covered by the stored digest.</param>
    /// <param name="token">Cancels verification.</param>
    /// <returns>The SHA256 digest without changing the persisted format.</returns>
    internal static async ValueTask<byte[]> HashAsync(ReadOnlyMemory<byte> payload, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (payload.Length <= HashBatchSize)
        {
            var digest = SHA256.HashData(payload.Span);
            token.ThrowIfCancellationRequested();
            return digest;
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var length = Math.Min(payload.Length, HashBatchSize);
            hash.AppendData(payload.Span[..length]);
            payload = payload[length..];
            if (payload.IsEmpty)
            {
                break;
            }

            await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        }

        token.ThrowIfCancellationRequested();
        return hash.GetHashAndReset();
    }

    /// <summary>Parses verified bytes and releases a cancelled result before ownership transfer.</summary>
    /// <param name="payload">Verified JSON payload.</param>
    /// <param name="token">Cancels parsing boundaries.</param>
    /// <returns>Owned JSON document.</returns>
    /// <exception cref="InvalidDataException">The payload is malformed JSON.</exception>
    private static JsonDocument Parse(ReadOnlyMemory<byte> payload, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            var document = JsonDocument.Parse(payload);
            if (token.IsCancellationRequested)
            {
                document.Dispose();
                token.ThrowIfCancellationRequested();
            }

            return document;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Malformed ReactiveDB checkpoint or journal payload.", exception);
        }
    }
}
