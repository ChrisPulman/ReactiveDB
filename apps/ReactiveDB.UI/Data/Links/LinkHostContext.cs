// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography.X509Certificates;

namespace ReactiveDB.UI.Data.Links;

/// <summary>What the connections of one server share.</summary>
/// <param name="session">Shared database, which the server does not own.</param>
/// <param name="certificate">Identity of this computer.</param>
/// <param name="authorities">Authorities whose client certificates are accepted.</param>
/// <param name="activity">Receives every request.</param>
/// <param name="running">Limits the operations that run at the same time.</param>
internal sealed class LinkHostContext(
    IDataSession session,
    X509Certificate2 certificate,
    X509Certificate2Collection authorities,
    LinkActivity activity,
    SemaphoreSlim running) : IDisposable
{
    /// <summary>Current rules with the observations that they allow, replaced as one value.</summary>
    private volatile LinkGrants _grants = new(new([], []), new());

    /// <summary>Gets the shared database.</summary>
    internal IDataSession Session => session;

    /// <summary>Gets the identity of this computer.</summary>
    internal X509Certificate2 Certificate => certificate;

    /// <summary>Gets the accepted authorities.</summary>
    internal X509Certificate2Collection Authorities => authorities;

    /// <summary>Gets the list of requests.</summary>
    internal LinkActivity Activity => activity;

    /// <summary>Gets the limit of simultaneous operations.</summary>
    internal SemaphoreSlim Running => running;

    /// <summary>Gets the current rules with the observations that they allow. An observation must use both from one read.</summary>
    internal LinkGrants Grants => _grants;

    /// <summary>Gets or sets the operations and clients that apply to the next request.</summary>
    internal LinkRules Rules
    {
        get => _grants.Rules;
        set => _grants = new(value, new());
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        certificate.Dispose();
        foreach (var authority in authorities)
        {
            authority.Dispose();
        }

        running.Dispose();
    }
}
