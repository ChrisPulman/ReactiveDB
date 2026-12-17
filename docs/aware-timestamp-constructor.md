# Aware timestamp constructors

`make_timestamptz(microseconds)` constructs a UTC DateTimeOffset from the Unix epoch. Six calendar arguments use UTC; a seventh argument selects a system time zone name. Seconds round to microseconds and null arguments propagate. Invalid arguments raise FormatException.
