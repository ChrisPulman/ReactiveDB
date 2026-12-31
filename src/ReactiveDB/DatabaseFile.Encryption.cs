// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Opens encrypted databases and rotates their keys.</summary>
public sealed partial class DatabaseFile
{
    /// <summary>Gets the encryption state, or null for an unencrypted database.</summary>
    public DatabaseEncryptionStatus? EncryptionStatus => _protection?.Status;

    /// <summary>Opens an existing file or starts an empty catalog with host settings.</summary>
    /// <param name="path">Checkpoint path. New extensionless paths receive the default extension.</param>
    /// <param name="schema">All table registrations needed to recover or write this database.</param>
    /// <param name="options">Host settings, including the key provider of an encrypted database.</param>
    /// <param name="cancellationToken">Cancels opening and recovery.</param>
    /// <returns>A database owning an exclusive sidecar lock until disposal.</returns>
    /// <exception cref="DatabaseKeyException">The file is encrypted and no provider was supplied, the reverse, or the key is missing or incorrect.</exception>
    /// <exception cref="InvalidDataException">The file is damaged, modified or has an unsupported version.</exception>
    /// <exception cref="InvalidOperationException">The extension manifest is invalid.</exception>
    public static ValueTask<DatabaseFile> OpenAsync(string path, DatabaseSchema schema, DatabaseFileOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        return OpenCoreAsync(path, schema, DatabaseFileStorage.Platform with { Extensions = options.Extensions }, options.KeyProvider, cancellationToken);
    }

    /// <summary>Wraps the data key with the provider's current key and atomically replaces the envelope.</summary>
    /// <param name="cancellationToken">Cancels before publication.</param>
    /// <returns>Completion of the durable replacement.</returns>
    /// <exception cref="InvalidOperationException">The database is not encrypted.</exception>
    /// <exception cref="DatabaseKeyException">The provider did not supply its current key.</exception>
    /// <exception cref="IOException">Publication failed or its durability could not be confirmed.</exception>
    /// <remarks>
    /// The stored content is not encrypted again. Someone who kept the old wrapping key and an old copy of the file can still read
    /// that copy. Use <see cref="RotateDataKeyAsync"/> when a data key may be compromised.
    /// Readers and writers continue during the rotation.
    /// </remarks>
    public async ValueTask RotateWrappingKeyAsync(CancellationToken cancellationToken)
    {
        var protection = await EnterRotationAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var prepared = await protection.SealAsync([protection.Keys.Keys], cancellationToken).ConfigureAwait(false);
            await PublishEnvelopeAsync(protection, prepared[0], cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _checkpointPublication.Writer.TryWrite(0);
        }
    }

    /// <summary>Creates a new data key and rewrites the content into a new generation under it.</summary>
    /// <param name="cancellationToken">Cancels before the next publication.</param>
    /// <returns>Completion after no live content uses the previous data key.</returns>
    /// <exception cref="InvalidOperationException">The database is not encrypted.</exception>
    /// <exception cref="DatabaseKeyException">The provider did not supply its current key.</exception>
    /// <exception cref="IOException">Publication failed or its durability could not be confirmed.</exception>
    /// <remarks>
    /// The envelope uses the provider's current key. An interrupted rotation leaves a readable database that reports
    /// <see cref="DatabaseEncryptionStatus.RotationPending"/>. Call this method again to finish it.
    /// Readers and writers continue during the rotation. Backups keep their own keys.
    /// </remarks>
    public async ValueTask RotateDataKeyAsync(CancellationToken cancellationToken)
    {
        var protection = await EnterRotationAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (protection.Status.RotationPending)
            {
                // Finish the earlier rotation first, so that an envelope never needs more than two data keys.
                var finished = await protection.SealAsync([[protection.Keys.Active]], cancellationToken).ConfigureAwait(false);
                await PublishContentAsync(protection, finished[0], protection.Layout, cancellationToken).ConfigureAwait(false);
            }

            var created = ProtectedKey.Create();
            var prepared = await protection.SealAsync([[created, protection.Keys.Active], [created]], cancellationToken).ConfigureAwait(false);
            try
            {
                // New commits use the new key as soon as this envelope is durable. The following checkpoint covers all older commits.
                await PublishEnvelopeAsync(protection, prepared[0], cancellationToken).ConfigureAwait(false);
                await PublishContentAsync(protection, prepared[1], protection.Layout, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                protection.Discard(prepared[1]);
            }
        }
        finally
        {
            _ = _checkpointPublication.Writer.TryWrite(0);
        }
    }

