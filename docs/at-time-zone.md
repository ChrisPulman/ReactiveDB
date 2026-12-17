# AT TIME ZONE

The infix expression `timestamp AT TIME ZONE zone` uses the same conversion as `timezone(zone, timestamp)`. A wall timestamp becomes an absolute instant; an instant becomes a wall timestamp. Chained zones apply from left to right. Null operands return null and invalid named zones or operand types raise a format error. Parentheses group zone expressions.
