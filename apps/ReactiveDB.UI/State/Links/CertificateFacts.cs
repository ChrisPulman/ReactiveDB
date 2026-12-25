// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography.X509Certificates;
using ReactiveDB.UI.Data.Links;

namespace ReactiveDB.UI.State.Links;

/// <summary>What the owner needs to know about a certificate, without the certificate itself.</summary>
/// <param name="Name">Name of the subject.</param>
/// <param name="Expires">End of the validity in local time.</param>
/// <param name="Fingerprint">SHA-256 fingerprint.</param>
/// <param name="HasKey">Whether the private key is on this computer.</param>
internal sealed record CertificateFacts(string Name, DateTimeOffset Expires, string Fingerprint, bool HasKey)
{
    /// <summary>Reads a certificate and closes it.</summary>
    /// <param name="certificate">Owned certificate, or null.</param>
    /// <returns>Its facts, or null.</returns>
    internal static CertificateFacts? Of(X509Certificate2? certificate)
    {
        using (certificate)
        {
            return certificate is null
                ? null
                : new(certificate.GetNameInfo(X509NameType.SimpleName, false), certificate.NotAfter, LinkFingerprint.Of(certificate), certificate.HasPrivateKey);
        }
    }

    /// <summary>Describes the validity.</summary>
    /// <param name="expires">End of the validity.</param>
    /// <param name="now">Present time.</param>
    /// <returns>Plain text.</returns>
    internal static string Validity(DateTimeOffset expires, DateTimeOffset now)
    {
        if (expires <= now)
        {
            return "Expired";
        }

        return NeedsAttention(expires, now) ? $"Expires in {StatusText.Count((long)Math.Ceiling((expires - now).TotalDays), "day")}" : "Valid";
    }

    /// <summary>Reports whether a certificate has expired or ends soon.</summary>
    /// <param name="expires">End of the validity.</param>
    /// <param name="now">Present time.</param>
    /// <returns>Whether the user should replace it.</returns>
    internal static bool NeedsAttention(DateTimeOffset expires, DateTimeOffset now) => (expires - now).TotalDays < LinkCertificates.WarningDays;
}
