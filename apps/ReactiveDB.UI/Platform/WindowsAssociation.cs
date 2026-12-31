// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Platform;

/// <summary>Registers a programmatic identifier for databases under HKEY_CURRENT_USER.</summary>
/// <param name="shell">Accesses the registry and Explorer.</param>
/// <param name="executable">The file to start, or <see langword="null"/> when it is unknown.</param>
/// <param name="dataDirectory">The directory that holds the extracted icon.</param>
internal sealed class WindowsAssociation(IWindowsShell shell, string? executable, string dataDirectory) : IAssociationPlatform
{
    /// <summary>The programmatic identifier.</summary>
    internal const string ProgramId = "ReactiveDB.Database";

    /// <summary>The database file extension.</summary>
    internal const string Extension = ".dbrx";

    /// <summary>The per-user class registrations.</summary>
    internal const string Classes = @"Software\Classes";

    /// <summary>The key where Windows protects the user's own selection.</summary>
    internal const string UserChoice = $@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\{Extension}\UserChoice";

    /// <summary>The extension registration.</summary>
    private const string ExtensionKey = $@"{Classes}\{Extension}";

    /// <summary>The Open With registration.</summary>
    private const string OpenWithKey = $@"{ExtensionKey}\OpenWithProgids";

    /// <summary>The Open With entries that Explorer copies after it opens a database.</summary>
    private const string ExplorerOpenWithKey = $@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\{Extension}\OpenWithProgids";

    /// <summary>The document type registration.</summary>
    private const string ProgramKey = $@"{Classes}\{ProgramId}";

    /// <summary>The command that opens a database.</summary>
    private const string CommandKey = $@"{ProgramKey}\shell\open\command";

    /// <summary>The vendor settings.</summary>
    private const string VendorKey = @"Software\ReactiveDB";

    /// <summary>The Default Apps description.</summary>
    private const string CapabilitiesKey = $@"{VendorKey}\Capabilities";

    /// <summary>The list that Default Apps reads.</summary>
    private const string ApplicationsKey = @"Software\RegisteredApplications";

    /// <summary>The application name shown by Windows.</summary>
    private const string ApplicationName = "ReactiveDB";

    /// <summary>Gets the extracted icon.</summary>
    private string IconFile => Path.Combine(dataDirectory, "reactivedb-file.ico");

    /// <inheritdoc/>
    public async Task<AssociationResult> RegisterAsync(CancellationToken cancellationToken)
    {
        if (executable is null)
        {
            return ExecutableLocator.Missing;
        }

        var changed = await AtomicFile
            .WriteIfChangedAsync(IconFile, AssociationAssets.Read("reactivedb-file.ico"), cancellationToken)
            .ConfigureAwait(false);
        foreach (var (key, name, value) in CreateValues(executable, IconFile))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (shell.Read(key, name) == value)
            {
                continue;
            }

            shell.Write(key, name, value);
            changed = true;
        }

        if (changed)
        {
            shell.NotifyChanged();
        }

        var state = changed ? AssociationState.Registered : AssociationState.AlreadyRegistered;
        return shell.Read(UserChoice, "ProgId") is { Length: > 0 } choice && choice != ProgramId
            ? new(state, "ReactiveDB is registered for .dbrx files, but you previously chose another application. Windows only lets you change that choice yourself, in Settings, Apps, Default apps.")
            : new(state, changed ? "ReactiveDB is now the default application for .dbrx files." : "ReactiveDB is already the default application for .dbrx files.");
    }

    /// <inheritdoc/>
    public Task<AssociationResult> UnregisterAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Unregister();
        return Task.FromResult(new AssociationResult(AssociationState.Removed, "ReactiveDB no longer handles .dbrx files."));
    }

    /// <summary>Lists the registration, with the extension default last so it never names an incomplete type.</summary>
    /// <param name="executable">The file to start.</param>
    /// <param name="icon">The database icon.</param>
    /// <returns>The values to write.</returns>
    internal static (string Key, string Name, string Value)[] CreateValues(string executable, string icon) =>
    [
        (ProgramKey, string.Empty, "ReactiveDB database"),
        ($@"{ProgramKey}\DefaultIcon", string.Empty, $"\"{icon}\",0"),
        (CommandKey, string.Empty, CreateCommand(executable)),
        (CapabilitiesKey, "ApplicationName", ApplicationName),
        (CapabilitiesKey, "ApplicationDescription", "Create, query and explore ReactiveDB databases and other data sources."),
        ($@"{CapabilitiesKey}\FileAssociations", Extension, ProgramId),
        (ApplicationsKey, ApplicationName, CapabilitiesKey),
        (OpenWithKey, ProgramId, string.Empty),
        (ExtensionKey, string.Empty, ProgramId),
    ];

    /// <summary>Removes the registration only when it starts this executable, so that another copy of the application keeps its own.</summary>
    internal void UnregisterOwn()
    {
        if (executable is not null && string.Equals(shell.Read(CommandKey, string.Empty), CreateCommand(executable), StringComparison.OrdinalIgnoreCase))
        {
            Unregister();
        }
    }

    /// <summary>Creates the command that opens a database.</summary>
    /// <param name="executable">The file to start.</param>
    /// <returns>The command.</returns>
    private static string CreateCommand(string executable) => $"\"{executable}\" \"%1\"";

    /// <summary>Removes every value and the icon.</summary>
    private void Unregister()
    {
        if (shell.Read(ExtensionKey, string.Empty) == ProgramId)
        {
            shell.DeleteValue(ExtensionKey, string.Empty);
        }

        shell.DeleteValue(OpenWithKey, ProgramId);
        shell.DeleteIfEmpty(OpenWithKey);
        shell.DeleteIfEmpty(ExtensionKey);
        shell.DeleteValue(ExplorerOpenWithKey, ProgramId);
        shell.DeleteTree(ProgramKey);
        shell.DeleteValue(ApplicationsKey, ApplicationName);
        shell.DeleteTree(CapabilitiesKey);
        shell.DeleteIfEmpty(VendorKey);
        if (File.Exists(IconFile))
        {
            File.Delete(IconFile);
        }

        shell.NotifyChanged();
    }
}
