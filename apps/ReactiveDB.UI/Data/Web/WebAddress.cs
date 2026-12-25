// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Web;

/// <summary>Reads, checks and shows web addresses. A query can hold a signature, so it is never shown.</summary>
internal static class WebAddress
{
    /// <summary>Text between the protocol and the server.</summary>
    private const string Separator = "://";

    /// <summary>Protocol of S3 tools.</summary>
    private const string S3 = "s3";

    /// <summary>Longest address that is accepted.</summary>
    private const int LongestAddress = 8192;

    /// <summary>Reads an address that the user typed. A missing protocol means https, and a mark after # is left out.</summary>
    /// <param name="text">Typed text.</param>
    /// <returns>The address.</returns>
    /// <exception cref="InputException">The address cannot be used.</exception>
    internal static Uri Parse(string text) => Read(text) is { Address: { } address } ? address : throw new InputException(Problem(text)!);

    /// <summary>Checks an address that the user typed.</summary>
    /// <param name="text">Typed text.</param>
    /// <returns>What is wrong, or null for an address that can be used.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string? Problem(string text) => Read(text).Problem;

    /// <summary>Writes an address without its query, because that part can be a signature that gives access.</summary>
    /// <param name="address">Address.</param>
    /// <returns>Protocol, server and path.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Show(Uri address) => address.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.SafeUnescaped);

    /// <summary>Reports whether an address has a query, such as a signature.</summary>
    /// <param name="address">Address.</param>
    /// <returns>Whether it has one.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool HasQuery(Uri address) => address.Query.Length > 1;

    /// <summary>Suggests a local file name from the path of an address.</summary>
    /// <param name="text">Typed address.</param>
    /// <returns>A safe name, or an empty string while the address has none.</returns>
    internal static string FileName(string text)
    {
        if (Read(text).Address is not { } address)
        {
            return string.Empty;
        }

        var name = address.AbsolutePath[(address.AbsolutePath.LastIndexOf('/') + 1)..];
        return name.Length == 0 ? string.Empty : LocalNames.Safe(Uri.UnescapeDataString(name));
    }

    /// <summary>Creates the address of an object in a bucket. Every character of the key keeps its meaning.</summary>
    /// <param name="bucket">Address of the bucket.</param>
    /// <param name="key">Key of the object.</param>
    /// <returns>The address.</returns>
    internal static Uri OfObject(Uri bucket, string key)
    {
        const string dot = "%2E";
        var parts = key.Split('/');
        for (var index = 0; index < parts.Length; index++)
        {
            // Dots alone would be read as a step to another folder.
            parts[index] = parts[index] is "." or ".." ? parts[index].Replace(".", dot, StringComparison.Ordinal) : Uri.EscapeDataString(parts[index]);
        }

        var options = new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true };
        return new($"{bucket.AbsoluteUri.TrimEnd('/')}/{string.Join('/', parts)}", options);
    }

    /// <summary>Reads an address or finds what is wrong with it.</summary>
    /// <param name="text">Typed text.</param>
    /// <returns>The address, or the problem.</returns>
    private static (Uri? Address, string? Problem) Read(string text)
    {
        var typed = text.Trim();
        if (RefuseText(typed) is { } reason)
        {
            return (null, reason);
        }

        var complete = typed.Contains(Separator, StringComparison.Ordinal) ? typed : $"{Uri.UriSchemeHttps}{Separator}{typed}";
        if (!Uri.TryCreate(complete, UriKind.Absolute, out var address) || address.Host.Length == 0)
        {
            return (null, "This is not a complete web address. It looks like https://example.com/data/sales.csv.");
        }

        var problem = Refuse(address);
        return (problem is null ? WithoutMark(address) : null, problem);
    }

    /// <summary>Removes the mark after #, which stays on this computer and is never part of a file.</summary>
    /// <param name="address">Address.</param>
    /// <returns>The address without a mark.</returns>
    private static Uri WithoutMark(Uri address) => address.Fragment.Length == 0 ? address : new(address.GetLeftPart(UriPartial.Query));

    /// <summary>Finds the reason that a text cannot be an address.</summary>
    /// <param name="typed">Text without spaces around it.</param>
    /// <returns>The reason, or null.</returns>
    private static string? RefuseText(string typed) => typed switch
    {
        "" => "Enter an address.",
        { Length: > LongestAddress } => "This address is too long.",
        _ when typed[0] is '/' or '\\' || Path.IsPathFullyQualified(typed) || typed.StartsWith(Uri.UriSchemeFile + Separator, StringComparison.OrdinalIgnoreCase) =>
            "This is a path on this computer. Use \"Open database or data file\" for it.",
        _ => null,
    };

    /// <summary>Finds the reason that an address is not accepted.</summary>
    /// <param name="address">Address.</param>
    /// <returns>The reason, or null.</returns>
    private static string? Refuse(Uri address) => address switch
    {
        { UserInfo.Length: > 0 } =>
            "Remove the user name and password from the address, because others could read them. For a private file, ask for a presigned address.",
        _ when address.Scheme == Uri.UriSchemeHttps => null,
        { IsLoopback: true } when address.Scheme == Uri.UriSchemeHttp => null,
        _ when address.Scheme == Uri.UriSchemeHttp =>
            "Use an address that starts with https. With http, others can read and change a file on its way, so http only works for a server on this computer.",
        { Scheme: S3 } => "Addresses that start with s3 belong to a bucket. Use \"Open from S3 storage\" for them.",
        _ => "Only addresses that start with https are accepted.",
    };
}
