// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography.X509Certificates;

namespace ReactiveDB.UI.Data.Links;

/// <summary>Everything that somebody needs to use a shared database. It is sent as one encrypted file.</summary>
/// <param name="Name">Name of the database.</param>
/// <param name="Client">Name of the invited person or computer.</param>
/// <param name="Hosts">Host names and network addresses of the server.</param>
/// <param name="Port">TCP port.</param>
/// <param name="ServerName">Name in the certificate of the server.</param>
/// <param name="Fingerprint">Fingerprint of the server at the time of the invitation.</param>
/// <param name="Authority">Certificate of the authority that signed both identities, or empty for the authorities that this computer trusts.</param>
/// <param name="Key">Client certificate with its private key.</param>
/// <param name="Expires">End of the client certificate.</param>
internal sealed record LinkInvitation(string Name, string Client, IReadOnlyList<string> Hosts, int Port, string ServerName, string Fingerprint, byte[] Authority, byte[] Key, DateTimeOffset Expires)
{
    /// <summary>Gets a value indicating whether an online service is asked if the certificate of the server was revoked.</summary>
    public bool CheckRevocation { get; init; }

    /// <summary>Gets where the database can be reached.</summary>
    internal LinkTarget Target => new(Name, Hosts, Port, ServerName, CheckRevocation);

    /// <summary>Creates the identity of the client.</summary>
    /// <returns>The identity.</returns>
    internal LinkIdentity Identity()
    {
        var certificate = LinkKeyFile.Read(Key, string.Empty);
        try
        {
            return new(certificate, Authority.Length == 0 ? null : [X509CertificateLoader.LoadCertificate(Authority)]);
        }
        catch
        {
            certificate.Dispose();
            throw;
        }
    }
}
