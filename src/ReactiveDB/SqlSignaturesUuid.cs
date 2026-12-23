// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Catalog signatures for built-in UUID extraction functions.</summary>
internal static class SqlSignaturesUuid
{
    /// <summary>Registers deterministic UUID operations.</summary>
    /// <param name="registry">Signature registry.</param>
    internal static void Register(SqlSignatureRegistry registry)
    {
        registry.Scalar("uuid_extract_version", "INTEGER", "uuid:UUID");
        registry.Scalar("uuid_extract_timestamp", "TIMESTAMPTZ", "uuid:UUID");
    }
}
