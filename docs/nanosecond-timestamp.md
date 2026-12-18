# Nanosecond timestamps

NanosecondTimestamp preserves Int128 nanoseconds and an explicit clock interpretation. IsAdjustedToUtc means UTC; false means a naive wall clock without any timezone assumption. FromDateTimeOffset creates a UTC instant. FromLocalDateTime accepts DateOnly and TimeOnly as a naive wall clock. TryGetDateTimeOffset and TryGetLocalDateTime succeed only for the matching clock interpretation and exact ticks within the DateTime range.

FromEpochMicroseconds uses checked multiplication. ToEpochMicroseconds floors pre-epoch fractions. FromJulianDay and ToJulianDay use nonnegative signed 32-bit Julian days and nanoseconds since midnight, preserving dates such as year 290000. Invalid components and unrepresentable output days throw.
