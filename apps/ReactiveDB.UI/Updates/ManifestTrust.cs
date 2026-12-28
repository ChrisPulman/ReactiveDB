// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;

namespace ReactiveDB.UI.Updates;

/// <summary>Authenticates release metadata before any archive is accepted.</summary>
internal static class ManifestTrust
{
    /// <summary>Publisher identity authenticated by the existing release certificate.</summary>
    private const string Publisher = "CN=Open Source Developer Christopher Mark Pulman, O=Open Source Developer, L=Reading, S=Berkshire, C=GB";

    /// <summary>SHA-256 of the expected Certum issuing authority certificate.</summary>
    private const string Authority = "5AC82CBE9F28351E85D5262293BCFC8BACABEAD1294F248C1DF17F81CE5AC3CE";

    /// <summary>Code signing extended key usage.</summary>
    private const string CodeSigning = "1.3.6.1.5.5.7.3.3";

    /// <summary>Timestamp signing extended key usage.</summary>
    private const string TimeStamping = "1.3.6.1.5.5.7.3.8";

    /// <summary>RFC 3161 signature timestamp attribute.</summary>
    private const string TimestampAttribute = "1.2.840.113549.1.9.16.2.14";

    /// <summary>SHA-256 digest identifier.</summary>
    private const string Sha256 = "2.16.840.1.101.3.4.2.1";

    /// <summary>CMS SignedData content identifier.</summary>
    private const string SignedData = "1.2.840.113549.1.7.2";

    /// <summary>CMS ordinary data content identifier.</summary>
    private const string Data = "1.2.840.113549.1.7.1";

    /// <summary>Maximum supported ASN.1 nesting depth.</summary>
    private const int MaximumDepth = 32;

    /// <summary>Maximum time spent retrieving certificate revocation information.</summary>
    private const int RetrievalSeconds = 15;

    /// <summary>Stable name formatting used for both configured and certificate subjects.</summary>
    private const X500DistinguishedNameFlags NameFormat = X500DistinguishedNameFlags.Reversed | X500DistinguishedNameFlags.UseCommas;

    /// <summary>Verifies the detached SHA-256 CMS and its trusted RFC 3161 timestamp.</summary>
    /// <param name="manifest">Exact manifest bytes.</param>
    /// <param name="signature">Detached CMS DER.</param>
    /// <exception cref="CryptographicException">The signature or its trust evidence is invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Verify(byte[] manifest, byte[] signature) =>
        Verify(manifest, signature, Publisher, Authority, null, TimeProvider.System.GetUtcNow());

    /// <summary>Runs the same validation with an isolated trust store for offline tests.</summary>
    /// <param name="manifest">Exact manifest bytes.</param>
    /// <param name="signature">Detached CMS DER.</param>
    /// <param name="publisher">Expected complete publisher identity.</param>
    /// <param name="authority">Expected issuing authority SHA-256.</param>
    /// <param name="roots">Optional isolated trust roots.</param>
    /// <param name="now">Current time.</param>
    /// <exception cref="CryptographicException">The signature or its trust evidence is invalid.</exception>
    internal static void Verify(byte[] manifest, byte[] signature, string publisher, string authority, X509Certificate2Collection? roots, DateTimeOffset now)
    {
        RequireDetached(signature);
        var cms = new SignedCms(new ContentInfo(manifest), detached: true);
        cms.Decode(signature);
        if (cms.SignerInfos.Count != 1)
        {
            throw new CryptographicException("A release requires exactly one detached signer.");
        }

        var signer = cms.SignerInfos[0];
        var certificate = signer.Certificate ?? throw new CryptographicException("Missing publisher certificate.");
        var expectedName = new X500DistinguishedName(publisher);
        if (signer.DigestAlgorithm.Value != Sha256 || !string.Equals(certificate.SubjectName.Decode(NameFormat), expectedName.Decode(NameFormat), StringComparison.Ordinal))
        {
            throw new CryptographicException("Unexpected release publisher or digest.");
        }

        RequireUsage(certificate, CodeSigning);
        signer.CheckSignature(verifySignatureOnly: true);
        var timestamp = Timestamp(signer, cms.Certificates, roots, now);
        using var chain = BuildChain(certificate, cms.Certificates, roots, timestamp, CodeSigning);
        var expectedAuthority = Convert.FromHexString(authority);
        for (var index = 1; index < chain.ChainElements.Count; index++)
        {
            if (CryptographicOperations.FixedTimeEquals(chain.ChainElements[index].Certificate.GetCertHash(HashAlgorithmName.SHA256), expectedAuthority))
            {
                return;
            }
        }

        throw new CryptographicException("The publisher does not chain to the expected signing authority.");
    }

