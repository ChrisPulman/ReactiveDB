// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Web;

/// <summary>A file on a web server that the user has asked for.</summary>
/// <param name="Address">Accepted address.</param>
/// <param name="Manifest">Address of the manifest of a published file, or null for any other file.</param>
/// <param name="Limit">Largest accepted size in bytes.</param>
internal sealed record WebSource(Uri Address, Uri? Manifest, long Limit)
{
    /// <summary>Writes the place without its query, which can be a signature.</summary>
    /// <returns>Protocol, server and path.</returns>
    public override string ToString() => WebAddress.Show(Address);

    /// <summary>Asks for the current version of the file. Its content is read later, in parts.</summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The version.</returns>
    /// <exception cref="InputException">The file cannot be used. The message tells why.</exception>
    internal async Task<HttpObject> OpenAsync(CancellationToken cancellationToken)
    {
        try
        {
            return Manifest is null
                ? await HttpObject.OpenAsync(Address, Limit, cancellationToken).ConfigureAwait(false)
                : await HttpObject.OpenPublishedAsync(Address, Manifest, Limit, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            throw new InputException(Manifest is null
                ? await WebTrouble.OfFileAsync(Address, Limit, cancellationToken).ConfigureAwait(false)
                : await WebTrouble.OfPublicationAsync(Address, Manifest, Limit, cancellationToken).ConfigureAwait(false));
        }
    }
}
