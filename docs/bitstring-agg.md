# BITSTRING_AGG

BITSTRING_AGG(value) returns a packed SQL `BIT` value spanning observed non-null integral values. Each distinct position sets a bit. Gaps are zero. Empty inputs return null.

BITSTRING_AGG(value, minimum, maximum) uses constant inclusive integral bounds. Null bounds, reversed ranges, unrepresentable lengths and values outside the range fail. Grouping, DISTINCT and FILTER are supported.

Example: values 1 and 3 produce '101'; bounds 0 through 4 produce '01010'.