    /// <summary>Acquires a lease, opens or creates the protection and recovers the database.</summary>
    /// <param name="path">Checkpoint path.</param>
    /// <param name="schema">Registered mappings.</param>
    /// <param name="storage">Staging writers, barrier and write seam.</param>
    /// <param name="provider">Host key source, or null for an unencrypted database.</param>
    /// <param name="cancellationToken">Cancels recovery.</param>
    /// <param name="onRelationBatch">Optional observer at a relation recovery batch boundary.</param>
    /// <returns>Open file database.</returns>
    internal static async ValueTask<DatabaseFile> OpenCoreAsync(
        string path,
        DatabaseSchema schema,
        DatabaseFileStorage storage,
        IDatabaseKeyProvider? provider,
        CancellationToken cancellationToken,
        Action? onRelationBatch = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(schema);
        cancellationToken.ThrowIfCancellationRequested();
        var fullPath = Locate(path);
        var lease = File.OpenHandle($"{fullPath}.lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        DatabaseProtection? protection = null;
        try
        {
            var identity = new StrongBox<Guid>(Guid.NewGuid());
            DatabaseSnapshot snapshot;
            if (!File.Exists(fullPath))
            {
                snapshot = schema.CreateSnapshot();
                protection = provider is null ? null : await DatabaseProtection.CreateAsync(provider, cancellationToken).ConfigureAwait(false);
            }
            else if (provider is null)
            {
                snapshot = await RecoverAsync(fullPath, schema, identity, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                (var document, protection) = await DatabaseProtection.ReadAsync(fullPath, provider, cancellationToken).ConfigureAwait(false);
                using (document)
                {
                    snapshot = schema.Read(document.RootElement, cancellationToken);
                }
            }

            var pending = new PendingSegments();
            var recovered = await JournalFiles.RecoverAsync(fullPath, schema, snapshot, protection, pending, cancellationToken).ConfigureAwait(false);
            var restored = await SqlRelations.RestoreAsync(recovered, cancellationToken, onRelationBatch).ConfigureAwait(false);
            LeftoverFiles.Remove(fullPath, recovered.Version != 0, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return new(fullPath, lease, schema, restored, storage with { Protection = protection, Pending = pending }, identity.Value);
        }
        catch
        {
            protection?.Dispose();
            lease.Dispose();
            throw;
        }
    }

    /// <summary>Reserves checkpoint publication for a rotation step.</summary>
    /// <param name="token">Cancels waiting.</param>
    /// <returns>The protection of this open database.</returns>
    /// <exception cref="InvalidOperationException">The database is not encrypted.</exception>
    private async ValueTask<DatabaseProtection> EnterRotationAsync(CancellationToken token)
    {
        var protection = _protection ?? throw new InvalidOperationException("The database is not encrypted.");
        await EnterPublicationAsync(token).ConfigureAwait(false);
        return protection;
    }

    /// <summary>Reserves checkpoint publication and rejects a closed or indeterminate handle.</summary>
    /// <param name="token">Cancels waiting.</param>
    /// <returns>Completion once the caller owns publication.</returns>
    private async ValueTask EnterPublicationAsync(CancellationToken token)
    {
        _ = await _checkpointPublication.Reader.ReadAsync(token).ConfigureAwait(false);
        try
        {
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_closed, this);
                ThrowIfIndeterminate();
            }
        }
        catch
        {
            _ = _checkpointPublication.Writer.TryWrite(0);
            throw;
        }
    }

    /// <summary>Publishes a complete encrypted checkpoint. Capture, staging and publication exclude rotations.</summary>
    /// <param name="protection">Open protection.</param>
    /// <param name="layout">Plaintext format.</param>
    /// <param name="token">Cancels before publication.</param>
    /// <returns>Completion of publication and cleanup.</returns>
    private async ValueTask CheckpointProtectedAsync(DatabaseProtection protection, CheckpointLayout layout, CancellationToken token)
    {
        await EnterPublicationAsync(token).ConfigureAwait(false);
        try
        {
            await PublishContentAsync(protection, protection.Keys, layout, token).ConfigureAwait(false);
        }
        finally
        {
            _ = _checkpointPublication.Writer.TryWrite(0);
        }
    }

    /// <summary>Installs keys in memory while the database has no file.</summary>
    /// <param name="protection">Open protection.</param>
    /// <param name="keys">Prepared keys.</param>
    /// <returns>Whether no file had to be written.</returns>
    /// <remarks>A first commit that was staged with the previous keys notices the change and is staged again.</remarks>
    private bool InstallWithoutFile(DatabaseProtection protection, ProtectedKeys keys)
    {
        lock (_gate)
        {
            if (_current.Version != 0)
            {
                return false;
            }

            protection.Install(keys);
            return true;
        }
    }

    /// <summary>Atomically replaces the published checkpoint by a copy with a new envelope.</summary>
    /// <param name="protection">Open protection.</param>
    /// <param name="keys">Prepared keys.</param>
    /// <param name="token">Cancels before publication.</param>
    /// <returns>Completion of the durable replacement.</returns>
    private async ValueTask PublishEnvelopeAsync(DatabaseProtection protection, ProtectedKeys keys, CancellationToken token)
    {
        if (InstallWithoutFile(protection, keys))
        {
            return;
        }

        var temporary = $"{_path}.{Guid.NewGuid():N}.tmp";
        Exception? failure = null;
        try
        {
            await protection.StageEnvelopeAsync(_path, temporary, keys, _writeBlock, token).ConfigureAwait(false);
            ReplaceCheckpoint(temporary, $"key envelope revision {keys.Revision}", protection, keys, token);
        }
        catch (Exception error)
        {
            failure = error;
            throw;
        }
        finally
        {
            FileReplacement.DeleteStaged(temporary, failure);
        }
    }

    /// <summary>Writes the current commit as a new encrypted generation and prunes the covered journal.</summary>
    /// <param name="protection">Open protection.</param>
    /// <param name="keys">Keys for the new file.</param>
    /// <param name="layout">Plaintext format.</param>
    /// <param name="token">Cancels before publication.</param>
    /// <returns>Completion of publication and cleanup.</returns>
    private async ValueTask PublishContentAsync(DatabaseProtection protection, ProtectedKeys keys, CheckpointLayout layout, CancellationToken token)
    {
        if (InstallWithoutFile(protection, keys))
        {
            return;
        }

        var snapshot = Current;
        var temporary = $"{_path}.{Guid.NewGuid():N}.tmp";
        Exception? failure = null;
        try
        {
            var segments = await JournalRecoveryWork.DiscoverAsync(_path, token).ConfigureAwait(false);
            var payload = await SerializeAsync(snapshot, null, token).ConfigureAwait(false);
            var image = await CheckpointImage.CreateAsync(payload, layout, snapshot, protection.Identity, token).ConfigureAwait(false);
            _ = await protection.StageAsync(temporary, new(ProtectedRole.Checkpoint, image, null, layout, keys), _writeBlock, token).ConfigureAwait(false);
            ReplaceCheckpoint(temporary, $"checkpoint version {snapshot.Version}", protection, keys, token);
            protection.Advance(layout);
            _pending.Cover(snapshot.Version);
            await PruneCheckpointAsync(segments, snapshot.Version).ConfigureAwait(false);
            snapshot.RandomState.ActiveLog?.Completed(new(), StorageComponent, "checkpoint");
        }
        catch (Exception error)
        {
            failure = error;
            throw;
        }
        finally
        {
            FileReplacement.DeleteStaged(temporary, failure);
        }
    }

    /// <summary>Publishes a staged encrypted file and its keys as one step for concurrent commits.</summary>
    /// <param name="temporary">Complete staged file.</param>
    /// <param name="operation">Published operation, for diagnostics.</param>
    /// <param name="protection">Open protection.</param>
    /// <param name="keys">Keys in the staged envelope.</param>
    /// <param name="token">Cancels before the rename.</param>
    private void ReplaceCheckpoint(string temporary, string operation, DatabaseProtection protection, ProtectedKeys keys, CancellationToken token)
    {
        _barrier.SyncFile(temporary);
        lock (_gate)
        {
            ThrowIfIndeterminate();
            token.ThrowIfCancellationRequested();
            FileReplacement.Move(temporary, _path, overwrite: true, token);
            Confirm(Path.GetDirectoryName(_path)!, operation);
            protection.Install(keys);
        }
    }
}
