// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Platform;

/// <summary>Registers the containing application bundle with Launch Services.</summary>
/// <param name="services">Accesses Launch Services.</param>
/// <param name="executable">The running executable, or <see langword="null"/> when it is unknown.</param>
internal sealed class MacAssociation(IMacLaunchServices services, string? executable) : IAssociationPlatform
{
    /// <inheritdoc/>
    public Task<AssociationResult> RegisterAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Register());
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<AssociationResult> UnregisterAsync(CancellationToken cancellationToken) => Task.FromResult(
        new AssociationResult(AssociationState.Unsupported, "macOS removes the .dbrx file association when you delete ReactiveDB.app."));

    /// <summary>Registers the bundle and makes it the default handler.</summary>
    /// <returns>The outcome.</returns>
    private AssociationResult Register()
    {
        if (executable is null)
        {
            return ExecutableLocator.Missing;
        }

        if (MacBundle.Find(executable) is not { } bundle)
        {
            return new(AssociationState.Unsupported, "macOS associates files only with application bundles. Create ReactiveDB.app with scripts/PackageUi.cs and start it from there.");
        }

        if (MacBundle.IsTranslocated(bundle))
        {
            return new(AssociationState.Unsupported, "Move ReactiveDB.app to the Applications folder and start it again to associate .dbrx files.");
        }

        if (services.IsDefaultHandler(MacBundle.ContentType, MacBundle.Identifier))
        {
            return new(AssociationState.AlreadyRegistered, "ReactiveDB is already the default application for .dbrx files.");
        }

        var status = services.RegisterBundle(bundle);
        if (status == 0)
        {
            status = services.SetDefaultHandler(MacBundle.ContentType, MacBundle.Identifier);
        }

        return status == 0
            ? new(AssociationState.Registered, "ReactiveDB is now the default application for .dbrx files.")
            : new(AssociationState.Failed, $"Launch Services could not associate .dbrx files (error {status}).");
    }
}
