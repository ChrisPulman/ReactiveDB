# SIMILAR TO

SIMILAR TO and NOT SIMILAR TO match a regular expression against the entire input. Matching is case sensitive and culture invariant. Null operands yield SQL unknown. Percent and underscore are literal regex characters.

SELECT 'abc' SIMILAR TO '.*(b|d).*';

Matching uses bounded managed regular expressions, compatible with Native AOT. Unsupported expressions and malformed patterns are rejected.
