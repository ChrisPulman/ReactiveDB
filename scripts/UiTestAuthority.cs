// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using SafeSign.Signing;
using SafeSign.Signing.Cms;

namespace ReactiveDB.Verification;

/// <summary>A temporary root, issuer, code signing certificate and timestamp service. Nothing leaves this process.</summary>
internal sealed class UiTestAuthority : ISigningProvider, IRfc3161TimestampApi, IDisposable
{
    /// <summary>The key length.</summary>
    private const int KeyLength = 2048;

    /// <summary>The length of serial numbers.</summary>
    private const int SerialLength = 8;

    /// <summary>The content type of timestamp information.</summary>
    private const string TimestampInformation = "1.2.840.113549.1.9.16.1.4";

    /// <summary>The signed attribute that names the timestamp certificate.</summary>
    private const string SigningCertificateV2 = "1.2.840.113549.1.9.16.2.47";

    /// <summary>The policy of the test service.</summary>
    private const string Policy = "1.3.6.1.4.1.99999.1";

    /// <summary>The code signing certificate.</summary>
    private readonly X509Certificate2 _signer;

    /// <summary>The timestamp certificate.</summary>
    private readonly X509Certificate2 _clock;

    /// <summary>Initializes a new instance of the <see cref="UiTestAuthority"/> class.</summary>
    internal UiTestAuthority()
    {
        Root = Create("Test Root", null, null);
        Issuer = Create("Test Issuer", Root, null);
        _signer = Create("Test Signer", Issuer, "1.3.6.1.5.5.7.3.3");
        _clock = Create("Test Clock", Root, "1.3.6.1.5.5.7.3.8");
    }

    /// <summary>Gets the provider name.</summary>
    public string Name => "test";

    /// <summary>Gets the trusted root.</summary>
    internal X509Certificate2 Root { get; }

    /// <summary>Gets the issuer of the signing certificate.</summary>
    internal X509Certificate2 Issuer { get; }

    /// <summary>Gets the fingerprint of the signing certificate.</summary>
    internal string Pin => _signer.GetCertHashString(HashAlgorithmName.SHA256);

    /// <inheritdoc/>
    public ValueTask<SigningCertificate> GetCertificateAsync(CancellationToken cancellationToken) => new(new SigningCertificate(_signer, [Issuer]));

    /// <inheritdoc/>
    public ValueTask<byte[]> SignDigestAsync(SignDigestRequest request, CancellationToken cancellationToken)
    {
        using var key = _signer.GetRSAPrivateKey()!;
        var signature = key.SignHash(request.Digest.ToArray(), request.HashAlgorithm, RSASignaturePadding.Pkcs1);
        return ValueTask.FromResult(signature);
    }

    /// <inheritdoc/>
    public async Task<HttpResponseMessage> TimestampAsync(string path, HttpContent request, CancellationToken cancellationToken)
    {
        if (!Rfc3161TimestampRequest.TryDecode(await request.ReadAsByteArrayAsync(cancellationToken), out var query, out _))
        {
            throw new CryptographicException("Invalid timestamp request.");
        }

        var cms = new SignedCms(new ContentInfo(new Oid(TimestampInformation), EncodeInformation(query)));
        var clock = new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, _clock) { DigestAlgorithm = new("2.16.840.1.101.3.4.2.1") };
        _ = clock.SignedAttributes.Add(new AsnEncodedData(new Oid(SigningCertificateV2), CmsAttributes.EncodeSigningCertificateV2Value(_clock)));
        cms.ComputeSignature(clock);

        var reply = new AsnWriter(AsnEncodingRules.DER);
        using (reply.PushSequence())
        {
            using (reply.PushSequence())
            {
                reply.WriteInteger(0);
            }

            reply.WriteEncodedValue(cms.Encode());
        }

        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(reply.Encode()) };
        response.Content.Headers.ContentType = new("application/timestamp-reply");
        return response;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _clock.Dispose();
        _signer.Dispose();
        Issuer.Dispose();
        Root.Dispose();
    }

    /// <summary>Creates a session like the one for Certum.</summary>
    /// <param name="hasTimestamp">Whether signatures get a timestamp.</param>
    /// <param name="hasIssuer">Whether signatures contain the issuer.</param>
    /// <returns>The session.</returns>
    internal SigningSession CreateSession(bool hasTimestamp = true, bool hasIssuer = true) => new(
        this,
        new(_signer, hasIssuer ? [Issuer] : []),
        HashAlgorithmName.SHA256,
        hasTimestamp ? new(new("http://localhost"), HashAlgorithmName.SHA256, this) : null,
        "ReactiveDB",
        DescriptionUrl: null,
        TimeProvider.System);

    /// <summary>Creates one certificate with a new key.</summary>
    /// <param name="name">The common name.</param>
    /// <param name="issuer">The issuer, or null for a root.</param>
    /// <param name="purpose">The extended key usage, or null for an issuer of other certificates.</param>
    /// <returns>The certificate with its key.</returns>
    private static X509Certificate2 Create(string name, X509Certificate2? issuer, string? purpose)
    {
        using var key = RSA.Create(KeyLength);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(purpose is null, hasPathLengthConstraint: false, 0, critical: true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(purpose is null ? X509KeyUsageFlags.KeyCertSign : X509KeyUsageFlags.DigitalSignature, critical: true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, critical: false));
        if (purpose is not null)
        {
            // RFC 3161 requires a critical extension with only this purpose.
            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new(purpose)], critical: true));
        }

        var now = TimeProvider.System.GetUtcNow();
        if (issuer is null)
        {
            return request.CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
        }

        // Two test roots have the same name. OpenSSL finds the right one by its key identifier.
        request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(issuer, includeKeyIdentifier: true, includeIssuerAndSerial: false));
        using var certificate = request.Create(issuer, issuer.NotBefore, issuer.NotAfter, RandomNumberGenerator.GetBytes(SerialLength));
        return certificate.CopyWithPrivateKey(key);
    }

    /// <summary>Encodes the signed part of a timestamp.</summary>
    /// <param name="query">The request.</param>
    /// <returns>The DER encoding.</returns>
    private static byte[] EncodeInformation(Rfc3161TimestampRequest query)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteInteger(1);
            writer.WriteObjectIdentifier(Policy);
            using (writer.PushSequence())
            {
                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier(query.HashAlgorithmId.Value!);
                    writer.WriteNull();
                }

                writer.WriteOctetString(query.GetMessageHash().Span);
            }

            writer.WriteInteger(1);
            writer.WriteGeneralizedTime(TimeProvider.System.GetUtcNow(), omitFractionalSeconds: true);
            if (query.GetNonce() is { } nonce)
            {
                writer.WriteInteger(nonce.Span);
            }
        }

        return writer.Encode();
    }
}
