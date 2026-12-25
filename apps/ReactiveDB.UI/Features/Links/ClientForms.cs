// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography.X509Certificates;
using Avalonia.Controls;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.Platform;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Links;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Links;

/// <summary>Invites clients and changes what they can do.</summary>
internal static class ClientForms
{
    /// <summary>Name field.</summary>
    private const string NameField = "name";

    /// <summary>Field that chooses between everything and some operations.</summary>
    private const string AccessField = "access";

    /// <summary>Field with the allowed operations.</summary>
    private const string OperationsField = "operations";

    /// <summary>Address field.</summary>
    private const string AddressField = "address";

    /// <summary>Validity field.</summary>
    private const string DaysField = "days";

    /// <summary>Field that chooses the files.</summary>
    private const string FormatField = "format";

    /// <summary>Password field.</summary>
    private const string PasswordField = "password";

    /// <summary>File field.</summary>
    private const string FileField = "file";

    /// <summary>Certificate field.</summary>
    private const string CertificateField = "certificate";

    /// <summary>Position of the usual validity.</summary>
    private const int UsualValidity = 2;

    /// <summary>Offered validities in days.</summary>
    private static readonly (string Text, int Days)[] Validities = [("30 days", 30), ("90 days", 90), ("1 year", 365), ("2 years", 730)];

    /// <summary>Creates a certificate for a person or program and writes it to a file.</summary>
    /// <param name="scope">Database.</param>
    /// <returns>Completion of the dialogs.</returns>
    internal static async Task InviteAsync(ShareScope scope)
    {
        var definition = scope.Definition;
        var hosts = await Task.Run(() => LinkAddresses.Hosts(definition.OnlyThisComputer));
        var form = new FormSpec($"Invite someone to use {scope.Name}", "Create invitation", InviteFields(scope, hosts))
        {
            Text = definition.OnlyThisComputer
                ? "Only programs on this computer can connect now. Change this in the settings before you invite somebody on another computer."
                : "The invitation is one encrypted file. Send it to the person, and tell the password separately.",
            Submit = async (values, progress, token) =>
            {
                progress.Report(new("Creating the certificate"));
                List<string> addresses = [values.Text(AddressField)];
                addresses.AddRange(hosts.FindAll(host => host != addresses[0]));
                var client = new SharedClient(values.Text(NameField), string.Empty, default, default) { Allowed = Allowed(values) };
                _ = await scope.Database.InviteAsync(client, values.Choice<int>(DaysField), addresses, invitation => WriteAsync(invitation, values, token)).ConfigureAwait(false);
            },
        };
        if (await FormDialog.ShowAsync(scope.Shell, form) is { } submitted)
        {
            await ShowPasswordAsync(scope, submitted);
        }
    }

    /// <summary>Lets a client connect that already has a certificate from the authority of this computer.</summary>
    /// <param name="scope">Database.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task AddAsync(ShareScope scope)
    {
        var form = new FormSpec($"Add a client to {scope.Name}", "Add client", [
            FormField.OpenFile(CertificateField, "Certificate of the client", LinkKeyFile.CertificateTypes) with
            {
                IsRequired = true,
                Placeholder = "client.crt",
                Help = "The certificate authority of this computer must have signed it. The file must not contain the private key.",
            },
            FormField.Text(NameField, "Name") with { IsRequired = true },
            .. AccessFields(scope, null)])
        {
            Text = "Use this when the client has a certificate already, for example because it uses another database of this computer.",
            Submit = async (values, _, _) =>
            {
                using var certificate = LinkKeyFile.OpenPublic(values.Text(CertificateField), "the certificate of the client");
                var authority = scope.Center.Certificates.CheckClient(certificate);
                var client = new SharedClient(values.Text(NameField), LinkFingerprint.Of(certificate), TimeProvider.System.GetLocalNow(), certificate.NotAfter)
                {
                    Allowed = Allowed(values),
                    Authority = authority,
                };
                await scope.Database.UpdateAsync(current => current.With(client)).ConfigureAwait(false);
            },
        };
        if (await FormDialog.ShowAsync(scope.Shell, form) is { } submitted)
        {
            scope.Shell.Work.Report($"{submitted.Text(NameField)} can use {scope.Name} now.");
        }
    }

