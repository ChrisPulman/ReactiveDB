// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveDB;

/// <summary>Holds wrapping keys in memory for encrypted database files.</summary>
/// <remarks>The ring copies every key and clears its copies on disposal. The caller clears its own buffers.</remarks>
[System.Diagnostics.DebuggerDisplay("CurrentKeyId = {CurrentKeyId}")]
public sealed class DatabaseKeyRing : IDatabaseKeyProvider, IDisposable
{
    /// <summary>Serializes lookups and changes.</summary>
    private readonly Lock _gate = new();

    /// <summary>Owned key copies by identifier.</summary>
    private readonly Dictionary<string, byte[]> _keys = [];

    /// <summary>Identifier of the key for new envelopes.</summary>
    private string _current;

    /// <summary>Whether the keys have been cleared.</summary>
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="DatabaseKeyRing"/> class.</summary>
    /// <param name="keyId">Identifier of the first and current key.</param>
    /// <param name="key">The 32 key bytes.</param>
    /// <exception cref="ArgumentException">The identifier or the key length is invalid.</exception>
    public DatabaseKeyRing(string keyId, ReadOnlySpan<byte> key)
    {
        Store(keyId, key);
        _current = keyId;
    }

    /// <summary>Gets the required length of a wrapping key in bytes.</summary>
    public static int KeySize => ProtectedKey.Size;

    /// <inheritdoc/>
    public string CurrentKeyId => Volatile.Read(ref _current);

    /// <summary>Adds a key and makes it the current one. Earlier keys stay available for older files.</summary>
    /// <param name="keyId">New identifier.</param>
    /// <param name="key">The 32 key bytes.</param>
    /// <exception cref="ArgumentException">The identifier is invalid or already present, or the key length is invalid.</exception>
    /// <exception cref="ObjectDisposedException">The ring has been disposed.</exception>
    public void Rotate(string keyId, ReadOnlySpan<byte> key)
    {
        Store(keyId, key);
        Volatile.Write(ref _current, keyId);
    }

    /// <summary>Clears and removes a key that no file or backup needs.</summary>
    /// <param name="keyId">Identifier of an earlier key.</param>
    /// <returns>Whether the key was present.</returns>
    /// <exception cref="ArgumentException">The key is the current one.</exception>
    public bool Remove(string keyId)
    {
        ArgumentNullException.ThrowIfNull(keyId);
        lock (_gate)
        {
            if (string.Equals(keyId, _current, StringComparison.Ordinal))
            {
                throw new ArgumentException("The current key cannot be removed.", nameof(keyId));
            }

            if (!_keys.Remove(keyId, out var key))
            {
                return false;
            }

            CryptographicOperations.ZeroMemory(key);
            return true;
        }
    }

    /// <inheritdoc/>
    public ValueTask<bool> CopyKeyAsync(string keyId, Memory<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(keyId);
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return ValueTask.FromResult(_keys.TryGetValue(keyId, out var key) && key.AsSpan().TryCopyTo(destination.Span));
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            foreach (var key in _keys.Values)
            {
                CryptographicOperations.ZeroMemory(key);
            }

            _keys.Clear();
        }
    }

    /// <summary>Copies a validated key into the ring.</summary>
    /// <param name="keyId">New identifier.</param>
    /// <param name="key">Key bytes.</param>
    /// <exception cref="ArgumentException">The identifier or the key length is invalid.</exception>
    private void Store(string keyId, ReadOnlySpan<byte> key)
    {
        _ = ProtectedEnvelope.EncodeKeyId(keyId);
        if (key.Length != KeySize)
        {
            throw new ArgumentException("A wrapping key must have exactly 32 bytes.", nameof(key));
        }

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_keys.ContainsKey(keyId))
            {
                throw new ArgumentException("The key identifier is already present.", nameof(keyId));
            }

            var copy = GC.AllocateUninitializedArray<byte>(KeySize, pinned: true);
            key.CopyTo(copy);
            _keys.Add(keyId, copy);
        }
    }
}
