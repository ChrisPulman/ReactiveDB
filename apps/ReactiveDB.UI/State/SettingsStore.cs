// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using ReactiveDB.UI.Platform;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.State;

/// <summary>Publishes preferences and saves every change.</summary>
internal sealed class SettingsStore : IDisposable
{
    /// <summary>Settings file, or null to keep changes in memory.</summary>
    private readonly ProfileFile<Settings>? _file;

    /// <summary>Latest saved work, chained so that writes never overlap.</summary>
    private Task _saving = Task.CompletedTask;

    /// <summary>Initializes a new instance of the <see cref="SettingsStore"/> class.</summary>
    /// <param name="path">Settings file, or null to keep changes in memory.</param>
    internal SettingsStore(string? path)
    {
        Folder = Path.GetDirectoryName(path);
        _file = path is null ? null : new(path, Parse, static settings => JsonSerializer.SerializeToUtf8Bytes(settings, SettingsJson.Default.Settings));
        State = new(_file?.TryRead(out var stored) is true && stored is not null ? stored : Settings.Default);
    }

    /// <summary>Gets the per-user settings path.</summary>
    internal static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create),
        "ReactiveDB",
        "settings.json");

    /// <summary>Gets the folder of the settings file, where features keep their own files, or null when changes are only kept in memory.</summary>
    internal string? Folder { get; }

    /// <summary>Gets the current preferences and their changes.</summary>
    internal StateSignal<Settings> State { get; }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => State.Dispose();

    /// <summary>Applies a change at once and saves it in the background.</summary>
    /// <param name="change">Creates the updated preferences. It also runs in the background with the preferences of the file, which another window can have changed.</param>
    internal void Update(Func<Settings, Settings> change)
    {
        var settings = change(State.Value);
        State.Value = settings;
        if (_file is { } file)
        {
            _saving = SaveAsync(_saving, file, change, settings);
        }
    }

    /// <summary>Waits for pending writes.</summary>
    /// <returns>Completion of the latest write.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task FlushAsync() => _saving;

    /// <summary>Makes <see cref="FlushAsync"/> also wait for a file that a feature keeps beside the preferences.</summary>
    /// <param name="saving">Write of the feature.</param>
    internal void Include(Task saving) => _saving = Task.WhenAll(_saving, saving);

    /// <summary>Reads stored values one by one, so that a missing or unknown value from another version does not discard the others.</summary>
    /// <param name="json">File contents.</param>
    /// <returns>The preferences.</returns>
    /// <exception cref="JsonException">The file is not a JSON object.</exception>
    private static Settings Parse(byte[] json)
    {
        var values = JsonNode.Parse(json, null, new() { AllowDuplicateProperties = false }) as JsonObject ?? throw new JsonException();
        var defaults = JsonSerializer.SerializeToNode(Settings.Default, SettingsJson.Default.Settings)!.AsObject();
        foreach (var (name, value) in defaults)
        {
            _ = values.TryAdd(name, value?.DeepClone());
        }

        while (true)
        {
            try
            {
                return values.Deserialize(SettingsJson.Default.Settings)?.Repaired() ?? Settings.Default;
            }
            catch (JsonException error) when (PropertyName(error.Path) is var name && defaults.Remove(name, out var value))
            {
                // Each value is replaced at most once, because its default is used up.
                values[name] = value;
            }
        }
    }

    /// <summary>Finds the preference that a JSON path belongs to.</summary>
    /// <param name="path">Path such as <c>$.Layout.Width</c>.</param>
    /// <returns>The preference name, or an empty string.</returns>
    private static string PropertyName(string? path)
    {
        const string root = "$.";
        if (path?.StartsWith(root, StringComparison.Ordinal) is not true)
        {
            return string.Empty;
        }

        var name = path.AsSpan(root.Length);
        var end = name.IndexOfAny('.', '[');
        return (end < 0 ? name : name[..end]).ToString();
    }

    /// <summary>Changes the settings file after the previous write.</summary>
    /// <param name="previous">Earlier write. Its owner hears about its failure.</param>
    /// <param name="file">Settings file.</param>
    /// <param name="change">Change.</param>
    /// <param name="settings">Preferences to store when there is no file yet.</param>
    /// <returns>Completion of the write.</returns>
    private static async Task SaveAsync(Task previous, ProfileFile<Settings> file, Func<Settings, Settings> change, Settings settings)
    {
        await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        try
        {
            _ = await file.ChangeAsync(change, settings).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Preferences still apply to this run when the profile is read only.
            System.Diagnostics.Trace.TraceWarning($"Settings were not saved: {error.Message}");
        }
    }
}
