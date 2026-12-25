// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.State.Links;

namespace ReactiveDB.UI.Views.Links;

/// <summary>Shows whether a database is shared, where it can be reached and how clients recognize it.</summary>
internal sealed class ShareHeader : UserControl
{
    /// <summary>Text size of the state.</summary>
    private const double TitleSize = 15;

    /// <summary>Space around the header.</summary>
    private const double Margins = 10;

    /// <summary>Space between two values in one line.</summary>
    private const double ValueSpace = 18;

    /// <summary>Whether the database is shared.</summary>
    private readonly TextBlock _title = Build.Label(string.Empty);

    /// <summary>What the state means.</summary>
    private readonly TextBlock _detail = Build.Text(string.Empty, Palette.Muted);

    /// <summary>What needs attention.</summary>
    private readonly TextBlock _warning = Build.Text(string.Empty, Palette.Changed);

    /// <summary>Icon of the state.</summary>
    private readonly Glyph _icon = Build.Icon(Icons.Operation, Palette.Muted);

    /// <summary>Address for clients.</summary>
    private readonly TextBlock _address = Build.Label(string.Empty);

    /// <summary>Fingerprint of this computer.</summary>
    private readonly TextBlock _fingerprint = Build.Label(string.Empty);

    /// <summary>Address and fingerprint, hidden until sharing was set up.</summary>
    private readonly WrapPanel _identity = new() { ItemSpacing = ValueSpace, LineSpacing = Build.Gap };

    /// <summary>Starts or stops sharing.</summary>
    private readonly Button _toggle;

    /// <summary>Opens the settings.</summary>
    private readonly Button _settings;

    /// <summary>Copies a text and tells its name.</summary>
    private readonly Action<string, string> _copy;

    /// <summary>Complete fingerprint.</summary>
    private string _digits = string.Empty;

    /// <summary>Initializes a new instance of the <see cref="ShareHeader"/> class.</summary>
    /// <param name="toggle">Starts or stops sharing.</param>
    /// <param name="settings">Opens the settings.</param>
    /// <param name="copy">Copies a text. The second value names it.</param>
    private ShareHeader(Action toggle, Action settings, Action<string, string> copy)
    {
        _toggle = Build.Action(string.Empty, "Let clients connect, or close their connections", toggle);
        _settings = Build.Action("Settings…", "Choose who can connect, the port and when sharing starts", settings);
        _copy = copy;
    }

    /// <summary>Gets the button that starts or stops sharing.</summary>
    internal Button Toggle => _toggle;

    /// <summary>Creates the header.</summary>
    /// <param name="toggle">Starts or stops sharing.</param>
    /// <param name="settings">Opens the settings.</param>
    /// <param name="copy">Copies a text. The second value names it.</param>
    /// <returns>The header.</returns>
    internal static ShareHeader Create(Action toggle, Action settings, Action<string, string> copy)
    {
        var header = new ShareHeader(toggle, settings, copy);
        header._title.FontSize = TitleSize;
        header._title.FontWeight = FontWeight.SemiBold;
        AutomationProperties.SetLiveSetting(header._title, AutomationLiveSetting.Polite);
        header._fingerprint.FontFamily = Build.Monospace;
        header._identity.Children.Add(header.Value("Address", header._address, () => header._address.Text!));
        header._identity.Children.Add(header.Value("Fingerprint", header._fingerprint, () => LinkFingerprint.Grouped(header._digits)));

        var line = new DockPanel { HorizontalSpacing = Build.Gap };
        line.Children.Add(Build.Docked(Build.Row(header._settings, header._toggle), Dock.Right));
        line.Children.Add(Build.Docked(header._icon, Dock.Left));
        line.Children.Add(header._title);
        var texts = new StackPanel { Spacing = Build.Gap, Margin = new(Margins) };
        texts.Children.AddRange([line, header._detail, header._identity, header._warning]);
        header.Content = Build.Paint(new Border { Child = texts, BorderThickness = new(0, 0, 0, 1) }, Border.BorderBrushProperty, Palette.Line);
        return header;
    }