    /// <summary>Changes the name and the allowed operations of a client.</summary>
    /// <param name="scope">Database.</param>
    /// <param name="client">Client.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task ChangeAsync(ShareScope scope, SharedClient client)
    {
        var form = new FormSpec($"Access of {client.Name}", "Save", [FormField.Text(NameField, "Name", client.Name) with { IsRequired = true }, .. AccessFields(scope, client)])
        {
            Text = "The change applies to the next request of the client.",
            Submit = (values, _, _) => scope.Database.UpdateAsync(current => current.With(client with { Name = values.Text(NameField), Allowed = Allowed(values) })),
        };
        if (await FormDialog.ShowAsync(scope.Shell, form) is { } submitted)
        {
            scope.Shell.Work.Report($"The access of {submitted.Text(NameField)} was changed.");
        }
    }

    /// <summary>Withdraws or restores the access of a client.</summary>
    /// <param name="scope">Database.</param>
    /// <param name="client">Client.</param>
    /// <returns>Completion of the change.</returns>
    internal static async Task RevokeAsync(ShareScope scope, SharedClient client)
    {
        if (client.IsRevoked)
        {
            await scope.UpdateAsync($"Changing the access of {client.Name}", $"{client.Name} can use {scope.Name} again.", current => current.With(client with { IsRevoked = false }));
            return;
        }

        const string text = "Its connection closes at once, a running operation is stopped, and its invitation does not work any more. You can restore the access later.";
        if (await scope.Shell.Dialogs.ConfirmAsync($"Withdraw the access of {client.Name}?", text, "Withdraw access", true))
        {
            await scope.UpdateAsync($"Changing the access of {client.Name}", $"{client.Name} cannot use {scope.Name} any more.", current => current.With(client with { IsRevoked = true }));
        }
    }

    /// <summary>Removes a client from the list.</summary>
    /// <param name="scope">Database.</param>
    /// <param name="client">Client.</param>
    /// <returns>Completion of the change.</returns>
    internal static async Task RemoveAsync(ShareScope scope, SharedClient client)
    {
        const string text = "It cannot connect any more. To give it access again, invite it again or add its certificate.";
        if (await scope.Shell.Dialogs.ConfirmAsync($"Remove {client.Name}?", text, "Remove client", true))
        {
            await scope.UpdateAsync($"Removing {client.Name}", $"{client.Name} was removed.", current => current.Without(client));
        }
    }

    /// <summary>Describes the form of an invitation.</summary>
    /// <param name="scope">Database.</param>
    /// <param name="hosts">Addresses of this computer.</param>
    /// <returns>The fields.</returns>
    private static List<FormField> InviteFields(ShareScope scope, List<string> hosts)
    {
        var password = LinkInvitationFile.CreatePassword();
        return
        [
            FormField.Text(NameField, "Name of the person or program") with { IsRequired = true, Placeholder = "Ada" },
            .. AccessFields(scope, null),
            FormField.EditableChoice(AddressField, "Address of this computer", FormChoice.From([.. hosts])) with
            {
                Default = hosts[0],
                IsRequired = true,
                Help = $"The client connects to this address and port {scope.Definition.Port}. Enter the public name if the client is in another network.",
            },
            FormField.Choice(DaysField, "Access ends after", Array.ConvertAll(Validities, static validity => new FormChoice(validity.Text, validity.Days))) with
            {
                Default = Validities[UsualValidity].Days,
            },
            FormField.Choice(FormatField, "Files", new("One invitation file for ReactiveDB", false), new("Certificate files for other programs (.pfx and .crt)", true)),
            FormField.Text(PasswordField, "Password of the file", password) with
            {
                IsRequired = true,
                Help = "The file cannot be opened without it. It is shown once more after the invitation was created, and it is not stored.",
                Validate = static values => LinkInvitationFile.CheckPassword(values.Text(PasswordField)),
            },
            FormField.SaveFile(FileField, "Save as", LinkInvitationFile.FileType, LinkKeyFile.KeyTypes) with
            {
                IsRequired = true,
                Suggest = values => Suggest(values, scope.Name),
            },
        ];
    }

    /// <summary>Describes the fields for allowed operations.</summary>
    /// <param name="scope">Database.</param>
    /// <param name="client">Client to change, or null for a new one.</param>
    /// <returns>The fields.</returns>
    private static FormField[] AccessFields(ShareScope scope, SharedClient? client)
    {
        var choices = new List<FormChoice>();
        foreach (var operation in scope.Definition.Operations)
        {
            var isAllowed = client?.Allowed is null ? !operation.IsCommand : client.CanRun(operation.Name);
            choices.Add(new(operation.Name, Detail: operation.IsCommand ? "command" : "query", IsChecked: isAllowed));
        }

        return
        [
            FormField.Choice(AccessField, "Can use", new("Every operation, also those added later", true), new("Only the selected operations", false)) with
            {
                Default = client is null or { Allowed: null },
            },
            FormField.Columns(OperationsField, "Allowed operations", [.. choices]) with { IsVisible = static values => values[AccessField] is false },
        ];
    }

