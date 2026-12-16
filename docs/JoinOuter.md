# Outer names in join predicates

Correlated subqueries can reference an enclosing column by its bare name in an ordinary JOIN ON predicate. Local columns take precedence over enclosing names.

SELECT cutoff,
       (SELECT COUNT(*) FROM range(1) l(a)
        LEFT JOIN range(3) r(b) ON b < cutoff) AS n
FROM range(3) t(cutoff);

The predicate evaluates against candidate rows before left-join null padding. Missing names raise an argument error during binding. Each query subscription binds its own correlation state.
