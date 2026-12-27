// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveDB.Tests;

/// <summary>Reads the clear-text framing of encrypted files and detects repeated nonces.</summary>
internal sealed class EncryptedNonceAudit
{
    /// <summary>Ciphertext digest of each key and nonce pair.</summary>
    private readonly Dictionary<(string Domain, string Nonce), byte[]> _used = [];

    /// <summary>Distinct file keys. Each one is derived from all authenticated head fields, including the random salt.</summary>
    private readonly HashSet<string> _domains = [];

    /// <summary>Gets the number of distinct file keys.</summary>
    internal int FileKeys => _domains.Count;

    /// <summary>Gets the number of distinct key and nonce pairs.</summary>
    internal int Pairs => _used.Count;

    /// <summary>Gets a value indicating whether a key and nonce pair protected two different contents.</summary>
    internal bool Reused { get; private set; }

    /// <summary>Records all pages of one encrypted file. A verbatim copy repeats the ciphertext and is not a second encryption.</summary>
    /// <param name="path">Checkpoint, backup or journal segment.</param>
    internal void Add(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var offset = bytes.AsSpan(0, sizeof(long)).SequenceEqual("RDBRXWAL"u8) ? ProtectedHead.JournalSize : CheckpointPageFile.PageSize;
        var domain = Convert.ToHexString(bytes, 0, ProtectedHead.FieldsSize);
        _ = _domains.Add(domain);
        while (offset < bytes.Length)
        {
            var page = bytes.AsSpan(offset, Math.Min(CheckpointPageFile.PageSize, bytes.Length - offset));
            var pair = (domain, Convert.ToHexString(page[..ProtectedCipher.NonceSize]));
            var digest = SHA256.HashData(page);
            Reused |= !_used.TryAdd(pair, digest) && !CryptographicOperations.FixedTimeEquals(_used[pair], digest);
            offset += page.Length;
        }
    }

    /// <summary>Records every checkpoint and segment below a directory.</summary>
    /// <param name="fixture">Fixture whose files are inspected.</param>
    internal void AddAll(EncryptedFixture fixture)
    {
        foreach (var path in fixture.Files())
        {
            Add(path);
        }
    }
}
