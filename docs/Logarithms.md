# Logarithms, roots, and powers

`log(x)` and `log10(x)` return the base ten logarithm. `log(base,x)` uses the supplied base; `log2(x)` and `ln(x)` use base two and the natural base.

`sqrt(x)`, `cbrt(x)`, `exp(x)`, `pow(x,y)` and its alias `power(x,y)` return double precision results. Null operands produce null. Invalid real domains raise an argument error.

```sql
SELECT log(100), log(2,8), sqrt(4), cbrt(-8), power(2,3);
```

`^` and `**` are double precision power operators. They associate from left to right, bind more tightly than multiplication, and bind less tightly than unary signs. For example, `2^3^2` is 64 and `-2^2` is 4. Null operands propagate. Numeric conversion and domain checks match `power`.
