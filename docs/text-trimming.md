# Text trimming

`ltrim`, `rtrim`, and `trim` remove characters from the left, right, or both edges. The optional second argument is a set of Unicode scalar values, not a substring; an empty set leaves the input unchanged. Without it, Unicode space separators are removed, while tabs and newlines remain. A null argument produces null.

For example, `trim('😀ab😀', '😀')` returns `ab` and `trim('abXba', 'ab')` returns `X`.
