// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Links;

namespace ReactiveDB.UI.Features.Links;

/// <summary>Creates, imports and exports the certificates of this computer.</summary>
internal static class CertificateForms
{
    /// <summary>Field that chooses what happens.</summary>
    private const string ActionField = "action";

    /// <summary>File of the authority.</summary>
    private const string AuthorityField = "authority";

    /// <summary>Password of the authority.</summary>
    private const string AuthorityPasswordField = "authority-password";

    /// <summary>File of the certificate of this computer.</summary>
    private const string ServerField = "server";

    /// <summary>Password of the certificate of this computer.</summary>
    private const string ServerPasswordField = "server-password";

    /// <summary>Password of an exported file.</summary>
    private const string PasswordField = "password";

    /// <summary>File to write.</summary>
    private const string FileField = "file";

    /// <summary>Creates new certificates or takes over existing ones.</summary>
    /// <param name="scope">Database whose page shows the dialog. The certificates serve every shared database.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task ReplaceAsync(ShareScope scope)
    {
        var form = new FormSpec("Replace the certificates of this computer", "Replace", [
            FormField.Choice(
                ActionField,
                "What to do",
                new("Renew the certificate of this computer", CertificateAction.Renew),
                new("Create a new authority and a new certificate", CertificateAction.Create),
                new("Use certificates from files", CertificateAction.Import)),
            Explain(CertificateAction.Renew, "Choose this when the certificate expires soon or this computer has a new name. Every invitation continues to work."),
            Explain(CertificateAction.Create, "Choose this when somebody else may have the private keys. Every invitation of every shared database stops working, so invite the clients again."),
            Explain(CertificateAction.Import, "Choose this to use the certificates of another computer or of your company. Invitations of the present authority stop working."),
            FormField.OpenFile(AuthorityField, "Certificate authority", LinkKeyFile.KeyTypes, LinkKeyFile.CertificateTypes) with
            {
                IsRequired = true,
                IsVisible = Imports,
                Help = "A .pfx file also contains the private key, which is needed to invite clients. With a .crt file, clients can only be added by their certificates.",
            },
            FormField.Password(AuthorityPasswordField, "Password of the authority") with { IsVisible = static values => Imports(values) && LinkKeyFile.HasKey(values.Text(AuthorityField)) },
            FormField.OpenFile(ServerField, "Certificate of this computer", LinkKeyFile.KeyTypes) with
            {
                IsVisible = Imports,
                Help = "Leave empty to create one from the authority.",
            },
            FormField.Password(ServerPasswordField, "Password of the certificate") with { IsVisible = static values => Imports(values) && values.Text(ServerField).Length > 0 }])
        {
            Text = "The authority signs certificates. This computer proves its identity with one of them, and each client with another. Connected clients have to connect again.",
            Submit = async (values, _, _) =>
            {
                Replace(scope.Center.Certificates, values);
                await scope.Center.RestartAsync().ConfigureAwait(false);
            },
        };
        if (await FormDialog.ShowAsync(scope.Shell, form) is not null)
        {
            scope.Shell.Work.Report("The certificates of this computer were replaced.");
        }
    }

