// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Registers interval construction and date formatting or parsing signatures.</summary>
internal static class SqlSignaturesIntervals
{
    /// <summary>Registers the implemented interval and date text functions.</summary>
    /// <param name="registry">Native signature registry.</param>
    internal static void Register(SqlSignatureRegistry registry)
    {
        const string interval = "INTERVAL";
        const string number = "value:ANY";
        const string format = "format:VARCHAR";
        const string text = "text:VARCHAR";
        registry.Scalar("to_millennia to_centuries to_decades to_years to_quarters to_months to_weeks to_days", interval, number);
        registry.Scalar("to_hours to_minutes to_seconds to_milliseconds to_microseconds", interval, number);
        registry.Scalar("normalized_interval", interval, "value:INTERVAL");
        registry.Scalar("strftime", "VARCHAR", "value:ANY", format);
        registry.Scalar("strftime", "VARCHAR", format, "value:ANY");
        registry.Scalar("strptime try_strptime", "ANY", text, format);
        registry.Scalar("strptime try_strptime", "ANY", text, "formats:VARCHAR[]");
    }
}
