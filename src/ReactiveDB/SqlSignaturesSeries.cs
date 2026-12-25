// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Registers implemented sequence-producing table functions.</summary>
internal static class SqlSignaturesSeries
{
    /// <summary>Registers integral and temporal series and collection expansion signatures.</summary>
    /// <param name="registry">Shared signature registry.</param>
    internal static void Register(SqlSignatureRegistry registry)
    {
        const string table = "TABLE";
        const string series = "range generate_series";
        const string start = "start:BIGINT";
        const string stop = "stop:BIGINT";
        const string interval = "step:INTERVAL";
        registry.Table(series, table, stop);
        registry.Table(series, table, start, stop);
        registry.Table(series, table, start, stop, "step:BIGINT");
        registry.Table(series, table, "start:DATE", "stop:DATE", interval);
        registry.Table(series, table, "start:TIMESTAMP", "stop:TIMESTAMP", interval);
        registry.Table(series, table, "start:TIMESTAMP WITH TIME ZONE", "stop:TIMESTAMP WITH TIME ZONE", interval);
        registry.Table("generate_subscripts", table, "array:ANY[]", "dimension:BIGINT");
        registry.Table("repeat", table, "value:ANY", "count:BIGINT");
        registry.Table("unnest", table, "array:ANY[]");
    }
}
