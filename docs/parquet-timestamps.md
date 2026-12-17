# Timestamp reading

INT64 timestamp annotations support milliseconds, microseconds and nanoseconds. Legacy timestamp annotations use UTC. Modern annotations preserve UTC adjustment as DateTimeKind.Utc or DateTimeKind.Unspecified for local wall-clock values. No machine timezone conversion occurs.

Nanoseconds truncate toward zero to 100 ns ticks. Values outside the CLR calendar range raise FormatException. Nulls remain null.
