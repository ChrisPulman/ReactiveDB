# Ordering window results

Window queries can order by source columns that are absent from the select list. Qualified source names also work. Projected aliases take precedence over bare source names.

SELECT row_number() OVER (ORDER BY i) AS n
FROM range(3) t(i)
ORDER BY i DESC;

The result contains only n, with values 3, 2, 1. Hidden keys remain outside output dictionaries. Ordering applies before LIMIT and OFFSET. DISTINCT window queries require projected ordering keys.
