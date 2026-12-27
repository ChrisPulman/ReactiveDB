// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
namespace Smoke;

/// <summary>Exercises installed format packages in the full release consumer.</summary>
internal static class InterchangeChecks
{
    /// <summary>Verifies compressed reads and typed round trips.</summary>
    /// <returns>Whether every format passed.</returns>
    internal static async Task<bool> VerifyAsync() =>
        OrcCompressionChecks.Verify()
        && await DeltaHistoryChecks.VerifyAsync().ConfigureAwait(false)
        && await DeltaPartitionChecks.VerifyAsync().ConfigureAwait(false)
        && await DeltaPartitionChecks.VerifyScalarAsync().ConfigureAwait(false)
        && await LakehouseChecks.VerifyAsync().ConfigureAwait(false)
        && await OrcChecks.VerifyAsync().ConfigureAwait(false)
        && await AvroChecks.VerifyAsync().ConfigureAwait(false)
        && await IcebergChecks.VerifyAsync().ConfigureAwait(false)
        && await ExcelTemporalChecks.VerifyAsync().ConfigureAwait(false)
        && await ExcelChecks.VerifyAsync().ConfigureAwait(false);
}
#endif
