# Interval constructors

TO_MILLENNIA, TO_CENTURIES, TO_DECADES, TO_YEARS, TO_QUARTERS and TO_MONTHS construct calendar months. TO_WEEKS and TO_DAYS construct calendar days. TO_HOURS through TO_MICROSECONDS construct elapsed microseconds.

Each function takes one argument and returns null for null input. Integer unit constructors apply the SQL BIGINT conversion before multiplying. TO_SECONDS and TO_MILLISECONDS preserve fractional values to the nearest microsecond, rounding halfway values away from zero. Overflow raises a format error.
