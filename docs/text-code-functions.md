# Unicode code points and graphemes

`ASCII(text)`, `UNICODE(text)`, and `ORD(text)` return the first Unicode scalar value. For an empty string, `ASCII` returns zero and `UNICODE` and `ORD` return -1. `CHR(number)` converts a Unicode scalar value to text and rejects values outside the scalar range. `LENGTH_GRAPHEME(text)` counts extended grapheme clusters, so a combining sequence or emoji joined with a zero-width joiner counts as one. Each function accepts one argument and propagates SQL null.
