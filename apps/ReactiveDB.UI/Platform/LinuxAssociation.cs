// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB.UI.Platform;

/// <summary>Installs the freedesktop.org media type, icons and desktop entry in the user's data directory.</summary>
/// <param name="locations">The user's base directories.</param>
/// <param name="tools">Rebuilds desktop caches.</param>
/// <param name="executable">The file to start, or <see langword="null"/> when it is unknown.</param>
internal sealed class LinuxAssociation(LinuxLocations locations, ILinuxDesktopTools tools, string? executable) : IAssociationPlatform
{
    /// <summary>Gets the directory holding the user's media type database.</summary>
    private string MediaDirectory => Path.Combine(locations.DataHome, "mime");

    /// <summary>Gets the directory holding the user's desktop entries.</summary>
    private string EntryDirectory => Path.Combine(locations.DataHome, "applications");

    /// <summary>Gets the icon theme directory that applications share.</summary>
    private string IconDirectory => Path.Combine(locations.DataHome, "icons", "hicolor");

    /// <summary>Gets the media type declaration.</summary>
    private string MediaFile => Path.Combine(MediaDirectory, "packages", "reactivedb.xml");

    /// <summary>Gets the desktop entry.</summary>
    private string EntryFile => Path.Combine(EntryDirectory, DesktopEntry.Id);

    /// <summary>Gets the database icon.</summary>
    private string FileIcon => Path.Combine(IconDirectory, "scalable", "mimetypes", "application-x-reactivedb.svg");

    /// <summary>Gets the application icon.</summary>
    private string ApplicationIcon => Path.Combine(IconDirectory, "scalable", "apps", "reactivedb-ui.svg");

    /// <summary>Gets the user's default application list.</summary>
    private string DefaultsFile => Path.Combine(locations.ConfigHome, "mimeapps.list");

    /// <inheritdoc/>
    public async Task<AssociationResult> RegisterAsync(CancellationToken cancellationToken)
    {
        if (executable is null)
        {
            return ExecutableLocator.Missing;
        }

        if (!DesktopEntry.CanStart(executable))
        {
            return new(AssociationState.Unsupported, "Desktop entries cannot start a program whose path contains an equals sign. Move ReactiveDB.UI to associate .dbrx files.");
        }

        var icons = await InstallIconsAsync(cancellationToken).ConfigureAwait(false);
        var media = await WriteAssetAsync(MediaFile, "reactivedb.xml", cancellationToken).ConfigureAwait(false);
        var entry = await AtomicFile
            .WriteIfChangedAsync(EntryFile, Encoding.UTF8.GetBytes(DesktopEntry.Create(executable)), cancellationToken)
            .ConfigureAwait(false);

        // A missing cache means an earlier refresh was interrupted.
        var refreshed = await RefreshAsync(
            media || !File.Exists(Path.Combine(MediaDirectory, "mime.cache")),
            entry || !File.Exists(Path.Combine(EntryDirectory, "mimeinfo.cache")),
            cancellationToken).ConfigureAwait(false);

        // The default is written last, so an interrupted registration never names an incomplete entry.
        var defaults = await EditDefaultsAsync(MimeAppsList.SetDefault, cancellationToken).ConfigureAwait(false);
        return Describe(icons || media || entry || defaults, refreshed);
    }

    /// <inheritdoc/>
    public async Task<AssociationResult> UnregisterAsync(CancellationToken cancellationToken)
    {
        if (File.Exists(DefaultsFile))
        {
            _ = await EditDefaultsAsync(MimeAppsList.RemoveDefault, cancellationToken).ConfigureAwait(false);
        }

        var entry = Delete(EntryFile);
        var media = Delete(MediaFile);
        var fileIcon = Delete(FileIcon);
        if (Delete(ApplicationIcon) || fileIcon)
        {
            InvalidateIconCache();
        }

        _ = await RefreshAsync(media, entry, cancellationToken).ConfigureAwait(false);
        return new(AssociationState.Removed, "ReactiveDB no longer handles .dbrx files.");
    }

