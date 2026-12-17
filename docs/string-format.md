# SQL FORMAT

FORMAT(template, values...) expands automatic {} or zero-based positional {0} fields. Double braces {{ and }} emit literal braces. Mixing automatic and positional fields is invalid. Null inputs return null.

Specifications use a colon: {:04d} zero pads integers, {:.2f} rounds to two decimal places, and {:>8s}, {:<8s}, {:*^8s} align text. Decimal d, hexadecimal x/X, string s, fixed f, and scientific e/E types are supported. Scientific exponents contain at least two digits. Precision without a numeric type truncates rendered text. Invalid syntax, missing arguments, widths above one million and precision above 99 raise FormatException.

Examples: format('{1} {0}', 'world', 'hello') returns hello world; format('{{{:04d}}}', 33) returns {0033}. All formatting uses invariant culture.
