# Vector metrics

Use `array_cross_product(a,b)` for the oriented cross product of numeric three-element vectors. The result is a read-only list of three doubles. Null vectors return null. Wrong sizes and null components raise FormatException. Floating arithmetic follows IEEE 754, including infinities and NaN. `list_negative_dot_product` and `array_negative_dot_product` alias the negated inner product.


Compare equally sized numeric lists with `list_distance`, `list_cosine_similarity`, `list_cosine_distance`, `list_inner_product`, `list_dot_product` or `list_negative_inner_product`. Each also accepts the `array_` prefix.

```sql
SELECT list_distance([0,0],[3,4]) AS distance,
       array_inner_product([1,2],[3,4]) AS score;
```

The distance is 5 and the score is 11. A null vector returns null. Different dimensions and null elements raise a format error. Cosine similarity and distance are undefined for zero-length or zero-magnitude vectors and return NaN.

Use the infix operators [0,0] <-> [3,4] for Euclidean distance and [1,0] <=> [0,1] for cosine distance. They accept the same operands and propagate nulls as their corresponding functions. Both bind below numeric arithmetic and above comparisons. Parenthesize a distance before adding it to a scalar.
