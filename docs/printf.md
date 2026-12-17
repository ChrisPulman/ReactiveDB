# Percent string formatting

`printf(template, values...)` renders SQL conversion fields. Argument positions are
one based: `printf('%2$s %1$s', 'right', 'happy')` returns `happy right`.

Supported conversions are `s`, `d`, `x`, `X`, `f`, `e`, and `E`. Width pads on
the left, `-` aligns left, and a leading zero pads numeric fields with zeroes.
Precision limits string length, sets integer digits, or sets floating point
decimal places. `%%` emits a percent sign. Braces remain literal.

Null arguments return null. Missing arguments and malformed conversions raise
format errors. Width is limited to 1,000,000 and precision to 99.
