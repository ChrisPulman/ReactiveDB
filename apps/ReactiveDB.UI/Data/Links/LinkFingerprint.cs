// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace ReactiveDB.UI.Data.Links;

/// <summary>Writes the fingerprint that identifies a certificate.</summary>
internal static class LinkFingerprint
{
    /// <summary>Digits in one group of the displayed text.</summary>
    private const int GroupSize = 4;

    /// <summary>Digits of a short text.</summary>
    private const int ShortSize = 8;

    /// <summary>Calculates the fingerprint of a certificate.</summary>
    /// <param name="certificate">Certificate.</param>
    /// <returns>SHA-256 as 64 uppercase hexadecimal digits.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Of(X509Certificate certificate) => certificate.GetCertHashString(HashAlgorithmName.SHA256);

    /// <summary>Separates the digits into groups, which are easier to compare by eye or on the telephone.</summary>
    /// <param name="fingerprint">Digits.</param>
    /// <returns>Groups of four digits.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Grouped(string fingerprint)
    {
        var text = new StringBuilder(fingerprint.Length + (fingerprint.Length / GroupSize));
        for (var start = 0; start < fingerprint.Length; start += GroupSize)
        {
            _ = text.Append(start == 0 ? string.Empty : " ").Append(fingerprint.AsSpan(start, Math.Min(GroupSize, fingerprint.Length - start)));
        }

        return text.ToString();
    }

    /// <summary>Shortens a fingerprint to a length that still tells certificates apart.</summary>
    /// <param name="fingerprint">Digits.</param>
    /// <returns>Its beginning.</returns>
    internal static string Short(string fingerprint) => fingerprint.Length <= ShortSize ? fingerprint : fingerprint[..ShortSize];
}
