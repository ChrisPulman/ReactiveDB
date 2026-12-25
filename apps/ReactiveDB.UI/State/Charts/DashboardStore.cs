// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Json;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Platform;

namespace ReactiveDB.UI.State.Charts;

/// <summary>Keeps dashboards in files beside the preferences.</summary>
/// <param name="folder">Folder of the files, or null to keep them only in memory.</param>
internal sealed class DashboardStore(string? folder)
{
    /// <summary>Name of the first dashboard.</summary>
    internal const string FirstName = "Dashboard";

    /// <summary>Name of the folder beside the preferences.</summary>
    internal const string FolderName = "dashboards";

    /// <summary>Length of the longest names that Windows reserves.</summary>
    private const int DeviceLength = 4;

    /// <summary>Largest dashboard file.</summary>
    private const long LargestFile = 10_000_000;

    /// <summary>Known dashboards by name.</summary>
    private readonly SortedDictionary<string, Dashboard> _dashboards = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Files by dashboard, because a person can rename or copy a file.</summary>
    private readonly Dictionary<string, string> _files = NativeWords.Map<string>();

    /// <summary>Files that hold something else. They are kept under another name before a new dashboard uses their name.</summary>
    private readonly HashSet<string> _damaged = [];

    /// <summary>Last change of a file. Changes of files run one after another.</summary>
    private Task _writing = Task.CompletedTask;

    /// <summary>Read of all files, or null before the first use.</summary>
    private Task<IReadOnlyList<string>>? _loading;

    /// <summary>Occurs with its name after a dashboard changed.</summary>
    internal event EventHandler<string>? Changed;

    /// <summary>Gets the names of the dashboards in alphabetical order.</summary>
    internal IReadOnlyList<string> Names => [.. _dashboards.Keys];

    /// <summary>Gets the name of the dashboard that was used last.</summary>
    internal string Latest { get; private set; } = FirstName;

    /// <summary>Reads a dashboard file.</summary>
    /// <param name="path">File.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The dashboard.</returns>
    /// <exception cref="InvalidDataException">The file holds something else.</exception>
    internal static async Task<Dashboard> ReadAsync(string path, CancellationToken cancellationToken)
    {
        if (new FileInfo(path).Length > LargestFile)
        {
            throw new InvalidDataException("The file is too large for a dashboard.");
        }

        try
        {
            var content = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            var dashboard = JsonSerializer.Deserialize(content, DashboardJson.Default.Dashboard);
            return IsComplete(dashboard) ? dashboard.Repair() : throw new InvalidDataException("The file is not a dashboard.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The file is not a dashboard.", exception);
        }
    }

    /// <summary>Writes a dashboard file.</summary>
    /// <param name="dashboard">Dashboard.</param>
    /// <param name="path">File.</param>
    /// <param name="cancellationToken">Stops the write.</param>
    /// <returns>A task that completes when the file is written.</returns>
    internal static async Task WriteAsync(Dashboard dashboard, string path, CancellationToken cancellationToken) =>
        _ = await AtomicFile.WriteIfChangedAsync(path, Format(dashboard), cancellationToken).ConfigureAwait(false);

    /// <summary>Reads all dashboards once. A damaged file is left out and stays unchanged.</summary>
    /// <returns>The names of damaged files for the first caller, who tells the person about them.</returns>
    internal async Task<IReadOnlyList<string>> LoadAsync()
    {
        if (_loading is { } earlier)
        {
            _ = await earlier;
            return [];
        }

        _loading = ReadFolderAsync();
        return await _loading;
    }

    /// <summary>Waits for the files.</summary>
    /// <returns>A task that completes when every change is written or was reported as a problem by its caller.</returns>
    internal async Task FlushAsync() => await _writing.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

    /// <summary>Remembers the dashboard that was used last.</summary>
    /// <param name="name">Name.</param>
    internal void Use(string name) => Latest = name;

    /// <summary>Finds a dashboard.</summary>
    /// <param name="name">Name.</param>
    /// <returns>The dashboard, which is empty when it is new.</returns>
    internal Dashboard Find(string name) => _dashboards.TryGetValue(name, out var dashboard) ? dashboard : new(name, []);

    /// <summary>Determines whether a name is used.</summary>
    /// <param name="name">Name.</param>
    /// <returns>Whether a dashboard has this name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool Contains(string name) => _dashboards.ContainsKey(name);

    /// <summary>Shows a change that is not final, for example while the pointer moves a tile.</summary>
    /// <param name="dashboard">Dashboard.</param>
    internal void Preview(Dashboard dashboard)
    {
        _dashboards[dashboard.Name] = dashboard;
        Changed?.Invoke(this, dashboard.Name);
    }

    /// <summary>Stores a dashboard.</summary>
    /// <param name="dashboard">Dashboard.</param>
    /// <returns>A task that completes when the file is written.</returns>
    internal Task SaveAsync(Dashboard dashboard)
    {
        Preview(dashboard);
        if (folder is null)
        {
            return Task.CompletedTask;
        }

        var path = FileOf(folder, dashboard.Name);
        _files[dashboard.Name] = path;
        var isDamaged = _damaged.Remove(path);
        _writing = ChangeAsync(_writing, () =>
        {
            if (isDamaged && File.Exists(path))
            {
                File.Move(path, $"{path}.damaged", overwrite: true);
            }

            return AtomicFile.WritePrivateAsync(path, Format(dashboard), CancellationToken.None);
        });
        return _writing;
    }

