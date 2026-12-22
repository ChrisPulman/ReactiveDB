# BIGNUM digit limits

`bignum_max_digits` sets the maximum number of decimal digits for new `BIGNUM` conversions and checked calculations. The default is 100,000 digits. Choose an integer from 1 through 100,000 inclusive.

```sql
SET bignum_max_digits = 1000;
SELECT current_setting('bignum_max_digits'); -- 1000 (integer)
SET bignum_max_digits TO 500;
RESET bignum_max_digits;                     -- restore the default
```

The setting belongs to the database handle and is not persisted. Set it again when opening a new handle. A query captures the setting when the query is created, so later changes affect only new queries.

For decimal text converted to `BIGNUM`, leading zeros count toward the limit. An optional sign is excluded. For example, with a limit of three digits, `'-001'::BIGNUM` is accepted, while `'0001'::BIGNUM` exceeds the limit. Checked calculations are also subject to the limit on their results.

```sql
SET bignum_max_digits = 3;
SELECT '-001'::BIGNUM;               -- accepted
SELECT TRY_CAST('0001' AS BIGNUM);    -- NULL (four digits)
SELECT '99'::BIGNUM + 1;             -- 100
RESET bignum_max_digits;
```

Lowering the limit does not make already stored values unreadable. It applies when converting new values and performing checked calculations. A calculation involving an existing value can still exceed the current limit.
