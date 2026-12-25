// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using ReactiveDB.UI.Features;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Features.Transfer;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Features.Web;

/// <summary>Uses the dialogs for the web as a user does.</summary>
internal static class WebWindow
{
    /// <summary>Label of the address of a file.</summary>
    internal const string Address = "Address of the file";

    /// <summary>Label of the local folder.</summary>
    internal const string Folder = "Store in";

    /// <summary>Label of the local name.</summary>
    internal const string Name = "File name";

    /// <summary>Button that starts a download.</summary>
    internal const string Start = "Download and open";

    /// <summary>Checked window sizes.</summary>
    private static readonly (int Width, int Height)[] Sizes = [(640, 420), (1280, 860)];

    /// <summary>Opens a dialog with its command.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="command">Command.</param>
    /// <returns>Completion of the command. The dialog is open.</returns>
    internal static async Task<Task> OpenAsync(MainView view, string command)
    {
        var running = view.Shell.Commands.RunAsync(command, new(view.Shell));
        _ = await FileWindow.DialogAsync(view);
        return running;
    }

    /// <summary>Opens the form for an address, fills it in with the keyboard and starts the download.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="address">Address.</param>
    /// <param name="folder">Local folder.</param>
    /// <returns>Completion of the command, after the file has opened.</returns>
    internal static async Task<Task> DownloadAsync(MainView view, string address, string folder)
    {
        view.Shell.Settings.Update(settings => settings with { WebFolder = folder });
        var running = await OpenAsync(view, WebFeature.OpenWeb);
        Interface.Type(view, address);
        Interface.Press(view, PhysicalKey.Enter);
        return running;
    }

    /// <summary>Checks the layout of the open dialog in every size and both themes.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>Completion of the check.</returns>
    internal static async Task CheckLayoutAsync(MainView view)
    {
        foreach (var (width, height) in Sizes)
        {
            foreach (var theme in (ThemeVariant[])[ThemeVariant.Light, ThemeVariant.Dark])
            {
                Application.Current!.RequestedThemeVariant = theme;
                Interface.Resize(view, width, height);
                await Assert.That(string.Join('\n', LayoutCheck.Problems(view.Shell.Dialogs))).IsEmpty().Because($"{width}x{height} {theme}");
            }
        }
    }

    /// <summary>Reads everything that is stored on this computer about the use of the application.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>The preferences with the recent files, and the latest message.</returns>
    internal static string Stored(MainView view) =>
        $"{Encoding.UTF8.GetString(JsonSerializer.SerializeToUtf8Bytes(view.Shell.Settings.State.Value, SettingsJson.Default.Settings))}\n{view.Shell.Work.Latest.Value.Text}";

    /// <summary>Finds the control for a label of the open dialog.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="label">Label.</param>
    /// <returns>Text of the control.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string? Text(MainView view, string label) => FileWindow.Input<TextBox>(view.Shell.Dialogs, label).Text;

    /// <summary>Waits for a text in a dialog.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="text">Part of the text.</param>
    /// <returns>Completion when it is visible.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task ShowsAsync(MainView view, string text) => Interface.UntilAsync(() => FormKeys.Shows(view, text));
}