    /// <summary>Describes a completed registration.</summary>
    /// <param name="changed">Whether any file changed.</param>
    /// <param name="refreshed">Whether every installed cache tool succeeded.</param>
    /// <returns>The outcome.</returns>
    private static AssociationResult Describe(bool changed, bool refreshed) => (changed, refreshed) switch
    {
        (_, false) => new(
            AssociationState.Registered,
            "ReactiveDB is the default application for .dbrx files, but the desktop caches could not be refreshed. Sign in again if the change is not visible."),
        (true, _) => new(AssociationState.Registered, "ReactiveDB is now the default application for .dbrx files."),
        _ => new(AssociationState.AlreadyRegistered, "ReactiveDB is already the default application for .dbrx files."),
    };

    /// <summary>Deletes a file this application installed.</summary>
    /// <param name="path">The file.</param>
    /// <returns>Whether it existed.</returns>
    private static bool Delete(string path)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        File.Delete(path);
        return true;
    }

    /// <summary>Installs an embedded resource.</summary>
    /// <param name="path">The destination.</param>
    /// <param name="resource">The resource name.</param>
    /// <param name="cancellationToken">Stops before the file is replaced.</param>
    /// <returns>Whether the file changed.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Task<bool> WriteAssetAsync(string path, string resource, CancellationToken cancellationToken) =>
        AtomicFile.WriteIfChangedAsync(path, AssociationAssets.Read(resource), cancellationToken);

    /// <summary>Installs both icons.</summary>
    /// <param name="cancellationToken">Stops before the next file is replaced.</param>
    /// <returns>Whether an icon changed.</returns>
    private async Task<bool> InstallIconsAsync(CancellationToken cancellationToken)
    {
        var file = await WriteAssetAsync(FileIcon, "reactivedb-file.svg", cancellationToken).ConfigureAwait(false);
        var application = await WriteAssetAsync(ApplicationIcon, "reactivedb.svg", cancellationToken).ConfigureAwait(false);
        if (!file && !application)
        {
            return false;
        }

        InvalidateIconCache();
        return true;
    }

    /// <summary>Updates the theme timestamp, which makes any existing icon cache stale.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void InvalidateIconCache() => Directory.SetLastWriteTimeUtc(IconDirectory, TimeProvider.System.GetUtcNow().UtcDateTime);

    /// <summary>Rebuilds the selected caches.</summary>
    /// <param name="media">Whether to rebuild the media type database.</param>
    /// <param name="entries">Whether to rebuild the desktop entry index.</param>
    /// <param name="cancellationToken">Stops the running tool.</param>
    /// <returns>Whether every installed tool succeeded.</returns>
    private async Task<bool> RefreshAsync(bool media, bool entries, CancellationToken cancellationToken)
    {
        var succeeded = !media || await tools.RefreshAsync("update-mime-database", MediaDirectory, cancellationToken).ConfigureAwait(false);
        return (!entries || await tools.RefreshAsync("update-desktop-database", EntryDirectory, cancellationToken).ConfigureAwait(false)) && succeeded;
    }

    /// <summary>Edits the user's default application list.</summary>
    /// <param name="edit">Transforms the content for a media type and desktop file identifier.</param>
    /// <param name="cancellationToken">Stops before the file is replaced.</param>
    /// <returns>Whether the file changed.</returns>
    private async Task<bool> EditDefaultsAsync(Func<string, string, string, string> edit, CancellationToken cancellationToken)
    {
        // Latin-1 maps every byte to one character, so text in any encoding survives the round trip.
        var content = File.Exists(DefaultsFile)
            ? await File.ReadAllTextAsync(DefaultsFile, Encoding.Latin1, cancellationToken).ConfigureAwait(false)
            : string.Empty;
        var edited = edit(content, DesktopEntry.MediaType, DesktopEntry.Id);
        return edited != content
            && await AtomicFile.WriteIfChangedAsync(DefaultsFile, Encoding.Latin1.GetBytes(edited), cancellationToken).ConfigureAwait(false);
    }
}
