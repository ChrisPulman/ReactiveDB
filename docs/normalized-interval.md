# Explicit interval normalization

Use normalized_interval(i) to carry elapsed 24-hour days into days and groups of 30 days into months. Remainders are nonnegative, so -45 days becomes -2 months and 15 days. NULL propagates; invalid arguments fail. At component bounds, excess months borrow back into days, and excess days borrow into microseconds; an unrepresentable elapsed remainder saturates.

Normalization is explicit: adding normalized 30 days to January 31, 2024 reaches February 29, while adding the original days reaches March 1.
