// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography.X509Certificates;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Features.Links;

/// <summary>Describes and reads the form for a connection to a shared database.</summary>
internal static class LinkForm
{
    /// <summary>Password field.</summary>
    internal const string PasswordField = "password";

    /// <summary>Field that chooses what the user has received.</summary>
    private const string KindField = "kind";

    /// <summary>Invitation field.</summary>
    private const string InvitationField = "invitation";

    /// <summary>Address field for an invitation.</summary>
    private const string AddressField = "address";

    /// <summary>Host field for certificate files.</summary>
    private const string HostField = "host";

    /// <summary>Port field for certificate files.</summary>
    private const string PortField = "port";

    /// <summary>Client certificate field.</summary>
    private const string CertificateField = "certificate";

    /// <summary>Authority field.</summary>
    private const string AuthorityField = "authority";

    /// <summary>Revocation field.</summary>
    private const string RevocationField = "revocation";

    /// <summary>Field that stores the connection.</summary>
    private const string RememberField = "remember";

    /// <summary>Describes the fields.</summary>
    /// <param name="path">Invitation, or an empty string.</param>
    /// <returns>The fields.</returns>
    internal static FormField[] Fields(string path) =>
    [
        FormField.Choice(KindField, "What you have received", new("An invitation file (.rdblink)", false), new("Separate certificate files", true)),
        FormField.OpenFile(InvitationField, "Invitation file", LinkInvitationFile.FileType) with { IsVisible = static values => !UsesFiles(values), IsRequired = true, Default = path },
        FormField.Text(HostField, "Host") with { IsVisible = UsesFiles, IsRequired = true, Placeholder = "server.example.com" },
        FormField.Number(PortField, "Port", LinkAddresses.DefaultPort) with { IsVisible = UsesFiles, IsRequired = true, IsWhole = true, Minimum = 1, Maximum = ushort.MaxValue },
        FormField.OpenFile(CertificateField, "Your certificate", LinkKeyFile.KeyTypes) with { IsVisible = UsesFiles, IsRequired = true, Placeholder = "client.pfx" },
        FormField.OpenFile(AuthorityField, "Certificate authority", LinkKeyFile.CertificateTypes) with
        {
            IsVisible = UsesFiles,
            Help = "Leave empty to use the authorities that this computer trusts.",
        },
        FormField.Check(RevocationField, "Check online if the certificate of the server was revoked") with { IsVisible = UsesFiles },
        FormField.Password(PasswordField, "Password of the file") with { Help = "You receive it from the owner of the database. It is not stored." },
        FormField.Text(AddressField, "Other address") with
        {
            IsVisible = static values => !UsesFiles(values),
            Placeholder = $"server.example.com:{LinkAddresses.DefaultPort}",
            Help = "Leave empty to use the address in the invitation.",
        },
        FormField.Check(RememberField, "Remember this connection on this computer", true) with { Help = "Your certificate is stored where only you can read it." },
    ];

    /// <summary>Reports whether the connection has to be stored.</summary>
    /// <param name="values">Submitted values.</param>
    /// <returns>Whether the user selected it.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsRemembered(FormValues values) => values.Flag(RememberField);

    /// <summary>Reads the invitation, or creates one from separate files.</summary>
    /// <param name="values">Submitted values.</param>
    /// <returns>The invitation.</returns>
    internal static LinkInvitation Open(FormValues values)
    {
        if (!UsesFiles(values))
        {
            var invitation = LinkInvitationFile.Read(values.Text(InvitationField), values.Text(PasswordField));
            return values.Text(AddressField) is { Length: > 0 } address ? Move(invitation, address) : invitation;
        }

        var host = values.Text(HostField);
        using var identity = LinkIdentity.Load(new(host, 0, values.Text(CertificateField), values.Text(PasswordField), values.Text(AuthorityField), false));
        var certificate = identity.Certificate;
        return new(
            host,
            certificate.GetNameInfo(X509NameType.SimpleName, false),
            [host],
            (int)values.Whole(PortField),
            string.Empty,
            string.Empty,
            identity.Authorities?[0].RawData ?? [],
            LinkKeyFile.Write(certificate, string.Empty),
            certificate.NotAfter) { CheckRevocation = values.Flag(RevocationField) };
    }

    /// <summary>Checks a connection.</summary>
    /// <param name="invitation">Invitation.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    /// <returns>What was found.</returns>
    internal static async Task<string> TryAsync(LinkInvitation invitation, CancellationToken cancellationToken)
    {
        using var connection = new LinkConnection(invitation.Target, invitation.Identity());
        var fingerprint = await connection.IdentifyAsync(cancellationToken).ConfigureAwait(false);
        var operations = await connection.ListAsync(cancellationToken).ConfigureAwait(false);
        var offered = operations is null ? "The server does not list its operations." : $"You can use {StatusText.Count(operations.Length, "operation")}.";
        var identity = fingerprint == invitation.Fingerprint ? "It has the certificate from your invitation." : $"Its certificate has the fingerprint {LinkFingerprint.Grouped(fingerprint)}.";
        return $"Connected to {invitation.Name} as {invitation.Client}. {offered} The server proved its identity. {identity} Your access ends on {invitation.Expires.LocalDateTime:yyyy-MM-dd}.";
    }

    /// <summary>Reports whether the user has separate certificate files.</summary>
    /// <param name="values">Current values.</param>
    /// <returns>Whether their fields are needed.</returns>
    private static bool UsesFiles(FormValues values) => values[KindField] is true;

    /// <summary>Uses another address than the invitation. The identity of the server is still verified.</summary>
    /// <param name="invitation">Invitation.</param>
    /// <param name="address">Host, optionally followed by a colon and a port. IPv6 addresses with a port stand in brackets.</param>
    /// <returns>The changed invitation.</returns>
    private static LinkInvitation Move(LinkInvitation invitation, string address) =>
        Uri.TryCreate($"tcp://{address}", UriKind.Absolute, out var place) && place.Host.Length > 0
            ? invitation with { Hosts = [place.DnsSafeHost], Port = place.Port < 0 ? invitation.Port : place.Port }
            : invitation with { Hosts = [address] };
}
