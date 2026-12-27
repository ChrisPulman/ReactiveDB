// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveDB.Verification;

/// <summary>Verifies the manifest signature a second time with OpenSSL, which shares no code with SafeSign or .NET.</summary>
internal static class UiOpenSsl
{
    /// <summary>The OpenSSL program.</summary>
    private const string Program = "openssl";

    /// <summary>Verifies the signature, its chain, the signer and the timestamp.</summary>
    /// <param name="manifest">The manifest file.</param>
    /// <param name="signature">The signature file.</param>
    /// <param name="pin">The SHA-256 fingerprint of the signing certificate.</param>
    /// <param name="trust">The trusted roots.</param>
    /// <returns>A task that completes after verification.</returns>
    /// <exception cref="CryptographicException">OpenSSL found another signer.</exception>
    internal static async Task VerifyAsync(string manifest, string signature, string pin, UiTrust trust)
    {
        var work = Directory.CreateTempSubdirectory("reactivedb-openssl-");
        try
        {
            var signer = Path.Combine(work.FullName, "signer.pem");

            // OpenSSL expects a mail certificate by default. The .NET check requires the code signing purpose.
            string[] files = ["-in", signature, "-content", manifest, "-CAfile", trust.CodeSigning, "-signer", signer, "-out", Path.Combine(work.FullName, "content")];
            _ = await ReleaseSignatures.RunAsync(Program, null, ["cms", "-verify", "-binary", "-inform", "DER", "-purpose", "any", .. files]);
            var fingerprint = await ReleaseSignatures.RunAsync(Program, null, "x509", "-in", signer, "-noout", "-fingerprint", "-sha256");
            if (!fingerprint.Replace(":", string.Empty, StringComparison.Ordinal).Contains($"={pin}", StringComparison.OrdinalIgnoreCase))
            {
                throw new CryptographicException("OpenSSL reports an unexpected signing certificate.");
            }

            // The timestamp covers the signature value, which OpenSSL cannot write to a file itself.
            var (_, info) = UiManifestSignature.Decode(await File.ReadAllBytesAsync(manifest), await File.ReadAllBytesAsync(signature));
            var value = Path.Combine(work.FullName, "signature.bin");
            var token = Path.Combine(work.FullName, "token.der");
            await File.WriteAllBytesAsync(value, info.GetSignature());
            await File.WriteAllBytesAsync(token, UiManifestSignature.ReadTimestamp(info).AsSignedCms().Encode());
            _ = await ReleaseSignatures.RunAsync(Program, null, "ts", "-verify", "-data", value, "-in", token, "-token_in", "-CAfile", trust.Timestamps);
        }
        finally
        {
            await DirectoryCleanup.DeleteAsync(work);
        }
    }
}
