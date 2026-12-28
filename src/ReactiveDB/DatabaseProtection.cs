// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Owns the data keys of one encrypted database and creates or opens its files.</summary>
/// <param name="provider">Host key source.</param>
/// <param name="identity">Database identity.</param>
/// <param name="keys">Current data keys and envelope.</param>
/// <param name="generation">Generation of the published checkpoint, or zero before the first one.</param>
/// <param name="layout">Plaintext format of the published checkpoint.</param>
internal sealed class DatabaseProtection(IDatabaseKeyProvider provider, Guid identity, ProtectedKeys keys, long generation, CheckpointLayout layout) : IDisposable
{
    /// <summary>File buffer size. Batches bypass it.</summary>
    private const int BufferSize = 1;

    /// <summary>Prevents key use during replacement and erasure.</summary>
    private readonly Lock _gate = new();

    /// <summary>Current data keys and envelope.</summary>
    private ProtectedKeys _keys = keys;

    /// <summary>Generation of the published checkpoint.</summary>
    private long _generation = generation;

    /// <summary>Plaintext format of the published checkpoint.</summary>
    private CheckpointLayout _layout = layout;

    /// <summary>Whether the keys have been cleared.</summary>
    private bool _disposed;

    /// <summary>Gets the database identity.</summary>
    internal Guid Identity => identity;

    /// <summary>Gets the current data keys and envelope. Each rotation step installs a new instance.</summary>
    internal ProtectedKeys Keys => Volatile.Read(ref _keys);

    /// <summary>Gets the plaintext format of the published checkpoint.</summary>
    internal CheckpointLayout Layout => _layout;

    /// <summary>Gets the public description of the encryption state.</summary>
    internal DatabaseEncryptionStatus Status
    {
        get
        {
            lock (_gate)
            {
                return new(_keys.KeyId, _keys.Revision, _generation, _keys.Keys.Length > 1);
            }
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _keys.EraseExcept(null);
        }
    }

    /// <summary>Creates a new database identity with a random data key.</summary>
    /// <param name="provider">Host key source.</param>
    /// <param name="token">Cancels the key lookup.</param>
    /// <returns>Protection for a database without files.</returns>
    internal static async ValueTask<DatabaseProtection> CreateAsync(IDatabaseKeyProvider provider, CancellationToken token)
    {
        var identity = Guid.NewGuid();
        var keyId = provider.CurrentKeyId;
        var wrapping = await ResolveAsync(provider, keyId, token).ConfigureAwait(false);
        try
        {
            return new(provider, identity, ProtectedEnvelope.Seal(wrapping, keyId, identity, 1, ProtectedKey.Create()), 0, CheckpointLayout.Legacy);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(wrapping);
        }
    }

    /// <summary>Opens an encrypted checkpoint file.</summary>
    /// <param name="path">Checkpoint path.</param>
    /// <param name="provider">Host key source.</param>
    /// <param name="token">Cancels input and the key lookup.</param>
    /// <returns>Verified document and the opened keys.</returns>
    internal static async ValueTask<(JsonDocument Document, DatabaseProtection Protection)> ReadAsync(string path, IDatabaseKeyProvider provider, CancellationToken token)
    {
        await using var stream = OpenRead(path);
        return await ReadAsync(stream, provider, token).ConfigureAwait(false);
    }

    /// <summary>Opens an encrypted checkpoint. No plaintext leaves this method unless every page authenticates.</summary>
    /// <param name="stream">Seekable source at position zero.</param>
    /// <param name="provider">Host key source.</param>
    /// <param name="token">Cancels input and the key lookup.</param>
    /// <returns>Verified document and the opened keys.</returns>
    /// <exception cref="DatabaseKeyException">The file is not encrypted, or its key is missing or incorrect.</exception>
    /// <exception cref="InvalidDataException">The file is damaged or modified.</exception>
    internal static async ValueTask<(JsonDocument Document, DatabaseProtection Protection)> ReadAsync(Stream stream, IDatabaseKeyProvider provider, CancellationToken token)
    {
        var head = await ReadHeadAsync(stream, token).ConfigureAwait(false);
        var envelope = ProtectedEnvelope.Read(head.Bytes.AsSpan(ProtectedHead.JournalSize), out var keyId);
        var wrapping = await ResolveAsync(provider, keyId, token).ConfigureAwait(false);
        ProtectedKeys keys;
        try
        {
            keys = ProtectedEnvelope.Open(wrapping, keyId, head.Identity, envelope);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(wrapping);
        }

        var protection = new DatabaseProtection(provider, head.Identity, keys, head.Generation, head.Layout);
        try
        {
            var image = await protection.DecryptAsync(stream, head, token).ConfigureAwait(false);
            return (await CheckpointImage.ReadAsync(image, null, token).ConfigureAwait(false), protection);
        }
        catch
        {
            protection.Dispose();
            throw;
        }
    }

