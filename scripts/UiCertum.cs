// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using Refit;
using SafeSign.Providers.Certum;
using SafeSign.Signing;

namespace ReactiveDB.Verification;

/// <summary>Opens a signing session with the Certum cloud. Certum accepts a one-time code once, so two sessions need 65 seconds between them.</summary>
internal static class UiCertum
{
    /// <summary>Signs in with the secrets in <c>CERTUM_USER_ID</c> and <c>CERTUM_OTP_URI</c>.</summary>
    /// <returns>The session, whose provider keeps its access token for all signatures.</returns>
    internal static async Task<SigningSession> OpenAsync()
    {
        var options = new CertumOptions { Email = Require("CERTUM_USER_ID"), TotpSecret = Require("CERTUM_OTP_URI"), CertificateFingerprint = Require("CERTUM_CERT_FINGERPRINT") };
        var provider = new CertumSimplySignProvider(new RefitSettings(), options, TimeProvider.System);
        return new(
            provider,
            await provider.GetCertificateAsync(CancellationToken.None),
            HashAlgorithmName.SHA256,
            new TimestampSettings(new("http://time.certum.pl"), HashAlgorithmName.SHA256),
            "ReactiveDB",
            new("https://github.com/ChrisPulman/ReactiveDB"),
            TimeProvider.System);
    }

    /// <summary>Reads a required environment variable.</summary>
    /// <param name="name">The variable.</param>
    /// <returns>The value.</returns>
    /// <exception cref="InvalidOperationException">The variable is missing.</exception>
    internal static string Require(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value
        : throw new InvalidOperationException($"Missing {name}.");
}
