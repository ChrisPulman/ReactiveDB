// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Runs every activation of one database under its host policy.</summary>
/// <param name="policy">Grants and limits.</param>
/// <param name="catalog">Reads the latest committed catalog. Only databases without described extensions omit it.</param>
internal sealed class ExtensionActivation(ExtensionHostPolicy policy, Func<DatabaseSnapshot>? catalog)
{
    /// <summary>Releases an activated extension.</summary>
    /// <param name="service">Published or staged functions.</param>
    /// <returns>Completion of the release.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static ValueTask ReleaseAsync(SqlStatementBindings service) => service.Release?.Invoke() ?? ValueTask.CompletedTask;

    /// <summary>Checks the grants, reserves the declared resources and creates the functions.</summary>
    /// <param name="entry">Registered extension.</param>
    /// <param name="token">Activation cancellation.</param>
    /// <returns>Functions for publication.</returns>
    /// <exception cref="ExtensionException">The policy refused the activation or the callback failed.</exception>
    internal async ValueTask<SqlStatementBindings> ActivateAsync(StaticExtensionDescriptor<object, SqlStatementBindings> entry, CancellationToken token)
    {
        try
        {
            if (entry.Application is { ExperimentalCapability: { } capability } && !policy.AllowExperimental)
            {
                throw SqlStatementBindings.Disabled(capability, ExtensionPhase.Activation);
            }

            return await policy.ActivateAsync(
                entry.Resources,
                entry.ConfigurationKeys,
                entry.Application?.ActivationMemoryBytes ?? 0,
                async (configuration, cancellation) =>
                {
                    if (entry.Application is not { } application)
                    {
                        return entry.Factory(entry);
                    }

                    var context = new ExtensionActivationContext(application, policy, configuration, catalog!);
                    await application.StartAsync(context, cancellation).ConfigureAwait(false);
                    return entry.Factory(context);
                },
                token).ConfigureAwait(false);
        }
        catch (ExtensionException error)
        {
            throw ExtensionException.Sanitize(error, entry.Id, ExtensionPhase.Activation);
        }
    }
}
