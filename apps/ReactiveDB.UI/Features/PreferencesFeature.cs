// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia.Input;
using ReactiveDB.UI.Platform;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Features;

/// <summary>Changes the preferences and the file association.</summary>
internal static class PreferencesFeature
{
    /// <summary>Automatic update field.</summary>
    private const string AutomaticUpdates = "automatic-updates";

    /// <summary>Theme field.</summary>
    private const string Theme = "theme";

    /// <summary>Row limit field.</summary>
    private const string RowLimit = "rows";

    /// <summary>Confirmation field.</summary>
    private const string Confirm = "confirm";

    /// <summary>Restored editors field.</summary>
    private const string Restore = "restore";

    /// <summary>Memory field.</summary>
    private const string Memory = "memory";

    /// <summary>Disk field.</summary>
    private const string Disk = "disk";

    /// <summary>Grid text size field.</summary>
    private const string GridText = "grid-text";

    /// <summary>Editor text size field.</summary>
    private const string EditorText = "editor-text";

    /// <summary>File association field.</summary>
    private const string Associate = "associate";

    /// <summary>Row limits offered by the form. Zero fetches every row.</summary>
    private static readonly int[] RowLimits = [State.Settings.DefaultRowLimit, 10_000, 100_000, 0];

    /// <summary>Registers the commands.</summary>
    /// <param name="shell">Application.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static void Register(AppShell shell) => shell.Commands.Register(
        new AppCommand(CommandIds.Settings, "Settings…", CommandGroup.Help, static target => ShowAsync(target.Shell))
        {
            Order = 1,
            Tip = "Theme, limits, text sizes and file association",
            Gesture = new(Key.OemComma, KeyModifiers.Control),
            Places = CommandPlaces.ToolsMenu,
        },
        CreateTheme("theme-system", "Use the theme of the system", "Change between light and dark together with the system", ThemeChoice.System),
        CreateTheme("theme-light", "Use the light theme", "Always use dark text on a light background", ThemeChoice.Light),
        CreateTheme("theme-dark", "Use the dark theme", "Always use light text on a dark background", ThemeChoice.Dark));

    /// <summary>Registers the file type at startup and reports anything that needs attention.</summary>
    /// <param name="shell">Application.</param>
    /// <returns>Completion of the registration.</returns>
    internal static async Task RegisterFilesAsync(AppShell shell)
    {
        if (!shell.Settings.State.Value.AssociateFiles)
        {
            return;
        }

        var result = await FileAssociation.RegisterAsync(CancellationToken.None);
        if (result.State is not AssociationState.AlreadyRegistered)
        {
            shell.Work.Report(result.Message);
        }
    }

    /// <summary>Creates a command that selects a theme.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="title">Name.</param>
    /// <param name="tip">Effect.</param>
    /// <param name="choice">Theme.</param>
    /// <returns>The command.</returns>
    private static AppCommand CreateTheme(string id, string title, string tip, ThemeChoice choice) =>
        new(id, title, CommandGroup.View, target => target.Shell.Settings.Update(current => current with { Theme = choice })) { Order = (int)choice + 1, Tip = tip };

    /// <summary>Shows the preferences and applies the changes.</summary>
    /// <param name="shell">Application.</param>
    /// <returns>Completion of the dialog.</returns>
    private static async Task ShowAsync(AppShell shell)
    {
        var before = shell.Settings.State.Value;
        if (await FormDialog.ShowAsync(shell, new("Settings", "Save", Fields(before))) is not { } values)
        {
            return;
        }

        shell.Settings.Update(current => current with
        {
            Theme = values.Choice<ThemeChoice>(Theme),
            RowLimit = values.Choice<int>(RowLimit),
            ConfirmDestructive = values.Flag(Confirm),
            RestoreEditors = values.Flag(Restore),
            ResultMemory = (int)values.Whole(Memory),
            ResultDisk = (int)values.Whole(Disk),
            GridTextSize = decimal.ToDouble(values.Number(GridText) ?? 0),
            EditorTextSize = decimal.ToDouble(values.Number(EditorText) ?? 0),
            AssociateFiles = values.Flag(Associate),
            AutomaticUpdates = values.Flag(AutomaticUpdates),
        });
        if (values.Flag(AutomaticUpdates) != before.AutomaticUpdates)
        {
            shell.Updates?.SetAutomatic(values.Flag(AutomaticUpdates));
        }

        if (values.Flag(Associate) == before.AssociateFiles)
        {
            return;
        }

        var result = await (values.Flag(Associate) ? FileAssociation.RegisterAsync(CancellationToken.None) : FileAssociation.UnregisterAsync(CancellationToken.None));
        shell.Work.Report(result.Message);
    }

    /// <summary>Describes a text size.</summary>
    /// <param name="id">Value name.</param>
    /// <param name="label">Label.</param>
    /// <param name="size">Current size.</param>
    /// <returns>The field.</returns>
    private static FormField TextSize(string id, string label, double size) =>
        FormField.Number(id, label, (decimal)size) with { Minimum = (decimal)Settings.SmallestTextSize, Maximum = (decimal)Settings.LargestTextSize, IsRequired = true };

    /// <summary>Describes the form.</summary>
    /// <param name="settings">Current preferences.</param>
    /// <returns>The fields.</returns>
    private static FormField[] Fields(Settings settings)
    {
        var limits = Array.ConvertAll(RowLimits, static limit => new FormChoice(limit == 0 ? "All rows" : limit.ToString("N0", CultureInfo.CurrentCulture), limit));
        return
        [
            FormField.Choice(Theme, "Theme", new("Same as the system", ThemeChoice.System), new("Light", ThemeChoice.Light), new("Dark", ThemeChoice.Dark)) with { Default = settings.Theme },
            TextSize(EditorText, "Text size of editors", settings.EditorTextSize),
            TextSize(GridText, "Text size of results", settings.GridTextSize),
            FormField.Heading("Queries"),
            FormField.Choice(RowLimit, "Rows fetched by a new query", limits) with { Default = settings.RowLimit, Help = "Exports always contain every row." },
            FormField.Check(Confirm, "Ask before statements that remove or overwrite many rows", settings.ConfirmDestructive),
            FormField.Check(Restore, "Show unsaved editors again when their source is opened", settings.RestoreEditors),
            FormField.Heading("Limits"),
            FormField.Number(Memory, "Memory for results (MB)", settings.ResultMemory) with
            {
                Minimum = Settings.SmallestResultMemory,
                Maximum = Settings.LargestResultLimit,
                IsWhole = true,
                IsRequired = true,
                Help = "Rows of all open results together.",
            },
            FormField.Number(Disk, "Temporary disk space for results (MB)", settings.ResultDisk) with
            {
                Minimum = 0,
                Maximum = Settings.LargestResultLimit,
                IsWhole = true,
                IsRequired = true,
            },
            FormField.Heading("Files"),
            FormField.Check(AutomaticUpdates, "Check for updates automatically", settings.AutomaticUpdates),
            FormField.Check(Associate, "Open .dbrx files with this application", settings.AssociateFiles) with { Help = "This applies to your user account only." },
        ];
    }
}