    /// <summary>Shows the present state.</summary>
    /// <param name="facts">Facts, or null while they are read.</param>
    /// <param name="name">Database name.</param>
    internal void Show(ShareFacts? facts, string name)
    {
        IsEnabled = facts is not null;
        if (facts is null)
        {
            _title.Text = "Reading what is shared…";
            return;
        }

        var definition = facts.Definition;
        (_title.Text, _toggle.Content) = (facts.IsRunning, definition.IsSetUp) switch
        {
            (true, _) => ($"{name} is shared", "Stop sharing"),
            (_, true) => ($"{name} is not shared now", "Start sharing"),
            _ => ($"Share {name}", "Share this database…"),
        };
        _ = Build.Paint(_icon, Glyph.FillProperty, facts.IsRunning ? Palette.Added : Palette.Muted);
        _detail.Text = Detail(facts);
        _toggle.Classes.Set(AppStyles.Accent, !facts.IsRunning);
        _settings.IsVisible = definition.IsSetUp;
        _identity.IsVisible = definition.IsSetUp;
        _address.Text = $"{facts.Hosts[0]}:{definition.Port}";
        _digits = facts.Server?.Fingerprint ?? string.Empty;
        _fingerprint.Text = LinkFingerprint.Grouped(LinkFingerprint.Short(_digits));
        ToolTip.SetTip(_fingerprint, $"The certificate of this computer is unique. Clients can compare its fingerprint:\n{LinkFingerprint.Grouped(_digits)}");
        _warning.Text = Warning(facts, TimeProvider.System.GetLocalNow());
        _warning.IsVisible = _warning.Text.Length > 0;
    }

    /// <summary>Explains the state.</summary>
    /// <param name="facts">Facts.</param>
    /// <returns>One or two sentences.</returns>
    private static string Detail(ShareFacts facts)
    {
        if (!facts.Definition.IsSetUp)
        {
            return "Other people and programs can use named queries and commands that you choose. They need an invitation from you, and they never send SQL or see the file.";
        }

        if (!facts.IsRunning)
        {
            return "Nobody can connect. The operations and clients below are kept.";
        }

        var where = facts.Definition.OnlyThisComputer ? "Only programs on this computer can connect." : "Computers in your network can connect.";
        var who = facts.Connected.Count == 0
            ? $"No client is connected now.{(facts.Definition.OnlyThisComputer ? string.Empty : $" {LinkFirewall.Hint(facts.Definition.Port)}")}"
            : $"{ShareFacts.Describe(facts.Connected)}.";
        return $"{where} {who}";
    }

    /// <summary>Selects what needs attention.</summary>
    /// <param name="facts">Facts.</param>
    /// <param name="now">Present time.</param>
    /// <returns>Advice, or an empty string.</returns>
    private static string Warning(ShareFacts facts, DateTimeOffset now)
    {
        if (!facts.Definition.IsSetUp)
        {
            return facts.Problem ?? string.Empty;
        }

        if (facts.Server is { } server && CertificateFacts.NeedsAttention(server.Expires, now))
        {
            return $"The certificate of this computer: {CertificateFacts.Validity(server.Expires, now)}. Clients cannot connect after that. Renew it under Certificates.";
        }

        if (facts.Authority is { } authority && CertificateFacts.NeedsAttention(authority.Expires, now))
        {
            return $"The certificate authority: {CertificateFacts.Validity(authority.Expires, now)}. Create a new one under Certificates, then invite the clients again.";
        }

        if (facts.IsRunning && facts.Definition.Clients.Count == 0)
        {
            return "Nobody was invited yet. Invite a person or program under Clients.";
        }

        return facts.IsStored ? string.Empty : "This database exists only in memory, so its operations and clients are forgotten when it closes.";
    }

    /// <summary>Creates a value with its label and a button that copies it.</summary>
    /// <param name="label">Label.</param>
    /// <param name="value">Value.</param>
    /// <param name="read">Reads the text to copy.</param>
    /// <returns>The line.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private StackPanel Value(string label, TextBlock value, Func<string> read) =>
        Build.Row(Build.Label(label, Palette.Muted), value, Build.Action("Copy", $"Copy: {label}", () => _copy(read(), label)));
}
