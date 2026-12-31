// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Authorizes the network addresses that the host granted to extensions. It does not open connections.</summary>
[System.Diagnostics.DebuggerDisplay("Patterns = {_patterns.Length}")]
public sealed class ExtensionEndpointAccess
{
    /// <summary>Extension identity for errors.</summary>
    private readonly string _extension;

    /// <summary>Granted patterns.</summary>
    private readonly ImmutableArray<ExtensionEndpointPattern> _patterns;

    /// <summary>Initializes a new instance of the <see cref="ExtensionEndpointAccess"/> class.</summary>
    /// <param name="extension">Extension identity.</param>
    /// <param name="policy">Host grants.</param>
    internal ExtensionEndpointAccess(string extension, ExtensionHostPolicy policy)
    {
        _extension = extension;
        _patterns = policy.Endpoints;
    }

    /// <summary>Checks an address before a request.</summary>
    /// <param name="address">Absolute request address.</param>
    /// <returns>The same address.</returns>
    /// <exception cref="ExtensionException">No granted pattern covers the address. The error does not contain the address.</exception>
    public Uri Authorize(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (address.IsAbsoluteUri)
        {
            foreach (var pattern in _patterns)
            {
                if (pattern.Matches(address))
                {
                    return address;
                }
            }
        }

        throw Denied("The host policy does not grant this endpoint.");
    }

    /// <summary>Checks a redirect before the next request. Disable automatic redirects in the client and call this method for each one.</summary>
    /// <param name="source">Address that returned the redirect.</param>
    /// <param name="target">Redirect address, absolute or relative to the source.</param>
    /// <param name="carriesCredentials">Whether the next request would send credentials.</param>
    /// <returns>Absolute address of the next request.</returns>
    /// <exception cref="ExtensionException">An address is not granted, or credentials would reach another scheme, host or port.</exception>
    public Uri AuthorizeRedirect(Uri source, Uri target, bool carriesCredentials)
    {
        ArgumentNullException.ThrowIfNull(target);
        var next = Authorize(new(Authorize(source), target));
        return carriesCredentials && !ExtensionEndpointPattern.SameOrigin(source, next)
            ? throw Denied("Credentials cannot be sent to another scheme, host or port.")
            : next;
    }

    /// <summary>Creates a refusal.</summary>
    /// <param name="detail">Reason without the address.</param>
    /// <returns>Refusal.</returns>
    private ExtensionException Denied(string detail) => new(ExtensionErrorCode.EndpointDenied, _extension, ExtensionPhase.Execution, detail);
}
