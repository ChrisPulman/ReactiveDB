// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using ReactiveDB.UI.Updates;

namespace ReactiveDB.UI.Tests.Updates;

/// <summary>Offline release signature and timestamp trust checks.</summary>
public sealed class ManifestTrustTests
{
    /// <summary>Expected test publisher identity.</summary>
    private const string Publisher = "CN=Release Publisher";

    /// <summary>Length of an encoded SHA-256 fingerprint.</summary>
    private const int FingerprintLength = 64;

    /// <summary>Exact metadata signed by the fixture.</summary>
    private static readonly byte[] Manifest = "release manifest"u8.ToArray();

    /// <summary>The packaged trust anchors match public Certum fingerprints independently of the OS store.</summary>
    /// <param name="resource">Packaged root certificate.</param>
    /// <param name="fingerprint">Published SHA-256 fingerprint.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CertumTrustedNetworkCA.cer", "5C58468D55F58E497E743982D2B50010B6D165374ACF83A7D4A32DB768C4408E")]
    [Arguments("CertumTrustedNetworkCA2.cer", "B676F2EDDAE8775CD36CB0F63CD1D4603961F49E6265BA013A2F0307B6D0B804")]
    public async Task PackagedRootsMatchPublishedFingerprints(string resource, string fingerprint)
    {
        await using var stream = typeof(ManifestTrust).Assembly.GetManifestResourceStream(resource);
        await Assert.That(stream).IsNotNull();
        if (stream is null)
        {
            return;
        }

        await using var bytes = new MemoryStream();
        await stream.CopyToAsync(bytes);
        using var certificate = X509CertificateLoader.LoadCertificate(bytes.ToArray());
        await Assert.That(certificate.GetCertHashString(HashAlgorithmName.SHA256)).IsEqualTo(fingerprint);
        await Assert.That(certificate.SubjectName.RawData).IsEquivalentTo(certificate.IssuerName.RawData);
    }

    /// <summary>Certificates carried by untrusted metadata cannot add a private trust anchor.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProductionTrustRejectsPrivateAuthority()
    {
        using var fixture = new TrustFixture();
        var signature = fixture.Sign();
        await Assert.That(() => ManifestTrust.Verify(Manifest, signature, Publisher, fixture.Authority, null, fixture.Now)).Throws<CryptographicException>();
    }

    /// <summary>Without trust anchors, the root in the signature cannot establish trust.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyTrustStoreRejectsPrivateAuthority()
    {
        using var fixture = new TrustFixture();
        var signature = fixture.Sign();
        await Assert.That(() => ManifestTrust.Verify(Manifest, signature, Publisher, fixture.Authority, new(), fixture.Now)).Throws<CryptographicException>();
    }

    /// <summary>Unavailable revocation evidence fails closed with an actionable retry instruction.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnavailableRevocationEvidenceRequestsRetry()
    {
        var failure = ManifestTrust.ChainFailure(X509ChainStatusFlags.OfflineRevocation | X509ChainStatusFlags.RevocationStatusUnknown);
        await Assert.That(failure.Message).IsEqualTo("Certificate revocation information is unavailable. Check your network connection and retry the update later.");
    }

    /// <summary>A known revocation takes precedence over unavailable evidence elsewhere in the chain.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RevokedCertificateNeverRequestsRetry()
    {
        var failure = ManifestTrust.ChainFailure(X509ChainStatusFlags.Revoked | X509ChainStatusFlags.OfflineRevocation);
        await Assert.That(failure.Message).IsEqualTo("The signing certificate chain was revoked at the authenticated signing time.");
    }

    /// <summary>Other chain defects cannot be misreported as a temporary network issue.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidChainDoesNotRequestRetry()
    {
        var failure = ManifestTrust.ChainFailure(X509ChainStatusFlags.PartialChain | X509ChainStatusFlags.RevocationStatusUnknown);
        await Assert.That(failure.Message).IsEqualTo("Untrusted signing certificate chain.");
    }

    /// <summary>An expired signer remains valid when a trusted timestamp proves signing during its lifetime.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExpiredPublisherWithTrustedTimestampIsAccepted()
    {
        using var fixture = new TrustFixture();
        var signature = fixture.Sign();
        fixture.Verify(signature);
        await Assert.That(signature.Length).IsGreaterThan(0);
    }

    /// <summary>Changing signed metadata breaks the detached signature.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChangedManifestIsRejected()
    {
        using var fixture = new TrustFixture();
        var signature = fixture.Sign();
        await Assert.That(() => fixture.Verify(signature, "changed manifest"u8.ToArray())).Throws<CryptographicException>();
    }

