// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Builds an ORC data file for Iceberg manifest tests.</summary>
internal static class IcebergOrcFixture
{
    /// <summary>Creates two rows with integer field v equal to 1 and 2.</summary>
    /// <returns>A complete ORC file.</returns>
    internal static byte[] Data()
    {
        const int integerKind = 3;
        const int rowCount = 2;
        using var stream = OrcFixture.Single(integerKind, rowCount, [0xfe, 0x02, 0x04]);
        return stream.ToArray();
    }
}