    /// <summary>Reports chain failures without treating missing revocation evidence as permission to install.</summary>
    /// <param name="status">Combined chain validation failures at the signing time.</param>
    /// <returns>A failure with a useful retry instruction only for unavailable revocation evidence.</returns>
    internal static CryptographicException ChainFailure(X509ChainStatusFlags status)
    {
        if ((status & X509ChainStatusFlags.Revoked) != 0)
        {
            return new("The signing certificate chain was revoked at the authenticated signing time.");
        }

        return status != X509ChainStatusFlags.NoError && (status & ~(X509ChainStatusFlags.OfflineRevocation | X509ChainStatusFlags.RevocationStatusUnknown)) == 0
            ? new("Certificate revocation information is unavailable. Check your network connection and retry the update later.")
            : new("Untrusted signing certificate chain.");
    }

    /// <summary>Reads the encoded CMS envelope independently of SignedCms constructor settings.</summary>
    /// <param name="signature">Detached DER SignedData envelope.</param>
    /// <exception cref="CryptographicException">The envelope is malformed, attached or has trailing data.</exception>
    private static void RequireDetached(byte[] signature)
    {
        try
        {
            var reader = new AsnReader(signature, AsnEncodingRules.DER);
            var content = reader.ReadSequence();
            reader.ThrowIfNotEmpty();
            if (content.ReadObjectIdentifier() != SignedData)
            {
                throw new CryptographicException("Expected a CMS SignedData envelope.");
            }

            var wrapper = content.ReadSequence(new(TagClass.ContextSpecific, 0, isConstructed: true));
            content.ThrowIfNotEmpty();
            var signed = wrapper.ReadSequence();
            wrapper.ThrowIfNotEmpty();
            _ = signed.ReadInteger();
            _ = signed.ReadSetOf();
            var encapsulated = signed.ReadSequence();
            if (encapsulated.ReadObjectIdentifier() != Data || encapsulated.HasData)
            {
                throw new CryptographicException("The release signature must have detached data content.");
            }

            // Check every remaining DER length, including certificates and signer attributes.
            while (signed.HasData)
            {
                ValidateDer(signed, 0);
            }
        }
        catch (AsnContentException exception)
        {
            throw new CryptographicException("Invalid DER release signature.", exception);
        }
    }

    /// <summary>Validates nested DER lengths instead of accepting BER indefinite encodings.</summary>
    /// <param name="reader">Reader positioned at a DER value.</param>
    /// <param name="depth">Current nesting depth.</param>
    /// <exception cref="CryptographicException">The signature exceeds the supported nesting depth.</exception>
    private static void ValidateDer(AsnReader reader, int depth)
    {
        if (depth > MaximumDepth)
        {
            throw new CryptographicException("Excessive release signature nesting.");
        }

        var tag = reader.PeekTag();
        if (!tag.IsConstructed)
        {
            _ = reader.ReadEncodedValue();
            return;
        }

        var encoded = reader.ReadEncodedValue();
        _ = AsnDecoder.ReadEncodedValue(encoded.Span, AsnEncodingRules.DER, out var offset, out var length, out _);
        var nested = new AsnReader(encoded.Slice(offset, length), AsnEncodingRules.DER);
        while (nested.HasData)
        {
            ValidateDer(nested, depth + 1);
        }
    }

    /// <summary>Authenticates the timestamp token and its binding to the publisher signature.</summary>
    /// <param name="signer">Publisher signer information.</param>
    /// <param name="certificates">Additional certificates carried by the publisher signature.</param>
    /// <param name="roots">Optional isolated trust roots.</param>
    /// <param name="now">Current time.</param>
    /// <returns>The authenticated signing time.</returns>
    /// <exception cref="CryptographicException">The timestamp is absent, invalid or untrusted.</exception>
    private static DateTimeOffset Timestamp(SignerInfo signer, X509Certificate2Collection certificates, X509Certificate2Collection? roots, DateTimeOffset now)
    {
        var bytes = TimestampBytes(signer);
        if (!Rfc3161TimestampToken.TryDecode(bytes, out var token, out var consumed) || consumed != bytes.Length || token.TokenInfo.HashAlgorithmId.Value != Sha256
            || !token.VerifySignatureForSignerInfo(signer, out var tsa, certificates) || tsa is null)
        {
            throw new CryptographicException("Invalid release timestamp.");
        }

        var time = token.TokenInfo.Timestamp;
        if (time > now)
        {
            throw new CryptographicException("Release timestamp is in the future.");
        }

        RequireUsage(tsa, TimeStamping);
        using var chain = BuildChain(tsa, token.AsSignedCms().Certificates, roots, time, TimeStamping);
        return time;
    }

    /// <summary>Finds the unique timestamp attribute.</summary>
    /// <param name="signer">Release signer.</param>
    /// <returns>Encoded timestamp.</returns>
    /// <exception cref="CryptographicException">Timestamp is absent or ambiguous.</exception>
    private static byte[] TimestampBytes(SignerInfo signer)
    {
        CryptographicAttributeObject? timestamp = null;
        foreach (var attribute in signer.UnsignedAttributes)
        {
            if (attribute.Oid.Value != TimestampAttribute)
            {
                continue;
            }

            if (timestamp is not null || attribute.Values.Count != 1)
            {
                throw new CryptographicException("A release requires exactly one trusted timestamp.");
            }

            timestamp = attribute;
        }

        return timestamp?.Values[0].RawData ?? throw new CryptographicException("Missing release timestamp.");
    }

