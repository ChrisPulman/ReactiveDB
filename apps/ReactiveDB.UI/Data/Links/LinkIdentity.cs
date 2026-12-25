// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography.X509Certificates;

namespace ReactiveDB.UI.Data.Links;

/// <summary>What a client needs to prove who it is and to recognize the server.</summary>
/// <param name="Certificate">Client certificate with its private key.</param>
/// <param name="Authorities">Authorities that vouch for the server, or null for those that this computer trusts.</param>
internal sealed record LinkIdentity(X509Certificate2 Certificate, X509Certificate2Collection? Authorities) : IDisposable
{
    /// <inheritdoc/>
    public void Dispose()
    {
        Certificate.Dispose();
        foreach (var authority in Authorities ?? [])
        {
            authority.Dispose();
        }
    }

    /// <summary>Loads the files chosen in a form.</summary>
    /// <param name="details">Paths and password.</param>
    /// <returns>The identity.</returns>
    internal static LinkIdentity Load(LinkDetails details)
    {
        var certificate = LinkKeyFile.Open(Existing(details.Certificate), details.Password);
        try
        {
            return new(certificate, details.Authority.Length == 0 ? null : [LinkKeyFile.OpenPublic(Existing(details.Authority), "the certificate of the authority")]);
        }
        catch
        {
            certificate.Dispose();
            throw;
        }
    }

    /// <summary>Checks that a file exists, because the message of the system does not say what it was for.</summary>
    /// <param name="path">Path.</param>
    /// <returns>The same path.</returns>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    private static string Existing(string path) => File.Exists(path) ? path : throw new FileNotFoundException($"The certificate '{path}' does not exist.", path);
}