    /// <summary>Removes a dashboard with its file.</summary>
    /// <param name="name">Name.</param>
    /// <returns>A task that completes when the file is removed.</returns>
    internal Task DeleteAsync(string name)
    {
        _ = _dashboards.Remove(name);
        if (Latest.Equals(name, StringComparison.OrdinalIgnoreCase))
        {
            Latest = Names is [var first, ..] ? first : FirstName;
        }

        if (folder is null)
        {
            return Task.CompletedTask;
        }

        var path = FileOf(folder, name);
        _ = _files.Remove(name);
        return _writing = ChangeAsync(_writing, () => Task.Run(() => File.Delete(path)));
    }

    /// <summary>Gives a dashboard another name. The file with the earlier name is removed after the new one is written.</summary>
    /// <param name="name">Present name.</param>
    /// <param name="other">New name.</param>
    /// <returns>A task that completes when the files are changed.</returns>
    internal async Task RenameAsync(string name, string other)
    {
        var dashboard = Find(name) with { Name = other };
        if (name.Equals(other, StringComparison.OrdinalIgnoreCase))
        {
            // The key keeps the letters of the first entry.
            _ = _dashboards.Remove(name);
            await SaveAsync(dashboard);
        }
        else
        {
            await SaveAsync(dashboard);
            await DeleteAsync(name);
        }

        Use(other);
    }

    /// <summary>Finds a name that is not used.</summary>
    /// <param name="name">Wanted name.</param>
    /// <returns>The name, with a number when it is used.</returns>
    internal string Unused(string name)
    {
        var unused = name;
        for (var number = 2; Contains(unused); number++)
        {
            unused = $"{name} {number}";
        }

        return unused;
    }

    /// <summary>Creates the content of a file.</summary>
    /// <param name="dashboard">Dashboard.</param>
    /// <returns>The content.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static byte[] Format(Dashboard dashboard) => JsonSerializer.SerializeToUtf8Bytes(dashboard, DashboardJson.Default.Dashboard);

    /// <summary>Determines whether a file contained every needed value.</summary>
    /// <param name="dashboard">Content of the file, or null.</param>
    /// <returns><see langword="false"/> without a name or with an empty tile.</returns>
    private static bool IsComplete([NotNullWhen(true)] Dashboard? dashboard)
    {
        if (dashboard is not { Name.Length: > 0, Tiles: { } tiles })
        {
            return false;
        }

        foreach (var tile in tiles)
        {
            if (tile is null)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Changes a file on a worker thread after the earlier changes.</summary>
    /// <param name="earlier">Earlier change. Its caller reports its problem.</param>
    /// <param name="change">Change.</param>
    /// <returns>A task that completes with the change.</returns>
    private static async Task ChangeAsync(Task earlier, Func<Task> change)
    {
        await earlier.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ForceYielding);
        await change().ConfigureAwait(false);
    }

    /// <summary>Creates the name of a file that is valid on every system.</summary>
    /// <param name="name">Name of a dashboard.</param>
    /// <returns>The name without an extension and with a code for each sign that a system does not allow. Letters of every script stay readable and short.</returns>
    private static string FileName(string name)
    {
        var text = new StringBuilder();
        foreach (var letter in name.ToLowerInvariant())
        {
            var isAllowed = char.IsAsciiLetterOrDigit(letter) || letter is '-' or '_' || !char.IsAscii(letter);
            _ = isAllowed ? text.Append(letter) : text.Append(CultureInfo.InvariantCulture, $"%{(int)letter:X2}");
        }

        // Windows reserves short names such as "con" and "lpt1" for devices.
        _ = text.Length <= DeviceLength ? text.Append('_') : text;
        return text.ToString();
    }

    /// <summary>Finds the file of a dashboard.</summary>
    /// <param name="parent">Folder of the files.</param>
    /// <param name="name">Name.</param>
    /// <returns>The file that was read, or a new one. A person can give the file of another dashboard the same name.</returns>
    private string FileOf(string parent, string name)
    {
        if (_files.TryGetValue(name, out var known))
        {
            return known;
        }

        var file = FileName(name);
        var path = Path.Combine(parent, file + Dashboard.Extension);
        for (var number = 2; _files.ContainsValue(path); number++)
        {
            path = Path.Combine(parent, $"{file}-{number}{Dashboard.Extension}");
        }

        return path;
    }

    /// <summary>Reads the files of the folder.</summary>
    /// <returns>The names of damaged files.</returns>
    private async Task<IReadOnlyList<string>> ReadFolderAsync()
    {
        var names = new List<string>();
        if (folder is null || !Directory.Exists(folder))
        {
            return names;
        }

        var newest = DateTime.MinValue;
        foreach (var path in Directory.EnumerateFiles(folder, $"*{Dashboard.Extension}"))
        {
            try
            {
                var dashboard = await Task.Run(() => ReadAsync(path, CancellationToken.None));

                // A copied file holds the name of the first one.
                dashboard = dashboard with { Name = Unused(dashboard.Name) };
                _dashboards[dashboard.Name] = dashboard;
                _files[dashboard.Name] = path;
                var written = File.GetLastWriteTimeUtc(path);
                (newest, Latest) = written > newest ? (written, dashboard.Name) : (newest, Latest);
            }
            catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                _ = _damaged.Add(path);
                names.Add(Path.GetFileName(path));
            }
        }

        return names;
    }
}