    /// <summary>Writes a certificate to a file.</summary>
    /// <param name="scope">Database whose page shows the dialog.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task ExportAsync(ShareScope scope)
    {
        var folder = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var form = new FormSpec("Export a certificate", "Export", [
            FormField.Choice(
                ActionField,
                "Certificate",
                new("Authority without its private key (.crt)", CertificateExport.Authority),
                new("Authority with its private key (.pfx)", CertificateExport.AuthorityKey),
                new("This computer with its private key (.pfx)", CertificateExport.ServerKey)),
            FormField.Note("Other programs need this file to recognize this computer. It contains no secret.") with { IsVisible = static values => !IsSecret(values) },
            FormField.Note("Whoever has this file and its password can act as this computer. Keep it as a backup, or to move the certificates to another computer.") with { IsVisible = IsSecret },
            FormField.Text(PasswordField, "Password of the file", LinkInvitationFile.CreatePassword()) with
            {
                IsVisible = IsSecret,
                IsRequired = true,
                Help = "Write it down. It is not stored.",
                Validate = static values => LinkInvitationFile.CheckPassword(values.Text(PasswordField)),
            },
            FormField.SaveFile(FileField, "Save as", LinkKeyFile.CertificateTypes, LinkKeyFile.KeyTypes) with
            {
                IsRequired = true,
                Suggest = values => Path.Combine(folder, values.Choice<CertificateExport>(ActionField) switch
                {
                    CertificateExport.Authority => "reactivedb-authority.crt",
                    CertificateExport.AuthorityKey => "reactivedb-authority.pfx",
                    _ => "reactivedb-computer.pfx",
                }),
            }]) { Submit = (values, _, _) => Export(scope.Center.Certificates, values) };
        if (await FormDialog.ShowAsync(scope.Shell, form) is { } submitted)
        {
            scope.Shell.Work.Report($"Exported to {submitted.Text(FileField)}");
        }
    }

    /// <summary>Describes an explanation that belongs to one choice.</summary>
    /// <param name="action">Choice.</param>
    /// <param name="text">Explanation.</param>
    /// <returns>The field.</returns>
    private static FormField Explain(CertificateAction action, string text) => FormField.Note(text) with { IsVisible = values => values.Choice<CertificateAction>(ActionField) == action };

    /// <summary>Reports whether files are used.</summary>
    /// <param name="values">Current values.</param>
    /// <returns>Whether the file fields are needed.</returns>
    private static bool Imports(FormValues values) => values.Choice<CertificateAction>(ActionField) is CertificateAction.Import;

    /// <summary>Reports whether an exported file contains a private key.</summary>
    /// <param name="values">Current values.</param>
    /// <returns>Whether it needs a password.</returns>
    private static bool IsSecret(FormValues values) => values.Choice<CertificateExport>(ActionField) is not CertificateExport.Authority;

    /// <summary>Replaces the certificates as chosen.</summary>
    /// <param name="certificates">Certificates of this computer.</param>
    /// <param name="values">Submitted values.</param>
    private static void Replace(LinkCertificates certificates, FormValues values)
    {
        switch (values.Choice<CertificateAction>(ActionField))
        {
            case CertificateAction.Renew:
            {
                certificates.Renew();
                break;
            }

            case CertificateAction.Create:
            {
                certificates.Replace();
                break;
            }

            default:
            {
                var path = values.Text(AuthorityField);
                using var authority = LinkKeyFile.HasKey(path)
                    ? LinkKeyFile.Open(path, values.Text(AuthorityPasswordField))
                    : LinkKeyFile.OpenPublic(path, "the certificate of the authority");
                using var server = values.Text(ServerField) is { Length: > 0 } file ? LinkKeyFile.Open(file, values.Text(ServerPasswordField)) : null;
                certificates.Import(authority, server);
                break;
            }
        }
    }

    /// <summary>Writes the chosen certificate.</summary>
    /// <param name="certificates">Certificates of this computer.</param>
    /// <param name="values">Submitted values.</param>
    /// <returns>Completion of the file.</returns>
    /// <exception cref="InvalidOperationException">The private key is not on this computer.</exception>
    private static Task Export(LinkCertificates certificates, FormValues values)
    {
        certificates.Ensure();
        var choice = values.Choice<CertificateExport>(ActionField);
        using var certificate = choice is CertificateExport.ServerKey ? certificates.Server()! : certificates.Authority()!;
        if (choice is not CertificateExport.Authority && !certificate.HasPrivateKey)
        {
            throw new InvalidOperationException("The private key of the authority is not on this computer. Export it where the authority was created.");
        }

        var content = choice is CertificateExport.Authority ? System.Text.Encoding.ASCII.GetBytes(certificate.ExportCertificatePem()) : LinkKeyFile.Write(certificate, values.Text(PasswordField));
        LinkFiles.WritePrivate(values.Text(FileField), content);
        return Task.CompletedTask;
    }
}
