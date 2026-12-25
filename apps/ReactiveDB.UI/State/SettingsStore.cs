// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.State;

/// <summary>Publishes preferences and saves every change.</summary>
internal sealed class SettingsStore : IDisposable
{
    /// <summary>Settings file, or null to keep changes in memory.</summary>
    private readonly string? _path;

    /// <summary>Latest saved work, chained so that writes never overlap.</summary>
    private Task _saving = Task.CompletedTask;

    /// <summary>Initializes a new instance of the <see cref="SettingsStore"/> class.</summary>
    /// <param name="path">Settings file, or null to keep changes in memory.</param>
    internal SettingsStore(string? path)
    {
        _path = path;
        State = new(Load(path));
    }

    /// <summary>Gets the per-user settings path.</summary>
    internal static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create),
        "ReactiveDB",
        "settings.json");

    /// <summary>Gets the current preferences and their changes.</summary>
    internal StateSignal<Settings> State { get; }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => State.Dispose();

    /// <summary>Applies a change at once and saves it in the background.</summary>
    /// <param name="change">Creates the updated preferences.</param>
    internal void Update(Func<Settings, Settings> change)
    {
        var settings = change(State.Value);
        State.Value = settings;
        if (_path is not null)
        {
            _saving = SaveAsync(_saving, _path, settings);
        }
    }

    /// <summary>Waits for pending writes.</summary>
    /// <returns>Completion of the latest write.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task FlushAsync() => _saving;

    /// <summary>Reads preferences, using defaults for a missing or damaged file.</summary>
    /// <param name="path">Settings file.</param>
    /// <returns>The preferences.</returns>
    private static Settings Load(string? path)
    {
        if (path is null || !File.Exists(path))
        {
            return Settings.Default;
        }

        try
        {
            var settings = JsonSerializer.Deserialize(File.ReadAllBytes(path), SettingsJson.Default.Settings);
            return settings is { Recent: not null } ? settings : Settings.Default;
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            return Settings.Default;
        }
    }

    /// <summary>Replaces the settings file after the previous write.</summary>
    /// <param name="previous">Earlier write.</param>
    /// <param name="path">Settings file.</param>
    /// <param name="settings">Preferences to store.</param>
    /// <returns>Completion of the write.</returns>
    private static async Task SaveAsync(Task previous, string path, Settings settings)
    {
        await previous.ConfigureAwait(false);
        try
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = $"{path}.{Environment.ProcessId}.tmp";
            await File.WriteAllBytesAsync(temporary, JsonSerializer.SerializeToUtf8Bytes(settings, SettingsJson.Default.Settings)).ConfigureAwait(false);
            File.Move(temporary, path, true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Preferences still apply to this run when the profile is read only.
            System.Diagnostics.Trace.TraceWarning($"Settings were not saved: {error.Message}");
        }
    }
}