    /// <summary>A different publisher with the same trusted authority cannot publish updates.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WrongPublisherIsRejected()
    {
        using var fixture = new TrustFixture();
        var signature = fixture.Sign();
        await Assert.That(() => ManifestTrust.Verify(Manifest, signature, "CN=Other Publisher", fixture.Authority, fixture.Roots, fixture.Now)).Throws<CryptographicException>();
    }

    /// <summary>An expired certificate without authenticated signing time is rejected.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingTimestampIsRejected()
    {
        using var fixture = new TrustFixture();
        await Assert.That(() => fixture.Verify(fixture.Sign(timestamp: false))).Throws<CryptographicException>();
    }

    /// <summary>The timestamp must cover this signature, not a different signature.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WrongTimestampImprintIsRejected()
    {
        using var fixture = new TrustFixture();
        await Assert.That(() => fixture.Verify(fixture.Sign(wrongImprint: true))).Throws<CryptographicException>();
    }

    /// <summary>The intended issuing authority must be part of the validated chain.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WrongAuthorityIsRejected()
    {
        using var fixture = new TrustFixture();
        var signature = fixture.Sign();
        await Assert.That(() => ManifestTrust.Verify(Manifest, signature, Publisher, new('0', FingerprintLength), fixture.Roots, fixture.Now)).Throws<CryptographicException>();
    }

    /// <summary>Attached content cannot replace the manifest supplied to the verifier.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AttachedSignatureIsRejected()
    {
        using var fixture = new TrustFixture();
        await Assert.That(() => fixture.Verify(fixture.Sign(detached: false))).Throws<CryptographicException>();
    }

    /// <summary>A valid envelope followed by unparsed bytes is not accepted.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TrailingSignatureDataIsRejected()
    {
        using var fixture = new TrustFixture();
        var signature = fixture.Sign();
        await Assert.That(() => fixture.Verify([.. signature, 0])).Throws<CryptographicException>();
    }

    /// <summary>Creates isolated certificate chains and RFC 3161 tokens without network services.</summary>
    private sealed class TrustFixture : IDisposable
    {
        /// <summary>SHA-256 object identifier.</summary>
        private const string Sha256 = "2.16.840.1.101.3.4.2.1";

        /// <summary>Years before the current time at which leaf validity begins.</summary>
        private const int LeafYears = 2;

        /// <summary>Size of synthetic RSA signing keys.</summary>
        private const int KeyBits = 2048;

        /// <summary>Size of synthetic certificate serial numbers.</summary>
        private const int SerialBytes = 16;

        /// <summary>Years covered before and after the test time by the root.</summary>
        private const int RootYears = 3;

        /// <summary>Stable test year.</summary>
        private const int Year = 2026;

        /// <summary>Stable test month.</summary>
        private const int Month = 12;

        /// <summary>Stable test day.</summary>
        private const int Day = 27;

        /// <summary>Stable test hour.</summary>
        private const int Hour = 12;

        /// <summary>Root private key.</summary>
        private readonly RSA _rootKey = RSA.Create(KeyBits);

        /// <summary>Publisher private key.</summary>
        private readonly RSA _publisherKey = RSA.Create(KeyBits);

        /// <summary>Timestamp authority private key.</summary>
        private readonly RSA _tsaKey = RSA.Create(KeyBits);

        /// <summary>Root trust certificate.</summary>
        private readonly X509Certificate2 _root;

        /// <summary>Publisher signing certificate.</summary>
        private readonly X509Certificate2 _publisher;

        /// <summary>Timestamp signing certificate.</summary>
        private readonly X509Certificate2 _tsa;

