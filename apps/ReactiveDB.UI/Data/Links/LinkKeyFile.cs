// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ReactiveDB.UI.Data.Links;

/// <summary>Reads and writes certificates with their private keys in the PKCS#12 format (.pfx).</summary>
internal static class LinkKeyFile
{
    /// <summary>Gets the file types of certificates with private keys.</summary>
    internal static (string Name, string[] Extensions) KeyTypes { get; } = ("Certificates with their keys", [".pfx", ".p12"]);

    /// <summary>Gets the file types of certificates without keys.</summary>
    internal static (string Name, string[] Extensions) CertificateTypes { get; } = ("Certificates", [".crt", ".cer", ".pem"]);

    /// <summary>Reports whether a file has the type of certificates with private keys.</summary>
    /// <param name="path">Path.</param>
    /// <returns>Whether it needs a password.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool HasKey(string path) => Array.Exists(KeyTypes.Extensions, extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase));

    /// <summary>Reads a certificate with its private key.</summary>
    /// <param name="bytes">File content.</param>
    /// <param name="password">Password, or null for none.</param>
    /// <returns>The certificate. Its key can be exported again.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static X509Certificate2 Read(byte[] bytes, string? password) => X509CertificateLoader.LoadPkcs12(bytes, password, X509KeyStorageFlags.Exportable);

    /// <summary>Writes a certificate with its private key, encrypted with a password.</summary>
    /// <param name="certificate">Certificate with its key.</param>
    /// <param name="password">Password, or an empty string for a file that only the owner can read.</param>
    /// <returns>The file content.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static byte[] Write(X509Certificate2 certificate, string password) => certificate.ExportPkcs12(Pkcs12ExportPbeParameters.Pbes2Aes256Sha256, password);

    /// <summary>Reads a file chosen by the user.</summary>
    /// <param name="path">Path of a .pfx or .p12 file.</param>
    /// <param name="password">Password.</param>
    /// <returns>The certificate with its key.</returns>
    /// <exception cref="CryptographicException">The password is wrong, or the file contains no private key.</exception>
    internal static X509Certificate2 Open(string path, string password)
    {
        X509Certificate2 certificate;
        try
        {
            certificate = Read(File.ReadAllBytes(path), password);
        }
        catch (CryptographicException error)
        {
            throw new CryptographicException($"'{Path.GetFileName(path)}' cannot be opened. Check its password, and choose a PKCS#12 file (.pfx or .p12).", error);
        }

        if (certificate.HasPrivateKey)
        {
            return certificate;
        }

        certificate.Dispose();
        throw new CryptographicException($"'{Path.GetFileName(path)}' contains no private key. Export the certificate again together with its key.");
    }

    /// <summary>Reads a certificate without a private key.</summary>
    /// <param name="path">Path of a .crt, .cer or .pem file.</param>
    /// <param name="purpose">What the certificate is needed for, such as "the certificate of the authority".</param>
    /// <returns>The certificate.</returns>
    /// <exception cref="CryptographicException">The file is not a certificate.</exception>
    internal static X509Certificate2 OpenPublic(string path, string purpose)
    {
        try
        {
            return X509CertificateLoader.LoadCertificateFromFile(path);
        }
        catch (CryptographicException error)
        {
            throw new CryptographicException($"'{Path.GetFileName(path)}' cannot be opened. Choose {purpose} (.pem, .crt or .cer).", error);
        }
    }
}
