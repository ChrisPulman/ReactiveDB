// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Data keys of one envelope and its encoded bytes.</summary>
/// <param name="KeyId">Identifier of the wrapping key.</param>
/// <param name="Revision">Envelope revision.</param>
/// <param name="Keys">Active data key, optionally followed by the key that a rotation is replacing.</param>
/// <param name="Envelope">Encoded envelope.</param>
internal sealed record ProtectedKeys(string KeyId, long Revision, ProtectedKey[] Keys, byte[] Envelope)
{
    /// <summary>Gets the key for new files.</summary>
    internal ProtectedKey Active => Keys[0];

    /// <summary>Finds the key of an existing file.</summary>
    /// <param name="id">Data key identity.</param>
    /// <returns>The key.</returns>
    /// <exception cref="InvalidDataException">The envelope has no such key.</exception>
    internal ProtectedKey Find(Guid id) =>
        Array.Find(Keys, key => key.Id == id) ?? throw new InvalidDataException("The encrypted file belongs to a data key that this database does not have.");

    /// <summary>Clears the keys that another set does not use.</summary>
    /// <param name="retained">Keys that stay in use, or null to clear all.</param>
    internal void EraseExcept(ProtectedKeys? retained)
    {
        foreach (var key in Keys)
        {
            if (retained is null || !retained.Keys.Contains(key))
            {
                key.Erase();
            }
        }
    }
}
