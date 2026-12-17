# Parsing dates and timestamps

strptime(text,format) parses invariant date or clock text to a timestamp. Supply a list of formats to try them in order. try_strptime returns null when valid layouts do not match the input. Null text or formats return null. Invalid layouts, argument types and empty format lists raise FormatException.

Supported fields include %Y/%y years, %m months, %d days, %H/%I hours, %M minutes, %S seconds, %p AM/PM, %a/%A weekdays, %b/%B/%h month names, %g milliseconds, %f microseconds and literal %%. Composite forms include %x, %T, %X and %c. The %- modifier accepts unpadded day/month/clock fields.

Missing years default to 1900. Two-digit years use 1969 through 2068. Parsing uses an isolated invariant calendar and does not consult the current culture or timezone.

%n is supported only as the final field. Nine fractional digits are truncated to the seven digits representable by DateTime. Escaped %%n remains literal text. ISO week dates, day-of-year layouts and timezone directives are not yet supported.

Each bound expression retains two translated formats in a thread-safe cache. Changing layouts replace the older entry without retaining an unbounded set.
