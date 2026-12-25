// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Platform;

/// <summary>Associates <c>.dbrx</c> databases with this application for the current user.</summary>
internal static class FileAssociation
{
    /// <summary>Makes this application the default handler, on a background thread and without throwing.</summary>
    /// <param name="cancellationToken">Stops before the next change.</param>
    /// <returns>The outcome.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Task<AssociationResult> RegisterAsync(CancellationToken cancellationToken) =>
        ExecuteAsync(CreatePlatform().RegisterAsync, cancellationToken);

    /// <summary>Removes the association, on a background thread and without throwing.</summary>
    /// <param name="cancellationToken">Stops before the next change.</param>
    /// <returns>The outcome.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Task<AssociationResult> UnregisterAsync(CancellationToken cancellationToken) =>
        ExecuteAsync(CreatePlatform().UnregisterAsync, cancellationToken);

    /// <summary>Runs an operation on the thread pool and converts every exception to a failed result.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="cancellationToken">Passed to the operation.</param>
    /// <returns>The outcome.</returns>
    internal static async Task<AssociationResult> ExecuteAsync(
        Func<CancellationToken, Task<AssociationResult>> operation,
        CancellationToken cancellationToken)
    {
        try
        {
            return await Task.Run(() => operation(cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return new(AssociationState.Failed, "The .dbrx file association was cancelled.");
        }
        catch (Exception error)
        {
            return new(AssociationState.Failed, $"The .dbrx file association could not be changed: {error.Message}");
        }
    }

    /// <summary>Selects the implementation for the running operating system.</summary>
    /// <returns>The implementation.</returns>
    private static IAssociationPlatform CreatePlatform()
    {
        var executable = ExecutableLocator.Find(Environment.ProcessPath, Environment.GetEnvironmentVariable);
        if (OperatingSystem.IsWindows())
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return new WindowsAssociation(new WindowsShell(), executable, Path.Combine(local, "ReactiveDB"));
        }

        if (OperatingSystem.IsLinux())
        {
            var locations = LinuxLocations.Resolve(
                Environment.GetEnvironmentVariable,
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            return new LinuxAssociation(
                locations,
                new LinuxDesktopTools(Environment.GetEnvironmentVariable("PATH")),
                executable);
        }

        return OperatingSystem.IsMacOS()
            ? new MacAssociation(new MacLaunchServices(), executable)
            : new UnsupportedAssociation();
    }
}
