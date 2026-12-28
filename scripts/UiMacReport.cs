// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ReactiveDB.Verification;

/// <summary>Reads the reports of the Apple signing tools.</summary>
internal static partial class UiMacReport
{
    /// <summary>The start of the name of a certificate for distribution outside the App Store.</summary>
    private const string Certificate = "Developer ID Application: ";

    /// <summary>Finds the only valid signing certificate of a keychain.</summary>
    /// <param name="report">The output of <c>security find-identity -v -p codesigning</c>.</param>
    /// <returns>The SHA-1 fingerprint that <c>codesign</c> accepts as a name, and the team.</returns>
    /// <exception cref="InvalidDataException">There is no such certificate, or more than one.</exception>
    internal static (string Fingerprint, string Team) FindIdentity(string report) => IdentityPattern().Matches(report) is [var identity]
        ? (identity.Groups["hash"].Value, identity.Groups["owner"].Value)
        : throw new InvalidDataException(
            $"APPLE_CERTIFICATE_P12 must contain one valid '{Certificate}...' certificate with its private key.{Environment.NewLine}{report}");

    /// <summary>Reads the answer of the notary service.</summary>
    /// <param name="json">The output of <c>notarytool submit --wait --output-format json</c>.</param>
    /// <returns>The submission, and whether Apple accepted it.</returns>
    /// <exception cref="InvalidDataException">The answer has no submission.</exception>
    internal static (string Id, bool Accepted) ReadSubmission(string json)
    {
        using var answer = JsonDocument.Parse(json);
        return answer.RootElement.TryGetProperty("id", out var id) && id.GetString() is { Length: > 0 } value
            ? (value, answer.RootElement.TryGetProperty("status", out var status) && status.GetString() == "Accepted")
            : throw new InvalidDataException("The notary service returned no submission.");
    }

    /// <summary>Requires the expected kind of signature.</summary>
    /// <param name="report">The output of <c>codesign --display --verbose=4</c> for one program, library or bundle.</param>
    /// <param name="team">The Apple team, or null for an ad-hoc signature.</param>
    /// <exception cref="InvalidDataException">The signature is of another kind or of another team.</exception>
    internal static void RequireSignature(string report, string? team)
    {
        var lines = report.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var isAdHoc = Array.IndexOf(lines, "Signature=adhoc") >= 0;
        if (team is null)
        {
            Require(isAdHoc && Array.IndexOf(lines, "TeamIdentifier=not set") >= 0, "an ad-hoc signature", report);
            return;
        }

        // The first authority is the certificate of the signer.
        var signer = Array.Find(lines, static line => line.StartsWith("Authority=", StringComparison.Ordinal));
        Require(
            !isAdHoc
                && signer?.StartsWith($"Authority={Certificate}", StringComparison.Ordinal) == true
                && signer.EndsWith($"({team})", StringComparison.Ordinal)
                && Array.IndexOf(lines, "Authority=Apple Root CA") >= 0,
            "a Developer ID signature",
            report);
        Require(Array.IndexOf(lines, $"TeamIdentifier={team}") >= 0, $"the team {team}", report);
        Require(Array.Exists(lines, static line => line.StartsWith("Timestamp=", StringComparison.Ordinal)), "a timestamp of Apple", report);
        Require(RuntimePattern().IsMatch(report), "the hardened runtime", report);
    }

    /// <summary>Requires that Gatekeeper accepts the bundle because of its notarisation.</summary>
    /// <param name="report">The output of <c>spctl --assess --type execute --verbose=4</c>.</param>
    /// <exception cref="InvalidDataException">Gatekeeper gives no or another reason.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void RequireNotarised(string report) =>
        Require(report.Split('\n', StringSplitOptions.TrimEntries).Contains("source=Notarized Developer ID"), "a notarised application", report);

    /// <summary>Recognizes programs and libraries, which need a signature of their own.</summary>
    /// <param name="content">The start of a file.</param>
    /// <returns>Whether it is a Mach-O file for one or several processors.</returns>
    internal static bool IsCode(ReadOnlySpan<byte> content) =>
        content.StartsWith((ReadOnlySpan<byte>)[0xCF, 0xFA, 0xED, 0xFE])
        || content.StartsWith((ReadOnlySpan<byte>)[0xCA, 0xFE, 0xBA, 0xBE])
        || content.StartsWith((ReadOnlySpan<byte>)[0xCA, 0xFE, 0xBA, 0xBF]);

    /// <summary>Stops with the complete report when a condition is not met.</summary>
    /// <param name="condition">The condition.</param>
    /// <param name="expected">What the report must show.</param>
    /// <param name="report">The report.</param>
    /// <exception cref="InvalidDataException">The condition is not met.</exception>
    private static void Require(bool condition, string expected, string report)
    {
        if (!condition)
        {
            throw new InvalidDataException($"Expected {expected}.{Environment.NewLine}{report}");
        }
    }

    /// <summary>Matches a valid certificate for distribution outside the App Store.</summary>
    /// <returns>The compiled pattern.</returns>
    [GeneratedRegex(
        @"^\s*[0-9]+\) (?<hash>[0-9A-F]{40}) ""Developer ID Application: .+ \((?<owner>[0-9A-Z]{10})\)""\s*$",
        RegexOptions.CultureInvariant | RegexOptions.Multiline | RegexOptions.ExplicitCapture)]
    private static partial Regex IdentityPattern();

    /// <summary>Matches the flags of a program with the hardened runtime.</summary>
    /// <returns>The compiled pattern.</returns>
    [GeneratedRegex(@" flags=0x[0-9a-f]+\(([a-z-]+,)*runtime(,[a-z-]+)*\)", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture)]
    private static partial Regex RuntimePattern();
}
