// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;

namespace ReactiveDB.Verification;

/// <summary>Verifies the detached CMS signature over the exact bytes of the application manifest.</summary>
internal static class UiManifestSignature
{
    /// <summary>The CMS timestamp attribute, <c>id-aa-signatureTimeStampToken</c>.</summary>
    internal const string TimestampAttribute = "1.2.840.113549.1.9.16.2.14";

    /// <summary>The certificate purpose for code signing.</summary>
    internal const string CodeSigning = "1.3.6.1.5.5.7.3.3";

    /// <summary>The certificate purpose for timestamps.</summary>
    internal const string TimeStamping = "1.3.6.1.5.5.7.3.8";

    /// <summary>The content type for plain bytes.</summary>
    private const string Data = "1.2.840.113549.1.7.1";

    /// <summary>The SHA-256 algorithm.</summary>
    private const string Sha256 = "2.16.840.1.101.3.4.2.1";

    /// <summary>Verifies the signature, the signer, its chain and the timestamp.</summary>
    /// <param name="manifest">The manifest bytes.</param>
    /// <param name="signature">The DER signature.</param>
    /// <param name="pin">The SHA-256 fingerprint of the signing certificate.</param>
    /// <param name="codeRoots">Trusted roots for code signing.</param>
    /// <param name="timestampRoots">Trusted roots for timestamps.</param>
    /// <returns>The signer and the time for the evidence.</returns>
    /// <exception cref="CryptographicException">Any part of the signature is not as required.</exception>
    internal static string Verify(byte[] manifest, byte[] signature, string pin, X509Certificate2Collection codeRoots, X509Certificate2Collection timestampRoots)
    {
        var (cms, signer) = Decode(manifest, signature);
        cms.CheckSignature(verifySignatureOnly: true);
        var certificate = signer.Certificate ?? throw new CryptographicException("The manifest signature has no signing certificate.");
        if (!CryptographicOperations.FixedTimeEquals(certificate.GetCertHash(HashAlgorithmName.SHA256), Convert.FromHexString(pin)))
        {
            throw new CryptographicException("The manifest was signed with an unexpected certificate.");
        }

        var token = ReadTimestamp(signer);
        if (!token.VerifySignatureForSignerInfo(signer, out var authority, cms.Certificates) || token.TokenInfo.HashAlgorithmId.Value != Sha256)
        {
            throw new CryptographicException("The timestamp does not belong to the manifest signature.");
        }

        // A signature stays valid after its certificate expired because the timestamp proves when it was made.
        var time = token.TokenInfo.Timestamp;
        VerifyChain(certificate, cms.Certificates, codeRoots, CodeSigning, time);
        VerifyChain(authority, token.AsSignedCms().Certificates, timestampRoots, TimeStamping, time);
        return $"{certificate.Subject}; SHA-256 {pin}; timestamp {time.UtcDateTime:O} by {authority.Subject}";
    }

    /// <summary>Decodes a detached signature and returns its only signer.</summary>
    /// <param name="manifest">The signed bytes.</param>
    /// <param name="signature">The DER signature.</param>
    /// <returns>The message and the signer.</returns>
    /// <exception cref="CryptographicException">The structure is not a detached SHA-256 signature by one signer.</exception>
    internal static (SignedCms Message, SignerInfo Signer) Decode(byte[] manifest, byte[] signature)
    {
        try
        {
            _ = AsnDecoder.ReadEncodedValue(signature, AsnEncodingRules.DER, out _, out _, out var consumed);
            if (consumed != signature.Length)
            {
                throw new CryptographicException("Data follows the manifest signature.");
            }
        }
        catch (AsnContentException error)
        {
            throw new CryptographicException("The manifest signature is not DER.", error);
        }

        var cms = new SignedCms(new ContentInfo(manifest), detached: true);
        cms.Decode(signature);
        return cms.Detached && cms.ContentInfo.ContentType.Value == Data && cms.SignerInfos.Count == 1 && cms.SignerInfos[0].DigestAlgorithm.Value == Sha256
            ? (cms, cms.SignerInfos[0])
            : throw new CryptographicException("Expected a detached SHA-256 signature by one signer.");
    }

    /// <summary>Reads the only RFC 3161 timestamp.</summary>
    /// <param name="signer">The signer.</param>
    /// <param name="attributeId">The attribute with the timestamp, which is another one in Windows programs and installers.</param>
    /// <returns>The timestamp.</returns>
    /// <exception cref="CryptographicException">The timestamp is missing, duplicated or damaged.</exception>
    internal static Rfc3161TimestampToken ReadTimestamp(SignerInfo signer, string attributeId = TimestampAttribute)
    {
        Rfc3161TimestampToken? found = null;
        foreach (var attribute in signer.UnsignedAttributes)
        {
            if (attribute.Oid.Value != attributeId)
            {
                continue;
            }

            if (found is not null || attribute.Values.Count != 1
                || !Rfc3161TimestampToken.TryDecode(attribute.Values[0].RawData, out found, out var length)
                || length != attribute.Values[0].RawData.Length)
            {
                throw new CryptographicException("The signature has an invalid timestamp.");
            }
        }

        return found ?? throw new CryptographicException("The signature has no timestamp.");
    }

    /// <summary>Requires a chain to a trusted root for one purpose, using only the certificates in the message.</summary>
    /// <param name="certificate">The end certificate.</param>
    /// <param name="included">The certificates in the message.</param>
    /// <param name="roots">The trusted roots.</param>
    /// <param name="purpose">The required extended key usage.</param>
    /// <param name="time">The time of the signature.</param>
    /// <exception cref="CryptographicException">The chain is incomplete or not trusted.</exception>
    internal static void VerifyChain(X509Certificate2 certificate, X509Certificate2Collection included, X509Certificate2Collection roots, string purpose, DateTimeOffset time)
    {
        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.AddRange(roots);
        chain.ChainPolicy.ExtraStore.AddRange(included);
        chain.ChainPolicy.DisableCertificateDownloads = true;
        _ = chain.ChainPolicy.ApplicationPolicy.Add(new(purpose));
        chain.ChainPolicy.VerificationTime = time.LocalDateTime;
        _ = chain.Build(certificate);

        // A revoked certificate fails. An issuer that does not answer must not stop a release, because the signer is pinned.
        const X509ChainStatusFlags Unanswered = X509ChainStatusFlags.RevocationStatusUnknown | X509ChainStatusFlags.OfflineRevocation;
        foreach (var status in chain.ChainStatus)
        {
            if ((status.Status & ~Unanswered) != X509ChainStatusFlags.NoError)
            {
                throw new CryptographicException($"The certificate chain of {certificate.Subject} is not valid: {status.Status}.");
            }
        }

        // Windows can add intermediates that it knows, but other systems need them in the message.
        for (var index = 1; index < chain.ChainElements.Count - 1; index++)
        {
            var issuer = chain.ChainElements[index].Certificate;
            if (!included.Contains(issuer))
            {
                throw new CryptographicException($"The message lacks the certificate of {issuer.Subject}.");
            }
        }
    }
}
