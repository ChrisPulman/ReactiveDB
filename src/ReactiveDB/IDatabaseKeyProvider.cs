// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Supplies wrapping keys for encrypted database files. Implement it over the host's key store.</summary>
/// <remarks>
/// ReactiveDB asks for keys by identifier only. The identifier is stored in clear text in the file, so it must not be secret.
/// Calls can come from any thread. ReactiveDB never keeps a wrapping key after the call that needed it.
/// </remarks>
public interface IDatabaseKeyProvider
{
    /// <summary>Gets the identifier of the key that protects new files, backups and rotated files.</summary>
    /// <remarks>Between 1 and 256 UTF-8 bytes.</remarks>
    string CurrentKeyId { get; }

    /// <summary>Copies one 256-bit wrapping key into a buffer that ReactiveDB owns and clears.</summary>
    /// <param name="keyId">Identifier of the requested key.</param>
    /// <param name="destination">Exactly 32 bytes.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>Whether the key is available and all 32 bytes were written.</returns>
    ValueTask<bool> CopyKeyAsync(string keyId, Memory<byte> destination, CancellationToken cancellationToken);
}
