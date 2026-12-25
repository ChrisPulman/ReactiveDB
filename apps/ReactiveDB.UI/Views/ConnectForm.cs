// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia.Controls;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views;

/// <summary>Collects the details of a server or database link.</summary>
internal sealed class ConnectForm : UserControl
{
    /// <summary>Name of the link choice.</summary>
    internal const string Link = "ReactiveDB database link";

    /// <summary>Space between fields.</summary>
    private const double FieldGap = 10;

    /// <summary>Available adapters.</summary>
    private readonly ComboBox _adapter = new() { ItemsSource = AdapterNames(), SelectedIndex = 0, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };

    /// <summary>Host name.</summary>
    private readonly TextBox _host = new() { Text = "localhost" };

    /// <summary>TCP port.</summary>
    private readonly TextBox _port = new();

    /// <summary>Initial database.</summary>
    private readonly TextBox _database = new();

    /// <summary>User name.</summary>
    private readonly TextBox _user = new();

    /// <summary>Server or certificate password.</summary>
    private readonly TextBox _password = new() { PasswordChar = '•' };

    /// <summary>Additional provider settings.</summary>
    private readonly TextBox _extra = new() { PlaceholderText = "SSL Mode=Require" };

    /// <summary>Client certificate path.</summary>
    private readonly TextBox _certificate = new() { PlaceholderText = "client.pfx" };

    /// <summary>Private authority path.</summary>
    private readonly TextBox _authority = new() { PlaceholderText = "Leave empty to use the system's trusted authorities" };

    /// <summary>Online revocation check.</summary>
    private readonly CheckBox _revocation = new() { Content = "Check certificate revocation online", IsChecked = true };

    /// <summary>Gets the selected server adapter, or null for a link.</summary>
    internal ProviderDialect? Dialect => _adapter.SelectedIndex < ProviderDialect.Servers.Count ? ProviderDialect.Servers[_adapter.SelectedIndex] : null;

    /// <summary>Creates a form, optionally filled from a recent server.</summary>
    /// <param name="recent">Recent server, or null.</param>
    /// <returns>The form.</returns>
    internal static ConnectForm Create(RecentSource? recent)
    {
        var form = new ConnectForm();
        var server = new StackPanel { Spacing = FieldGap };
        server.Children.AddRange([Build.Field("Database", form._database), Build.Field("User", form._user)]);
        var extra = Build.Field("Additional connection settings", form._extra);
        var link = new StackPanel { Spacing = FieldGap };
        link.Children.AddRange([Build.Field("Client certificate (PKCS#12 file)", form._certificate), Build.Field("Certificate authority", form._authority), form._revocation]);
        var fields = new StackPanel { Spacing = FieldGap };
        fields.Children.AddRange(
            [Build.Field("Adapter", form._adapter), Build.Field("Host", form._host), Build.Field("Port", form._port), server, link, Build.Field("Password", form._password), extra]);
        form.Content = fields;
        form._adapter.SelectionChanged += (_, _) => Arrange();
        Arrange();
        form.Fill(recent);
        return form;

        void Arrange()
        {
            var dialect = form.Dialect;
            form._port.Text = dialect?.DefaultPort.ToString(CultureInfo.InvariantCulture);
            server.IsVisible = dialect is not null;
            extra.IsVisible = dialect is not null;
            link.IsVisible = dialect is null;
        }
    }

    /// <summary>Creates a recent entry without secrets.</summary>
    /// <param name="dialect">Server adapter.</param>
    /// <param name="server">Connected server.</param>
    /// <returns>The entry.</returns>
    internal static RecentSource Recent(ProviderDialect dialect, ServerDetails server) =>
        new(dialect.Name, server.Host, server.Port, server.Database, server.User, ProviderText.WithoutSecrets(server.Extra));

    /// <summary>Reads the server fields.</summary>
    /// <returns>The details.</returns>
    internal ServerDetails Server() => new(Text(_host), Port(), Text(_database), Text(_user), _password.Text ?? string.Empty, Text(_extra));

    /// <summary>Reads the link fields.</summary>
    /// <returns>The details.</returns>
    internal LinkDetails LinkDetails() =>
        new(Text(_host), Port(), Text(_certificate), _password.Text ?? string.Empty, Text(_authority), _revocation.IsChecked is true);

    /// <summary>Lists adapter names.</summary>
    /// <returns>Servers followed by the link.</returns>
    private static List<string> AdapterNames()
    {
        var names = new List<string>();
        foreach (var dialect in ProviderDialect.Servers)
        {
            names.Add(dialect == ProviderDialect.MySql ? "MySQL or MariaDB" : dialect.Name);
        }

        names.Add(Link);
        return names;
    }

    /// <summary>Reads trimmed text.</summary>
    /// <param name="box">Input.</param>
    /// <returns>The text.</returns>
    private static string Text(TextBox box) => box.Text?.Trim() ?? string.Empty;

    /// <summary>Reads the port.</summary>
    /// <returns>A valid TCP port.</returns>
    /// <exception cref="FormatException">The text is not a port.</exception>
    private int Port() => int.TryParse(Text(_port), NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port is > 0 and <= ushort.MaxValue
        ? port
        : throw new FormatException($"Enter a port from 1 to {ushort.MaxValue}.");

    /// <summary>Fills the form from a recent server.</summary>
    /// <param name="recent">Recent server, or null.</param>
    private void Fill(RecentSource? recent)
    {
        if (recent is null)
        {
            return;
        }

        for (var index = 0; index < ProviderDialect.Servers.Count; index++)
        {
            if (ProviderDialect.Servers[index].Name == recent.Adapter)
            {
                _adapter.SelectedIndex = index;
            }
        }

        _host.Text = recent.Location;
        _port.Text = recent.Port.ToString(CultureInfo.InvariantCulture);
        _database.Text = recent.Database;
        _user.Text = recent.User;
        _extra.Text = recent.Extra;
    }
}
