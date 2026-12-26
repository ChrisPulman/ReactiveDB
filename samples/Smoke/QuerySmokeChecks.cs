// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Smoke;

/// <summary>Exercises SQL projections and catalog operations before the storage checks.</summary>
internal static class QuerySmokeChecks
{
    /// <summary>Runs the standalone checks in dependency order.</summary>
    /// <returns>Completion of the query smoke checks.</returns>
    /// <exception cref="InvalidOperationException">A projection returned an unexpected value.</exception>
    internal static async Task VerifyAsync()
    {
        if (!await VariantChecks.VerifyAsync().ConfigureAwait(false)
            || !await JsonSchemaChecks.VerifyAsync().ConfigureAwait(false))
        {
            throw new InvalidOperationException("VARIANT or JSON projection failed.");
        }

        await PatternChecks.VerifyAsync().ConfigureAwait(false);

        await JoinPolicyChecks.VerifyAsync().ConfigureAwait(false);

        await ApplicationExtensionChecks.VerifyAsync().ConfigureAwait(false);

        await ExtensionCodecChecks.VerifyAsync().ConfigureAwait(false);

        await ApplicationAggregateChecks.VerifyAsync().ConfigureAwait(false);

        await ComputedSecondaryChecks.VerifyAsync().ConfigureAwait(false);

        await StorageInspectionChecks.VerifyAsync().ConfigureAwait(false);

        await WindowDistanceChecks.VerifyAsync().ConfigureAwait(false);

        await ParquetCollectionIdChecks.VerifyAsync().ConfigureAwait(false);

        await CsvRejectChecks.VerifyAsync().ConfigureAwait(false);

        await CatalogDiscoveryChecks.RunAsync(CancellationToken.None).ConfigureAwait(false);
    }
}
