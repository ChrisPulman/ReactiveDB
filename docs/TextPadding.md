# Text padding and translation

lpad(text,count,padding) and rpad(text,count,padding) pad to a Unicode scalar count by cycling the padding. Longer inputs are truncated on the right. Nonpositive lengths return empty text. Empty padding raises FormatException when expansion is required.

repeat(value,count) repeats a string, blob or list. Binary results are immutable blobs and list results are read-only detached lists. Nonpositive counts produce empty text.

translate(text,from,to) replaces each source character with its corresponding destination character. Excess source characters are removed. The first occurrence of a repeated source character determines its replacement.

All functions propagate null operands and preserve complete Unicode scalar values.