    /// <summary>Requires an explicit signing purpose and digital signature key usage.</summary>
    /// <param name="certificate">Leaf certificate.</param>
    /// <param name="usage">Required extended key usage.</param>
    /// <exception cref="CryptographicException">Certificate usage is absent or unsuitable.</exception>
    private static void RequireUsage(X509Certificate2 certificate, string usage)
    {
        var purpose = false;
        var digitalSignature = false;
        var ekuCount = 0;
        var keyCount = 0;
        foreach (var extension in certificate.Extensions)
        {
            if (extension is X509EnhancedKeyUsageExtension eku)
            {
                ekuCount++;
                foreach (var oid in eku.EnhancedKeyUsages)
                {
                    purpose |= oid.Value == usage;
                }
            }
            else if (extension is X509KeyUsageExtension key)
            {
                keyCount++;
                digitalSignature = (key.KeyUsages & X509KeyUsageFlags.DigitalSignature) != 0;
            }
            else if (extension is X509BasicConstraintsExtension { CertificateAuthority: true })
            {
                throw new CryptographicException("A release signer must be a leaf certificate.");
            }
        }

        if (ekuCount != 1 || keyCount != 1 || !purpose || !digitalSignature)
        {
            throw new CryptographicException("Invalid signing certificate usage.");
        }
    }

    /// <summary>Builds a purpose-specific chain at the authenticated signing time.</summary>
    /// <param name="certificate">Leaf certificate.</param>
    /// <param name="extra">Included intermediates.</param>
    /// <param name="roots">Optional isolated trust roots.</param>
    /// <param name="time">Authenticated signing time.</param>
    /// <param name="usage">Required purpose.</param>
    /// <returns>The validated chain, owned by the caller.</returns>
    /// <exception cref="CryptographicException">Chain trust, validity or revocation checks fail.</exception>
    private static X509Chain BuildChain(X509Certificate2 certificate, X509Certificate2Collection extra, X509Certificate2Collection? roots, DateTimeOffset time, string usage)
    {
        var chain = new X509Chain();
        chain.ChainPolicy.ExtraStore.AddRange(extra);
        _ = chain.ChainPolicy.ApplicationPolicy.Add(new(usage));
        chain.ChainPolicy.VerificationTime = time.UtcDateTime;
        chain.ChainPolicy.RevocationMode = roots is null ? X509RevocationMode.Online : X509RevocationMode.NoCheck;
        chain.ChainPolicy.RevocationFlag = X509RevocationFlag.ExcludeRoot;
        chain.ChainPolicy.UrlRetrievalTimeout = TimeSpan.FromSeconds(RetrievalSeconds);
        chain.ChainPolicy.DisableCertificateDownloads = true;
        using var firstRoot = roots is null ? LoadRoot("CertumTrustedNetworkCA.cer", "5C58468D55F58E497E743982D2B50010B6D165374ACF83A7D4A32DB768C4408E") : null;
        using var secondRoot = roots is null ? LoadRoot("CertumTrustedNetworkCA2.cer", "B676F2EDDAE8775CD36CB0F63CD1D4603961F49E6265BA013A2F0307B6D0B804") : null;
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        if (roots is not null)
        {
            chain.ChainPolicy.CustomTrustStore.AddRange(roots);
        }
        else if (firstRoot is not null && secondRoot is not null)
        {
            _ = chain.ChainPolicy.CustomTrustStore.Add(firstRoot);
            _ = chain.ChainPolicy.CustomTrustStore.Add(secondRoot);
        }

        if (!chain.Build(certificate))
        {
            var status = X509ChainStatusFlags.NoError;
            foreach (var item in chain.ChainStatus)
            {
                status |= item.Status;
            }

            chain.Dispose();
            throw ChainFailure(status);
        }

        return chain;
    }

    /// <summary>Adds an embedded public Certum trust anchor after verifying its fixed fingerprint.</summary>
    /// <param name="resource">Certificate resource name.</param>
    /// <param name="fingerprint">Expected SHA-256 certificate fingerprint.</param>
    /// <returns>The verified public root certificate, owned by the caller.</returns>
    /// <exception cref="CryptographicException">The packaged trust anchor is missing or differs.</exception>
    private static X509Certificate2 LoadRoot(string resource, string fingerprint)
    {
        using var stream = typeof(ManifestTrust).Assembly.GetManifestResourceStream(resource)
            ?? throw new CryptographicException("Missing packaged Certum trust anchor.");
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var certificate = X509CertificateLoader.LoadCertificate(bytes.ToArray());
        if (!CryptographicOperations.FixedTimeEquals(certificate.GetCertHash(HashAlgorithmName.SHA256), Convert.FromHexString(fingerprint)))
        {
            certificate.Dispose();
            throw new CryptographicException("Unexpected packaged Certum trust anchor.");
        }

        return certificate;
    }
}
