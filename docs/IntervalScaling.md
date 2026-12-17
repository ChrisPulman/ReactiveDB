# Scaling intervals

Multiply an interval by a number on either side, divide an interval by a number, or use a unary minus to negate its components.

```sql
SELECT INTERVAL '2 months 4 days' * 2;
SELECT 0.5 * INTERVAL '1 day';
SELECT INTERVAL '1 month' / 2;
SELECT -(INTERVAL '1 month 2 days');
```

Integer multiplication preserves each component exactly. Fractional months are converted using 30 days per month, and fractional days become elapsed microseconds using 24 hours per day. Microseconds round to the nearest integer, with ties rounded to even. Components are not carried upward into days or months.

Null operands produce null. Division by zero, nonfinite scaling factors and results outside the interval component ranges raise an error. Division requires the interval on the left, and scaling requires a numeric operand.
