// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Links;

/// <summary>Somebody who can use a shared database, recognized by a certificate.</summary>
/// <param name="Name">Name of the person or computer.</param>
/// <param name="Fingerprint">SHA-256 fingerprint of the certificate as 64 uppercase hexadecimal digits.</param>
/// <param name="Added">Time of the invitation.</param>
/// <param name="Expires">End of the certificate.</param>
internal sealed record SharedClient(string Name, string Fingerprint, DateTimeOffset Added, DateTimeOffset Expires)
{
    /// <summary>Gets the names of the operations that this client can run, or null for everything that is shared now or later.</summary>
    public IReadOnlyList<string>? Allowed { get; init; }

    /// <summary>Gets the fingerprint of the authority that signed the certificate, or null when it is not known.</summary>
    public string? Authority { get; init; }

    /// <summary>Gets a value indicating whether the access was withdrawn.</summary>
    public bool IsRevoked { get; init; }

    /// <summary>Reports whether the client can run an operation.</summary>
    /// <param name="operation">Operation name.</param>
    /// <returns>Whether it is allowed.</returns>
    internal bool CanRun(string operation)
    {
        if (IsRevoked || Allowed is not { } allowed)
        {
            return !IsRevoked;
        }

        foreach (var name in allowed)
        {
            if (name == operation)
            {
                return true;
            }
        }

        return false;
    }
}