    /// <summary>Verifies a plaintext or encrypted checkpoint without keeping its keys.</summary>
    /// <param name="path">Checkpoint path.</param>
    /// <param name="provider">Host key source, or null for plaintext.</param>
    /// <param name="token">Cancels input and the key lookup.</param>
    /// <returns>Verified document.</returns>
    internal static async ValueTask<JsonDocument> VerifyAsync(string path, IDatabaseKeyProvider? provider, CancellationToken token)
    {
        if (provider is null)
        {
            return await JournalFiles.ReadAsync(path, token).ConfigureAwait(false);
        }

        var (document, protection) = await ReadAsync(path, provider, token).ConfigureAwait(false);
        protection.Dispose();
        return document;
    }

    /// <summary>Opens one encrypted journal segment of this database.</summary>
    /// <param name="path">Segment path.</param>
    /// <param name="version">Commit named by the file.</param>
    /// <param name="token">Cancels input.</param>
    /// <returns>Verified document.</returns>
    /// <exception cref="InvalidDataException">The segment is plaintext, damaged, modified or belongs to another commit or database.</exception>
    internal async ValueTask<JsonDocument> ReadSegmentAsync(string path, long version, CancellationToken token)
    {
        await using var stream = OpenRead(path);
        if (stream.Length < ProtectedHead.JournalSize)
        {
            throw new InvalidDataException("Truncated encrypted journal segment.");
        }

        var bytes = new byte[ProtectedHead.JournalSize];
        await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        var head = ProtectedHead.Parse(bytes, ProtectedRole.Journal);
        if (head.Identity != identity || head.Generation != version)
        {
            throw new InvalidDataException("The encrypted journal segment belongs to another database or commit.");
        }

        var image = await DecryptAsync(stream, head, token).ConfigureAwait(false);
        return await CheckpointImage.ReadAsync(image, null, token).ConfigureAwait(false);
    }

    /// <summary>Encrypts one new file that no reader can see yet.</summary>
    /// <param name="path">Vacant staging path.</param>
    /// <param name="file">Purpose, contents and keys.</param>
    /// <param name="write">Optional write seam for recovery drills.</param>
    /// <param name="token">Cancels output.</param>
    /// <returns>Keys that the file uses. The caller publishes only while they are still current.</returns>
    internal async ValueTask<ProtectedKeys> StageAsync(
        string path,
        ProtectedFile file,
        Func<Stream, ReadOnlyMemory<byte>, CancellationToken, ValueTask>? write,
        CancellationToken token)
    {
        await using var stream = OpenWrite(path);
        return await WriteAsync(stream, file, write, token).ConfigureAwait(false);
    }

    /// <summary>Encrypts one new file or stream under its own derived key.</summary>
    /// <param name="stream">Empty destination.</param>
    /// <param name="file">Purpose, contents and keys.</param>
    /// <param name="write">Optional write seam for recovery drills.</param>
    /// <param name="token">Cancels output.</param>
    /// <returns>Keys that the file uses.</returns>
    internal async ValueTask<ProtectedKeys> WriteAsync(
        Stream stream,
        ProtectedFile file,
        Func<Stream, ReadOnlyMemory<byte>, CancellationToken, ValueTask>? write,
        CancellationToken token)
    {
        var length = 0L;
        foreach (var part in file.Image)
        {
            length += part.Length;
        }

        ProtectedKeys used;
        ProtectedHead head;
        ProtectedCipher cipher;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            used = file.Keys ?? _keys;
            head = ProtectedHead.Create(file.Role, identity, file.Number ?? (_generation + 1), length, file.Layout, used);
            cipher = used.Active.Derive(head);
        }

        using (cipher)
        {
            await ProtectedContent.WriteAsync(stream, head, cipher, file.Image, write, token).ConfigureAwait(false);
        }

