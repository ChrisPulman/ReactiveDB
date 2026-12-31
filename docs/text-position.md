# Text positions and boundaries

`instr(text, search)` and `strpos(text, search)` return the one-based Unicode scalar position of the first ordinal match as `BIGINT`. `position(search IN text)` is the same function. They return zero when no match exists and one for an empty search. `prefix(text, search)` and `suffix(text, search)` test ordinal starts and ends. All four functions return null when either argument is null.

For example, `instr('a😀bc', 'b')` returns `3`, and `suffix('a😀bc', 'bc')` returns true.