        /// <summary>Initializes a new instance of the <see cref="TrustFixture"/> class.</summary>
        internal TrustFixture()
        {
            var request = new CertificateRequest("CN=Test Authority", _rootKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
            _root = request.CreateSelfSigned(Now.AddYears(-RootYears), Now.AddYears(RootYears));
            _publisher = Issue(Publisher, _publisherKey, "1.3.6.1.5.5.7.3.3");
            _tsa = Issue("CN=Timestamp Authority", _tsaKey, "1.3.6.1.5.5.7.3.8");
        }

        /// <summary>Gets deterministic current time, after the leaf certificates expire.</summary>
        internal DateTimeOffset Now { get; } = new(Year, Month, Day, Hour, 0, 0, TimeSpan.Zero);

        /// <summary>Gets the isolated root trust store.</summary>
        internal X509Certificate2Collection Roots => new(_root);

        /// <summary>Gets the expected root fingerprint.</summary>
        internal string Authority => _root.GetCertHashString(HashAlgorithmName.SHA256);

        /// <summary>Releases certificates and private keys.</summary>
        public void Dispose()
        {
            _tsa.Dispose();
            _publisher.Dispose();
            _root.Dispose();
            _tsaKey.Dispose();
            _publisherKey.Dispose();
            _rootKey.Dispose();
        }

        /// <summary>Verifies a synthetic release with isolated trust.</summary>
        /// <param name="signature">CMS bytes.</param>
        /// <param name="manifest">Optional altered manifest.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Verify(byte[] signature, byte[]? manifest = null) => ManifestTrust.Verify(manifest ?? Manifest, signature, Publisher, Authority, Roots, Now);

        /// <summary>Signs metadata and optionally adds a synthetic RFC 3161 timestamp.</summary>
        /// <param name="timestamp">Whether to add the timestamp.</param>
        /// <param name="wrongImprint">Whether to bind the timestamp to other data.</param>
        /// <param name="detached">Whether CMS content is detached.</param>
        /// <returns>Encoded CMS.</returns>
        internal byte[] Sign(bool timestamp = true, bool wrongImprint = false, bool detached = true)
        {
            var cms = new SignedCms(new(Manifest), detached);
            var signer = new CmsSigner(_publisher) { DigestAlgorithm = new(Sha256), IncludeOption = X509IncludeOption.EndCertOnly };
            _ = signer.Certificates.Add(_root);
            cms.ComputeSignature(signer);
            if (timestamp)
            {
                var info = new AsnWriter(AsnEncodingRules.DER);
                _ = info.PushSequence();
                info.WriteInteger(1);
                info.WriteObjectIdentifier("1.2.3.4.1");
                _ = info.PushSequence();
                _ = info.PushSequence();
                info.WriteObjectIdentifier(Sha256);
                info.WriteNull();
                info.PopSequence();
                info.WriteOctetString(SHA256.HashData(wrongImprint ? [0] : cms.SignerInfos[0].GetSignature()));
                info.PopSequence();
                info.WriteInteger(1);
                info.WriteGeneralizedTime(Now.AddYears(-1));
                info.PopSequence();
                var tokenContent = new ContentInfo(new("1.2.840.113549.1.9.16.1.4"), info.Encode());
                var token = new SignedCms(tokenContent);
                var timestampSigner = new CmsSigner(_tsa) { DigestAlgorithm = new(Sha256), IncludeOption = X509IncludeOption.EndCertOnly };
                _ = timestampSigner.Certificates.Add(_root);
                _ = timestampSigner.SignedAttributes.Add(SigningCertificate());
                token.ComputeSignature(timestampSigner);
                cms.SignerInfos[0].AddUnsignedAttribute(new("1.2.840.113549.1.9.16.2.14", token.Encode()));
            }

            return cms.Encode();
        }

        /// <summary>Binds the timestamp signer using the SigningCertificateV2 attribute.</summary>
        /// <returns>Signed attribute with a SHA-256 ESSCertIDv2.</returns>
        private AsnEncodedData SigningCertificate()
        {
            var writer = new AsnWriter(AsnEncodingRules.DER);
            _ = writer.PushSequence();
            _ = writer.PushSequence();
            _ = writer.PushSequence();
            writer.WriteOctetString(_tsa.GetCertHash(HashAlgorithmName.SHA256));
            writer.PopSequence();
            writer.PopSequence();
            writer.PopSequence();
            return new("1.2.840.113549.1.9.16.2.47", writer.Encode());
        }

        /// <summary>Issues a signing leaf that was valid at the test timestamp.</summary>
        /// <param name="subject">Leaf identity.</param>
        /// <param name="key">Leaf private key.</param>
        /// <param name="usage">Leaf signing purpose.</param>
        /// <returns>Certificate containing the private key.</returns>
        private X509Certificate2 Issue(string subject, RSA key, string usage)
        {
            var request = new CertificateRequest(subject, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
            request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new(usage) }, true));
            using var certificate = request.Create(_root, Now.AddYears(-LeafYears), Now.AddMonths(-1), RandomNumberGenerator.GetBytes(SerialBytes));
            return certificate.CopyWithPrivateKey(key);
        }
    }
}
