// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography.X509Certificates;

namespace ReactiveDB.Verification;

/// <summary>Trusted roots in PEM files, which OpenSSL and .NET can both read.</summary>
/// <param name="CodeSigning">The file with the roots for code signing.</param>
/// <param name="Timestamps">The file with the roots for timestamps.</param>
internal sealed record UiTrust(string CodeSigning, string Timestamps)
{
    /// <summary>Finds the root lists of the .NET SDK, which NuGet uses to verify signed packages on every system.</summary>
    /// <returns>The files of the selected SDK.</returns>
    /// <exception cref="FileNotFoundException">The SDK has no root lists.</exception>
    internal static async Task<UiTrust> FindAsync()
    {
        var version = (await ReleaseSignatures.RunAsync("dotnet", null, "--version")).Trim();
        foreach (var line in (await ReleaseSignatures.RunAsync("dotnet", null, "--list-sdks")).Split('\n', StringSplitOptions.TrimEntries))
        {
            // Each line has the form "11.0.101 [/usr/share/dotnet/sdk]".
            if (!line.StartsWith($"{version} [", StringComparison.Ordinal) || !line.EndsWith(']'))
            {
                continue;
            }

            var directory = Path.Combine(line[(version.Length + " [".Length)..^1], version, "trustedroots");
            var trust = new UiTrust(Path.Combine(directory, "codesignctl.pem"), Path.Combine(directory, "timestampctl.pem"));
            if (File.Exists(trust.CodeSigning) && File.Exists(trust.Timestamps))
            {
                return trust;
            }
        }

        throw new FileNotFoundException("The .NET SDK has no trusted root lists.");
    }

    /// <summary>Verifies a manifest signature with these roots.</summary>
    /// <param name="manifest">The manifest bytes.</param>
    /// <param name="signature">The signature.</param>
    /// <param name="pin">The SHA-256 fingerprint of the signing certificate.</param>
    /// <returns>The signer and the time for the evidence.</returns>
    internal string Verify(byte[] manifest, byte[] signature, string pin)
    {
        var (code, timestamps) = Load();
        return UiManifestSignature.Verify(manifest, signature, pin, code, timestamps);
    }

    /// <summary>Loads both lists.</summary>
    /// <returns>The roots for code signing and those for timestamps.</returns>
    internal (X509Certificate2Collection CodeSigning, X509Certificate2Collection Timestamps) Load()
    {
        var code = new X509Certificate2Collection();
        code.ImportFromPemFile(CodeSigning);
        var timestamps = new X509Certificate2Collection();
        timestamps.ImportFromPemFile(Timestamps);
        return (code, timestamps);
    }
}
