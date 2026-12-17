# Finite values and IEEE classifications

ISFINITE(value) returns true for finite numeric values. ISINF(value) recognizes positive and negative infinity. ISNAN(value) recognizes IEEE NaN values. All three propagate SQL nulls and can be used directly in WHERE predicates.

ISFINITE and ISINF also accept represented DATE and TIMESTAMP values. These .NET calendar values are finite. ISNAN requires a numeric input. Strings, Boolean values and incompatible temporal types raise a format error.

Mapped double and float inputs retain their IEEE classification without conversion through decimal.