        return used;
    }

    /// <summary>Copies the published checkpoint behind a new envelope.</summary>
    /// <param name="path">Published checkpoint.</param>
    /// <param name="staged">Vacant staging path.</param>
    /// <param name="replacement">Keys with the new envelope.</param>
    /// <param name="write">Optional write seam for recovery drills.</param>
    /// <param name="token">Cancels the copy.</param>
    /// <returns>Completion of flushed output.</returns>
    /// <exception cref="InvalidDataException">The published file is not the one that this handle opened.</exception>
    /// <remarks>The pages keep their bytes, so nothing is encrypted again and no nonce is used.</remarks>
    internal async ValueTask StageEnvelopeAsync(
        string path,
        string staged,
        ProtectedKeys replacement,
        Func<Stream, ReadOnlyMemory<byte>, CancellationToken, ValueTask>? write,
        CancellationToken token)
    {
        await using var source = OpenRead(path);
        var head = await ReadHeadAsync(source, token).ConfigureAwait(false);
        if (head.Identity != identity || source.Length != head.FileLength)
        {
            throw new InvalidDataException("The published checkpoint was replaced or truncated while the database was open.");
        }

        await using var destination = OpenWrite(staged);
        await ProtectedContent.CopyAsync(source, destination, head.WithEnvelope(replacement), write, token).ConfigureAwait(false);
    }

    /// <summary>Wraps one or more key sets under the provider's current key with a single lookup.</summary>
    /// <param name="sets">Data keys of consecutive envelopes.</param>
    /// <param name="token">Cancels the key lookup.</param>
    /// <returns>Sealed sets with increasing revisions.</returns>
    internal async ValueTask<ProtectedKeys[]> SealAsync(ProtectedKey[][] sets, CancellationToken token)
    {
        var keyId = provider.CurrentKeyId;
        var wrapping = await ResolveAsync(provider, keyId, token).ConfigureAwait(false);
        try
        {
            var revision = Keys.Revision;
            var prepared = new ProtectedKeys[sets.Length];
            for (var index = 0; index < sets.Length; index++)
            {
                prepared[index] = ProtectedEnvelope.Seal(wrapping, keyId, identity, revision + index + 1, sets[index]);
            }

            return prepared;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(wrapping);
        }
    }

    /// <summary>Makes published keys current and clears the keys that they replace.</summary>
    /// <param name="replacement">Keys of the published envelope.</param>
    internal void Install(ProtectedKeys replacement)
    {
        lock (_gate)
        {
            var previous = _keys;
            Volatile.Write(ref _keys, replacement);
            previous.EraseExcept(replacement);
        }
    }

    /// <summary>Records a published checkpoint.</summary>
    /// <param name="format">Plaintext format.</param>
    internal void Advance(CheckpointLayout format)
    {
        lock (_gate)
        {
            _generation++;
            _layout = format;
        }
    }

    /// <summary>Clears keys that a failed rotation prepared but did not install.</summary>
    /// <param name="prepared">Prepared keys.</param>
    internal void Discard(ProtectedKeys prepared)
    {
        lock (_gate)
        {
            prepared.EraseExcept(_keys);
        }
    }

    /// <summary>Asks the host for a key and hides host failures, which could contain key details.</summary>
    /// <param name="provider">Host key source.</param>
    /// <param name="keyId">Key identifier.</param>
    /// <param name="token">Cancels the lookup.</param>
    /// <returns>Pinned key bytes that the caller clears.</returns>
    /// <exception cref="DatabaseKeyException">The key is unavailable.</exception>
    private static async ValueTask<byte[]> ResolveAsync(IDatabaseKeyProvider provider, string keyId, CancellationToken token)
    {
        _ = ProtectedEnvelope.EncodeKeyId(keyId);
        token.ThrowIfCancellationRequested();
        var key = ProtectedKey.Allocate();
        var found = false;
        try
        {
            found = await provider.CopyKeyAsync(keyId, key, token).ConfigureAwait(false);
        }
        catch (Exception)
        {
            token.ThrowIfCancellationRequested();
            throw DatabaseKeyException.Unavailable();
        }
        finally
        {
            if (!found)
            {
                CryptographicOperations.ZeroMemory(key);
            }
        }

        return found ? key : throw DatabaseKeyException.Unavailable();
    }

    /// <summary>Reads and validates the head of an encrypted checkpoint.</summary>
    /// <param name="stream">Source at position zero.</param>
    /// <param name="token">Cancels input.</param>
    /// <returns>Validated head.</returns>
    /// <exception cref="DatabaseKeyException">The file is not encrypted.</exception>
    private static async ValueTask<ProtectedHead> ReadHeadAsync(Stream stream, CancellationToken token)
    {
        if (stream.Length < CheckpointPageFile.PageSize)
        {
            throw DatabaseKeyException.NotEncrypted();
        }

        var bytes = new byte[CheckpointPageFile.PageSize];
        await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        return ProtectedHead.IsProtected(bytes) ? ProtectedHead.Parse(bytes, ProtectedRole.Checkpoint) : throw DatabaseKeyException.NotEncrypted();
    }

    /// <summary>Opens a file for sequential batches.</summary>
    /// <param name="path">Existing file.</param>
    /// <returns>Unbuffered stream.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static FileStream OpenRead(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);

    /// <summary>Creates a new file. An existing file is never opened for writing.</summary>
    /// <param name="path">Vacant path.</param>
    /// <returns>Unbuffered write-through stream.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static FileStream OpenWrite(string path) =>
        new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous | FileOptions.WriteThrough);

    /// <summary>Decrypts all pages behind a validated head.</summary>
    /// <param name="stream">Source positioned after the head.</param>
    /// <param name="head">Validated head.</param>
    /// <param name="token">Cancels input.</param>
    /// <returns>Authenticated plaintext image.</returns>
    private async ValueTask<ArraySegment<byte>> DecryptAsync(Stream stream, ProtectedHead head, CancellationToken token)
    {
        using var cipher = Keys.Find(head.KeyId).Derive(head);
        return await ProtectedContent.ReadAsync(stream, head, cipher, token).ConfigureAwait(false);
    }
}
