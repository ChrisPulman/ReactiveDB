// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>One granted scheme, host, port and path prefix.</summary>
/// <param name="Origin">Normalized scheme, host and port. The host has no wildcard.</param>
/// <param name="Subdomains">Whether the grant covers the subdomains of the host instead of the host.</param>
/// <param name="Prefix">Normalized path prefix.</param>
internal sealed record ExtensionEndpointPattern(Uri Origin, bool Subdomains, string Prefix)
{
    /// <summary>Host wildcard.</summary>
    private const string Wildcard = "://*.";

    /// <summary>Parses a host grant.</summary>
    /// <param name="pattern">Pattern such as <c>https://*.example.com/v1/</c>.</param>
    /// <returns>Validated grant.</returns>
    /// <exception cref="ArgumentException">The pattern is not an absolute address, or contains user information, a query, a fragment or another wildcard.</exception>
    internal static ExtensionEndpointPattern Parse(string pattern)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pattern);
        var subdomains = pattern.Contains(Wildcard, StringComparison.Ordinal);
        var text = pattern.Replace(Wildcard, "://", StringComparison.Ordinal);
        return text.Contains("://", StringComparison.Ordinal) && Uri.TryCreate(text, UriKind.Absolute, out var origin) && origin.Host.Length != 0 && !text.Contains('*')
            && origin.UserInfo.Length + origin.Query.Length + origin.Fragment.Length == 0
            ? new(origin, subdomains, origin.AbsolutePath)
            : throw new ArgumentException("An endpoint pattern requires a scheme and a host, with an optional leading host wildcard, port and path.", nameof(pattern));
    }

    /// <summary>Compares the scheme, host and port of two addresses.</summary>
    /// <param name="left">First address.</param>
    /// <param name="right">Second address.</param>
    /// <returns>Whether both have the same origin.</returns>
    internal static bool SameOrigin(Uri left, Uri right) =>
        Uri.Compare(left, right, UriComponents.SchemeAndServer | UriComponents.StrongPort, UriFormat.SafeUnescaped, StringComparison.OrdinalIgnoreCase) == 0;

    /// <summary>Checks an address against this grant.</summary>
    /// <param name="address">Absolute address.</param>
    /// <returns>Whether the grant covers the address.</returns>
    internal bool Matches(Uri address)
    {
        if (address.Scheme != Origin.Scheme || address.Port != Origin.Port || address.UserInfo.Length != 0)
        {
            return false;
        }

        var host = Subdomains
            ? address.IdnHost.EndsWith($".{Origin.IdnHost}", StringComparison.OrdinalIgnoreCase)
            : address.IdnHost.Equals(Origin.IdnHost, StringComparison.OrdinalIgnoreCase);

        // An address created without path canonicalization keeps dot segments that a server resolves after this check.
        return host && MatchesPath(address.AbsolutePath) && MatchesPath(new Uri(address.AbsoluteUri).AbsolutePath);
    }

    /// <summary>Checks the path prefix at a segment boundary.</summary>
    /// <param name="path">Normalized path.</param>
    /// <returns>Whether the prefix covers the path.</returns>
    private bool MatchesPath(string path)
    {
        if (Prefix == "/")
        {
            return true;
        }

        // A server can decode an escaped separator after this check and leave the granted prefix.
        if (path.Contains("%2f", StringComparison.OrdinalIgnoreCase) || path.Contains("%5c", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return path.StartsWith(Prefix, StringComparison.Ordinal) && (Prefix.EndsWith('/') || path.Length == Prefix.Length || path[Prefix.Length] == '/');
    }
}
