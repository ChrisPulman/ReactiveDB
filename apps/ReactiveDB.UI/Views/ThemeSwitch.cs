// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using ReactiveDB.UI.State;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Views;

/// <summary>Three adjacent buttons that change the theme immediately.</summary>
internal sealed class ThemeSwitch : UserControl, IDisposable
{
    /// <summary>Button for each choice.</summary>
    private readonly Dictionary<ThemeChoice, ToggleButton> _buttons = [];

    /// <summary>Follows preferences changed elsewhere.</summary>
    private IDisposable? _subscription;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _subscription?.Dispose();

    /// <summary>Creates the switch.</summary>
    /// <param name="settings">Preferences to change.</param>
    /// <returns>The control.</returns>
    internal static ThemeSwitch Create(SettingsStore settings)
    {
        var view = new ThemeSwitch();
        var panel = Build.Row();
        panel.Spacing = 1;
        AddButton(ThemeChoice.System, Icons.System, "Follow the system theme");
        AddButton(ThemeChoice.Light, Icons.Light, "Light theme");
        AddButton(ThemeChoice.Dark, Icons.Dark, "Dark theme");
        view.Content = panel;
        view._subscription = settings.State.Subscribe(view.Show);
        return view;

        void AddButton(ThemeChoice choice, Geometry icon, string name)
        {
            var button = new ToggleButton { Content = Build.Icon(icon), Padding = new(Build.Gap) };
            AutomationProperties.SetName(button, name);
            ToolTip.SetTip(button, name);
            button.Click += (_, _) =>
            {
                settings.Update(current => current with { Theme = choice });

                // A click on the active choice must not clear its button.
                view.Show(settings.State.Value);
            };
            view._buttons.Add(choice, button);
            panel.Children.Add(button);
        }
    }

    /// <summary>Marks the active choice.</summary>
    /// <param name="settings">Current preferences.</param>
    private void Show(Settings settings)
    {
        foreach (var (choice, button) in _buttons)
        {
            var active = choice == settings.Theme;
            button.IsChecked = active;
            _ = Build.Paint((Glyph)button.Content!, Glyph.FillProperty, active ? Palette.OnAccent : Palette.Text);
        }
    }
}
