// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;

namespace ReactiveDB.Verification;

/// <summary>Verifies the Authenticode signature of a Windows installer on every system.</summary>
internal static class UiInstallerSignature
{
    /// <summary>The stream with the signature.</summary>
    private const string Signature = "\u0005DigitalSignature";

    /// <summary>The stream with the hash of names and times.</summary>
    private const string Metadata = "\u0005MsiDigitalSignatureEx";

    /// <summary>The content type of an Authenticode signature.</summary>
    private const string IndirectData = "1.3.6.1.4.1.311.2.1.4";

    /// <summary>The Authenticode timestamp attribute.</summary>
    private const string Timestamp = "1.3.6.1.4.1.311.3.3.1";

    /// <summary>The SHA-256 algorithm.</summary>
    private const string Sha256 = "2.16.840.1.101.3.4.2.1";

    /// <summary>Verifies the content, the signer, its chain and the timestamp.</summary>
    /// <param name="file">The installer.</param>
    /// <param name="pin">The SHA-256 fingerprint of the signing certificate.</param>
    /// <param name="codeRoots">Trusted roots for code signing.</param>
    /// <param name="timestampRoots">Trusted roots for timestamps.</param>
    /// <returns>The signer and the time for the evidence.</returns>
    /// <exception cref="CryptographicException">Any part of the signature is not as required.</exception>
    internal static string Verify(byte[] file, string pin, X509Certificate2Collection codeRoots, X509Certificate2Collection timestampRoots)
    {
        var root = UiCompoundFile.Read(file);
        var message = root.Children.Find(static entry => entry.Name == Signature) ?? throw new CryptographicException("The installer has no signature.");
        var cms = new SignedCms();
        cms.Decode(message.Content);
        if (cms.ContentInfo.ContentType.Value != IndirectData || cms.SignerInfos.Count != 1 || cms.SignerInfos[0].DigestAlgorithm.Value != Sha256)
        {
            throw new CryptographicException("Expected an Authenticode SHA-256 signature by one signer.");
        }

        cms.CheckSignature(verifySignatureOnly: true);
        if (!CryptographicOperations.FixedTimeEquals(ReadDigest(cms.ContentInfo.Content), ComputeDigest(root)))
        {
            throw new CryptographicException("The installer changed after it was signed.");
        }

        var signer = cms.SignerInfos[0];
        var certificate = signer.Certificate ?? throw new CryptographicException("The installer signature has no signing certificate.");
        if (!CryptographicOperations.FixedTimeEquals(certificate.GetCertHash(HashAlgorithmName.SHA256), Convert.FromHexString(pin)))
        {
            throw new CryptographicException("The installer was signed with an unexpected certificate.");
        }

        var token = UiManifestSignature.ReadTimestamp(signer, Timestamp);
        if (!token.VerifySignatureForSignerInfo(signer, out var authority, cms.Certificates) || token.TokenInfo.HashAlgorithmId.Value != Sha256)
        {
            throw new CryptographicException("The timestamp does not belong to the installer signature.");
        }

        var time = token.TokenInfo.Timestamp;
        UiManifestSignature.VerifyChain(certificate, cms.Certificates, codeRoots, UiManifestSignature.CodeSigning, time);
        UiManifestSignature.VerifyChain(authority, token.AsSignedCms().Certificates, timestampRoots, UiManifestSignature.TimeStamping, time);
        return $"{certificate.Subject}; SHA-256 {pin}; timestamp {time.UtcDateTime:O} by {authority.Subject}";
    }

    /// <summary>Determines whether signing added only a signature to an installer.</summary>
    /// <param name="original">The unsigned installer.</param>
    /// <param name="signed">The signed installer.</param>
    /// <returns>Whether every stream of the original is unchanged and no other stream was added.</returns>
    internal static bool IsSignedVersionOf(byte[] original, byte[] signed)
    {
        var before = UiCompoundFile.Read(original);
        var after = UiCompoundFile.Read(signed);
        return !before.Children.Exists(IsSignature)
            && after.Children.RemoveAll(static entry => entry.Name == Signature) == 1
            && after.Children.RemoveAll(static entry => entry.Name == Metadata) <= 1
            && AreEqual(before, after);
    }

    /// <summary>Recognizes the streams that signing adds.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>Whether it belongs to the signature.</returns>
    private static bool IsSignature(UiCompoundEntry entry) => entry.Name is Signature or Metadata;

    /// <summary>Compares two storages or streams.</summary>
    /// <param name="left">The first entry.</param>
    /// <param name="right">The second entry.</param>
    /// <returns>Whether names, class identifiers and contents are the same.</returns>
    private static bool AreEqual(UiCompoundEntry left, UiCompoundEntry right)
    {
        if (left.Name != right.Name || left.IsStorage != right.IsStorage || left.Children.Count != right.Children.Count
            || !left.ClassId.AsSpan().SequenceEqual(right.ClassId) || !left.Content.AsSpan().SequenceEqual(right.Content))
        {
            return false;
        }

        for (var index = 0; index < left.Children.Count; index++)
        {
            if (!AreEqual(left.Children[index], right.Children[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Hashes the installer as Windows does.</summary>
    /// <param name="root">The installer.</param>
    /// <returns>The hash.</returns>
    private static byte[] ComputeDigest(UiCompoundEntry root)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        if (root.Children.Find(static entry => entry.Name == Metadata) is { } metadata)
        {
            hash.AppendData(metadata.Content);
        }

        AppendStorage(hash, root, isRoot: true);
        return hash.GetHashAndReset();
    }

    /// <summary>Hashes the streams of a storage and its class identifier.</summary>
    /// <param name="hash">Receives the content.</param>
    /// <param name="storage">The storage.</param>
    /// <param name="isRoot">Whether the streams of the signature can be in it.</param>
    private static void AppendStorage(IncrementalHash hash, UiCompoundEntry storage, bool isRoot)
    {
        foreach (var entry in storage.Children)
        {
            if (isRoot && IsSignature(entry))
            {
                continue;
            }

            if (entry.IsStorage)
            {
                AppendStorage(hash, entry, isRoot: false);
                continue;
            }

            hash.AppendData(entry.Content);
        }

        hash.AppendData(storage.ClassId);
    }

    /// <summary>Reads the signed hash.</summary>
    /// <param name="content">The signed content.</param>
    /// <returns>The hash.</returns>
    /// <exception cref="CryptographicException">The content has another form.</exception>
    private static byte[] ReadDigest(byte[] content)
    {
        try
        {
            var data = new AsnReader(content, AsnEncodingRules.DER).ReadSequence();
            _ = data.ReadEncodedValue();
            var digest = data.ReadSequence();
            var algorithm = digest.ReadSequence().ReadObjectIdentifier();
            return algorithm == Sha256 ? digest.ReadOctetString() : throw new CryptographicException("Expected a SHA-256 hash of the installer.");
        }
        catch (AsnContentException error)
        {
            throw new CryptographicException("The content of the installer signature is damaged.", error);
        }
    }
}