    /// <summary>Reads the allowed operations.</summary>
    /// <param name="values">Submitted values.</param>
    /// <returns>Names, or null for every operation.</returns>
    private static IReadOnlyList<string>? Allowed(FormValues values) => values[AccessField] is true ? null : values.Columns(OperationsField);

    /// <summary>Writes the files of an invitation.</summary>
    /// <param name="invitation">Invitation.</param>
    /// <param name="values">Submitted values.</param>
    /// <param name="cancellationToken">Stops writing.</param>
    /// <returns>Completion of the files.</returns>
    private static async Task WriteAsync(LinkInvitation invitation, FormValues values, CancellationToken cancellationToken)
    {
        var (path, password) = (values.Text(FileField), values.Text(PasswordField));
        if (values[FormatField] is not true)
        {
            LinkFiles.WritePrivate(path, LinkInvitationFile.Write(invitation, password));
            return;
        }

        using var certificate = LinkKeyFile.Read(invitation.Key, string.Empty);
        using var authority = X509CertificateLoader.LoadCertificate(invitation.Authority);
        LinkFiles.WritePrivate(path, LinkKeyFile.Write(certificate, password));
        var text = authority.ExportCertificatePem();
        await AtomicFile.ReplaceAsync(AuthorityPath(path), temporary => File.WriteAllTextAsync(temporary, text, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Names the file with the authority beside the certificate of a client.</summary>
    /// <param name="path">Certificate of the client.</param>
    /// <returns>The path.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string AuthorityPath(string path) => Path.Combine(Path.GetDirectoryName(path)!, $"{Path.GetFileNameWithoutExtension(path)}-authority.crt");

    /// <summary>Tells the user what to do with a new invitation.</summary>
    /// <param name="scope">Database.</param>
    /// <param name="values">Submitted values.</param>
    /// <returns>Completion of the dialog.</returns>
    private static async Task ShowPasswordAsync(ShareScope scope, FormValues values)
    {
        var (name, path, password) = (values.Text(NameField), values.Text(FileField), values.Text(PasswordField));
        var isInvitation = values[FormatField] is not true;
        var files = isInvitation ? $"Send this file to {name}:\n{path}" : $"Copy these files to the program:\n{path}\n{AuthorityPath(path)}";
        var body = new StackPanel { Spacing = Build.Gap + Build.Gap };
        body.Children.Add(Build.Text(files));
        body.Children.Add(Build.Text(isInvitation
            ? $"Tell {name} the password in another way, for example by telephone. It is not stored."
            : "The program needs this password to read the .pfx file. It is not stored."));
        var text = new SelectableTextBlock { Text = password, FontFamily = Build.Monospace, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        var copy = Build.Action("Copy password", "Copy the password to the clipboard", () => _ = scope.CopyAsync(password, nameof(password)));
        body.Children.Add(Build.Row(Build.Paint(text, TextBlock.ForegroundProperty, Palette.Text), copy));
        body.Children.Add(Build.Text(
            isInvitation
                ? $"In ReactiveDB, {name} chooses Open, then Connect to a shared database, or drops the file on the window."
                : $"The program connects to {values.Text(AddressField)}, port {scope.Definition.Port}.",
            Palette.Muted));
        _ = await scope.Shell.Dialogs.ShowAsync($"The invitation for {name} is ready", body, null, null, new DialogOptions { Start = () => copy.Focus() });
    }

    /// <summary>Suggests a file in the home folder.</summary>
    /// <param name="values">Current values.</param>
    /// <param name="database">Database name.</param>
    /// <returns>The path, or an empty string while the client has no name.</returns>
    private static string Suggest(FormValues values, string database)
    {
        if (values.Text(NameField) is not { Length: > 0 } name)
        {
            return string.Empty;
        }

        var folder = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(folder, $"{FileName($"{name} {Path.GetFileNameWithoutExtension(database)}")}{(values[FormatField] is true ? ".pfx" : LinkInvitationFile.Extension)}");
    }

    /// <summary>Creates a file name that every system accepts.</summary>
    /// <param name="text">Text.</param>
    /// <returns>The name without an extension.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string FileName(string text) => string.Create(text.Length, text, static (target, source) =>
    {
        for (var index = 0; index < target.Length; index++)
        {
            target[index] = char.IsLetterOrDigit(source[index]) || source[index] is '.' or '-' or '_' ? source[index] : '-';
        }
    });
}
