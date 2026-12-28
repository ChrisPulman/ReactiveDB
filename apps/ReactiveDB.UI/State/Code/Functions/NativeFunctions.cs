// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code.Functions;

/// <summary>Describes functions of ReactiveDB, among them those that its catalog does not list. Each line has a signature, a description and an example.</summary>
internal static class NativeFunctions
{
    /// <summary>Descriptions, divided by lines that name a category.</summary>
    internal const string Text = """
        #Administration
        checkpoint([database])|Writes a checkpoint of the selected database, or of the named database.|CALL checkpoint()
        force_checkpoint([database])|Forces a checkpoint of the selected database, or of the named database.|CALL force_checkpoint()
        #Window
        row_number() -> BIGINT|Numbers the rows of a window from 1.|SELECT v, row_number() OVER (ORDER BY v) AS n FROM (VALUES (3), (1)) t(v)
        rank() -> BIGINT|Ranks rows with gaps after equal values.|SELECT v, rank() OVER (ORDER BY v) AS n FROM (VALUES (1), (1), (2)) t(v)
        dense_rank() -> BIGINT|Ranks rows without gaps after equal values.|SELECT v, dense_rank() OVER (ORDER BY v) AS n FROM (VALUES (1), (1), (2)) t(v)
        rank_dense() -> BIGINT|Ranks rows without gaps, like dense_rank.|SELECT v, rank_dense() OVER (ORDER BY v) AS n FROM (VALUES (1), (2)) t(v)
        percent_rank() -> DOUBLE|Gives the rank as a part from 0 to 1.|SELECT v, percent_rank() OVER (ORDER BY v) AS n FROM range(4) t(v)
        cume_dist() -> DOUBLE|Gives the part of rows up to the present one.|SELECT v, cume_dist() OVER (ORDER BY v) AS n FROM range(4) t(v)
        ntile(buckets) -> BIGINT|Divides the rows of a window into groups of equal size.|SELECT v, ntile(2) OVER (ORDER BY v) AS n FROM range(4) t(v)
        lag(value, offset, default) -> ANY|Returns a value from an earlier row of the window.|SELECT v, lag(v, 1, 0) OVER (ORDER BY v) AS n FROM range(4) t(v)
        lead(value, offset, default) -> ANY|Returns a value from a later row of the window.|SELECT v, lead(v) OVER (ORDER BY v) AS n FROM range(4) t(v)
        first_value(value) -> ANY|Returns the value of the first row of the frame.|SELECT v, first_value(v) OVER (ORDER BY v) AS n FROM range(4) t(v)
        last_value(value) -> ANY|Returns the value of the last row of the frame.|SELECT v, last_value(v) OVER (ORDER BY v) AS n FROM range(4) t(v)
        nth_value(value, row) -> ANY|Returns the value of a numbered row of the frame.|SELECT v, nth_value(v, 2) OVER (ORDER BY v) AS n FROM range(4) t(v)
        fill(value) -> ANY|Replaces missing values between known ones by a straight line.|SELECT v, fill(v) OVER (ORDER BY v) AS n FROM range(4) t(v)
        #Aggregate
        mean(value) -> DOUBLE|Returns the arithmetic mean, like avg.|SELECT mean(v) FROM range(4) t(v)
        count(value) -> BIGINT|Counts rows, or the values that are not null.|SELECT count(*) AS n FROM range(4) t(v)
        sum(value) -> ANY|Adds the values that are not null.|SELECT sum(v) AS n FROM range(4) t(v)
        avg(value) -> DOUBLE|Returns the mean of the values.|SELECT avg(v) AS n FROM range(4) t(v)
        min(value, count) -> ANY|Returns the smallest value. With a count, it returns that many of the smallest values as a list.|SELECT min(v) AS n, min(v, 2) AS two FROM range(4) t(v)
        max(value, count) -> ANY|Returns the largest value. With a count, it returns that many of the largest values as a list.|SELECT max(v) AS n, max(v, 2) AS two FROM range(4) t(v)
        median(value) -> ANY|Returns the middle value.|SELECT median(v) AS n FROM range(4) t(v)
        string_agg(text, separator) -> VARCHAR|Joins the texts of a group.|SELECT string_agg(v::VARCHAR, ', ') AS n FROM range(4) t(v)
        approx_count_distinct(value) -> BIGINT|Estimates how many different values exist with little memory.|SELECT approx_count_distinct(v) AS n FROM range(100) t(v)
        approx_top_k(value, k) -> ANY[]|Estimates the most frequent values with little memory.|SELECT approx_top_k(v, 2) AS n FROM (VALUES (1), (1), (2)) t(v)
        histogram(value) -> MAP|Counts how often each value, or each range of values, occurs.|SELECT histogram(v) AS n FROM (VALUES (1), (1), (2)) t(v)
        histogram_exact(value, elements) -> MAP|Counts how often the given values occur.|SELECT histogram_exact(v, [1, 2]) AS n FROM range(4) t(v)
        lttb(x, y, points) -> STRUCT[]|Selects the points that keep the shape of a line chart.|SELECT lttb(v, v * v, 3) AS n FROM range(20) t(v)
        geomean(value) -> DOUBLE|Returns the geometric mean.|SELECT geomean(v) AS n FROM (VALUES (1), (4)) t(v)
        geometric_mean(value) -> DOUBLE|Returns the geometric mean, like geomean.|SELECT geometric_mean(v) AS n FROM (VALUES (1), (4)) t(v)
        favg(value) -> DOUBLE|Returns the mean with a more exact sum.|SELECT favg(v) AS n FROM range(4) t(v)
        fsum(value) -> DOUBLE|Adds decimals with a correction for rounding.|SELECT fsum(v) AS n FROM range(4) t(v)
        kahan_sum(value) -> DOUBLE|Adds decimals with a correction for rounding, like fsum.|SELECT kahan_sum(v) AS n FROM range(4) t(v)
        sumkahan(value) -> DOUBLE|Adds decimals with a correction for rounding, like fsum.|SELECT sumkahan(v) AS n FROM range(4) t(v)
        decimal_average(value) -> DECIMAL|Returns the mean of decimal values as a decimal value.|SELECT decimal_average(v::DECIMAL(9, 2)) AS n FROM range(4) t(v)
        grouping(column) -> BIGINT|Tells which columns a row of ROLLUP or CUBE summarizes.|SELECT v, grouping(v) AS n FROM range(2) t(v) GROUP BY ROLLUP (v)
        grouping_id(column) -> BIGINT|Tells which columns a row summarizes, like grouping.|SELECT v, grouping_id(v) AS n FROM range(2) t(v) GROUP BY ROLLUP (v)
        stddev(value) -> DOUBLE|Returns the standard deviation of a sample, which tells how far the values lie from their mean.|SELECT stddev(v) AS n FROM range(4) t(v)
        stddev_samp(value) -> DOUBLE|Returns the standard deviation of a sample, like stddev.|SELECT stddev_samp(v) AS n FROM range(4) t(v)
        stddev_pop(value) -> DOUBLE|Returns the standard deviation when the rows are all there are, not a sample.|SELECT stddev_pop(v) AS n FROM range(4) t(v)
        variance(value) -> DOUBLE|Returns the variance of a sample, the square of its standard deviation.|SELECT variance(v) AS n FROM range(4) t(v)
        var_samp(value) -> DOUBLE|Returns the variance of a sample, like variance.|SELECT var_samp(v) AS n FROM range(4) t(v)
        var_sample(value) -> DOUBLE|Returns the variance of a sample, like variance.|SELECT var_sample(v) AS n FROM range(4) t(v)
        var_pop(value) -> DOUBLE|Returns the variance when the rows are all there are, not a sample.|SELECT var_pop(v) AS n FROM range(4) t(v)
        variance_pop(value) -> DOUBLE|Returns the variance of all rows, like var_pop.|SELECT variance_pop(v) AS n FROM range(4) t(v)
        sem(value) -> DOUBLE|Returns the standard error of the mean.|SELECT sem(v) AS n FROM range(4) t(v)
        skewness(value) -> DOUBLE|Tells whether the values reach further to one side of the mean. Zero means both sides are alike.|SELECT skewness(v) AS n FROM (VALUES (1), (2), (9)) t(v)
        kurtosis(value) -> DOUBLE|Tells how much of the spread comes from a few extreme values, for a sample.|SELECT kurtosis(v) AS n FROM range(9) t(v)
        kurtosis_pop(value) -> DOUBLE|Tells how much of the spread comes from a few extreme values, when the rows are all there are.|SELECT kurtosis_pop(v) AS n FROM range(9) t(v)
        entropy(value) -> DOUBLE|Returns how evenly the rows are spread over the different values, in bits.|SELECT entropy(v) AS n FROM (VALUES ('a'), ('a'), ('b')) t(v)
        mad(value) -> ANY|Returns the median distance from the median, which extreme values hardly change.|SELECT mad(v) AS n FROM (VALUES (1), (2), (9)) t(v)
        mode(value) -> ANY|Returns the most frequent value.|SELECT mode(v) AS n FROM (VALUES (1), (1), (2)) t(v)
        product(value) -> DOUBLE|Multiplies the values that are not null.|SELECT product(v) AS n FROM (VALUES (2), (3)) t(v)
        quantile(value, part) -> ANY|Returns the value below which a part of the rows lies, such as 0.9. A list of parts returns a list.|SELECT quantile(v, 0.9) AS n FROM range(100) t(v)
        quantile_disc(value, part) -> ANY|Returns an existing value below which a part of the rows lies, like quantile.|SELECT quantile_disc(v, 0.5) AS n FROM range(4) t(v)
        quantile_cont(value, part) -> ANY|Returns the point below which a part of the rows lies, calculated between two values if needed.|SELECT quantile_cont(v, [0.25, 0.75]) AS n FROM range(4) t(v)
        percentile_cont(part) WITHIN GROUP (ORDER BY value) -> ANY|Returns the point below which a part of the rows lies.|SELECT percentile_cont(0.5) WITHIN GROUP (ORDER BY v) AS n FROM range(4) t(v)
        percentile_disc(part) WITHIN GROUP (ORDER BY value) -> ANY|Returns the value below which a part of the rows lies.|SELECT percentile_disc(0.5) WITHIN GROUP (ORDER BY v) AS n FROM range(4) t(v)
        approx_quantile(value, part) -> ANY|Estimates the value below which a part of the rows lies, with little memory.|SELECT approx_quantile(v, 0.9) AS n FROM range(100) t(v)
        reservoir_quantile(value, part, sample) -> ANY|Estimates a quantile from a random sample of the rows.|SELECT reservoir_quantile(v, 0.5, 100) AS n FROM range(10) t(v)
        corr(y, x) -> DOUBLE|Returns how closely two columns follow a straight line, from -1 to 1.|SELECT corr(v * 2, v) AS n FROM range(4) t(v)
        covar_pop(y, x) -> DOUBLE|Returns how two columns vary together, when the rows are all there are.|SELECT covar_pop(v * 2, v) AS n FROM range(4) t(v)
        covar_samp(y, x) -> DOUBLE|Returns how two columns vary together in a sample.|SELECT covar_samp(v * 2, v) AS n FROM range(4) t(v)
        regr_slope(y, x) -> DOUBLE|Returns the slope of the straight line that fits the points best.|SELECT regr_slope(v * 2 + 1, v) AS n FROM range(4) t(v)
        regr_intercept(y, x) -> DOUBLE|Returns where the straight line that fits the points best crosses x = 0.|SELECT regr_intercept(v * 2 + 1, v) AS n FROM range(4) t(v)
        regr_r2(y, x) -> DOUBLE|Returns how well a straight line fits the points, from 0 to 1.|SELECT regr_r2(v * v, v) AS n FROM range(4) t(v)
        regr_count(y, x) -> BIGINT|Counts the rows in which both values are present.|SELECT regr_count(v, v) AS n FROM range(4) t(v)
        regr_avgx(y, x) -> DOUBLE|Returns the mean of the second column over the rows in which both values are present.|SELECT regr_avgx(v * 2, v) AS n FROM range(4) t(v)
        regr_avgy(y, x) -> DOUBLE|Returns the mean of the first column over the rows in which both values are present.|SELECT regr_avgy(v * 2, v) AS n FROM range(4) t(v)
        regr_sxx(y, x) -> DOUBLE|Returns the sum of the squared distances of x from its mean.|SELECT regr_sxx(v * 2, v) AS n FROM range(4) t(v)
        regr_syy(y, x) -> DOUBLE|Returns the sum of the squared distances of y from its mean.|SELECT regr_syy(v * 2, v) AS n FROM range(4) t(v)
        regr_sxy(y, x) -> DOUBLE|Returns the sum of the products of both distances from the means.|SELECT regr_sxy(v * 2, v) AS n FROM range(4) t(v)
        weighted_avg(value, weight) -> ANY|Returns the mean of values that count differently.|SELECT weighted_avg(v, v) AS n FROM range(4) t(v)
        wavg(value, weight) -> ANY|Returns the mean of values that count differently, like weighted_avg.|SELECT wavg(v, v) AS n FROM range(4) t(v)
        sum_no_overflow(value) -> ANY|Adds integers whose sum is known to fit into the type.|SELECT sum_no_overflow(v) AS n FROM range(4) t(v)
        count_if(condition) -> BIGINT|Counts the rows for which a condition is true.|SELECT count_if(v > 1) AS n FROM range(4) t(v)
        bool_and(condition) -> BOOLEAN|Tells whether a condition is true for every row.|SELECT bool_and(v >= 0) AS n FROM range(4) t(v)
        bool_or(condition) -> BOOLEAN|Tells whether a condition is true for at least one row.|SELECT bool_or(v > 2) AS n FROM range(4) t(v)
        bit_and(value) -> ANY|Combines the bits that all integers have.|SELECT bit_and(v) AS n FROM (VALUES (6), (3)) t(v)
        bit_or(value) -> ANY|Combines the bits that any of the integers has.|SELECT bit_or(v) AS n FROM (VALUES (6), (3)) t(v)
        bit_xor(value) -> ANY|Combines the bits that an odd number of the integers has.|SELECT bit_xor(v) AS n FROM (VALUES (6), (3)) t(v)
        bitstring_agg(value, minimum, maximum) -> BIT|Creates bits that tell which integers of a range occur.|SELECT bitstring_agg(v, 0, 7) AS n FROM range(4) t(v)
        any_value(value) -> ANY|Returns the first value that is not null.|SELECT any_value(v) AS n FROM range(4) t(v)
        arbitrary(value) -> ANY|Returns the value of the first row, like first.|SELECT arbitrary(v) AS n FROM range(4) t(v)
        first(value) -> ANY|Returns the value of the first row. Add ORDER BY inside the parentheses to define which one that is.|SELECT first(v ORDER BY v DESC) AS n FROM range(4) t(v)
        last(value) -> ANY|Returns the value of the last row.|SELECT last(v ORDER BY v) AS n FROM range(4) t(v)
        arg_max(value, order) -> ANY|Returns the value of the row in which another column is largest. A third argument returns that many.|SELECT arg_max(v, -v) AS n FROM range(4) t(v)
        arg_min(value, order) -> ANY|Returns the value of the row in which another column is smallest. A third argument returns that many.|SELECT arg_min(v, -v) AS n FROM range(4) t(v)
        argmax(value, order) -> ANY|Returns the value of the row in which another column is largest, like arg_max.|SELECT argmax(v, -v) AS n FROM range(4) t(v)
        argmin(value, order) -> ANY|Returns the value of the row in which another column is smallest, like arg_min.|SELECT argmin(v, -v) AS n FROM range(4) t(v)
        max_by(value, order) -> ANY|Returns the value of the row in which another column is largest, like arg_max.|SELECT max_by(v, -v) AS n FROM range(4) t(v)
        min_by(value, order) -> ANY|Returns the value of the row in which another column is smallest, like arg_min.|SELECT min_by(v, -v) AS n FROM range(4) t(v)
        arg_max_null(value, order) -> ANY|Returns the value of the row in which another column is largest, even when that value is null.|SELECT arg_max_null(v, -v) AS n FROM range(4) t(v)
        arg_min_null(value, order) -> ANY|Returns the value of the row in which another column is smallest, even when that value is null.|SELECT arg_min_null(v, -v) AS n FROM range(4) t(v)
        arg_max_nulls_last(value, order) -> ANY|Returns the value of the row in which another column is largest. Empty values come last.|SELECT arg_max_nulls_last(v, -v) AS n FROM range(4) t(v)
        arg_min_nulls_last(value, order) -> ANY|Returns the value of the row in which another column is smallest. Empty values come last.|SELECT arg_min_nulls_last(v, -v) AS n FROM range(4) t(v)
        list(value) -> ANY[]|Collects the values of a group in a list.|SELECT list(v ORDER BY v DESC) AS n FROM range(4) t(v)
        array_agg(value) -> ANY[]|Collects the values of a group in a list, like list.|SELECT array_agg(v ORDER BY v) AS n FROM range(4) t(v)
        group_concat(text, separator) -> VARCHAR|Joins the texts of a group, like string_agg.|SELECT group_concat(v::VARCHAR, ', ') AS n FROM range(4) t(v)
        listagg(text, separator) -> VARCHAR|Joins the texts of a group, like string_agg.|SELECT listagg(v::VARCHAR, ', ') AS n FROM range(4) t(v)
        #Conditional
        coalesce(value, ...) -> ANY|Returns the first value that is not null.|SELECT coalesce(NULL, 'other') AS a
        ifnull(value, other) -> ANY|Returns the second value when the first one is null.|SELECT ifnull(NULL, 'other') AS a
        nullif(value, other) -> ANY|Returns null when both values are equal.|SELECT nullif(1, 1) AS a
        if(condition, then, else) -> ANY|Returns one of two values.|SELECT if(1 > 0, 'yes', 'no') AS a
        greatest(value, ...) -> ANY|Returns the largest of its arguments.|SELECT greatest(1, 3, 2) AS a
        least(value, ...) -> ANY|Returns the smallest of its arguments.|SELECT least(1, 3, 2) AS a
        constant_or_null(value, check, ...) -> ANY|Returns the first value unless one of the others is null.|SELECT constant_or_null(1, NULL) AS a
        try(expression) -> ANY|Returns null instead of an error.|SELECT try('x'::INTEGER) AS a
        error(message) -> ANY|Ends the query with a message.|SELECT CASE WHEN 1 > 2 THEN error('impossible') ELSE 'fine' END AS a
        alias(column) -> VARCHAR|Returns the name of a result column.|SELECT alias(v) AS a FROM range(1) t(v)
        switch(value, cases, default) -> ANY|Returns the entry of a map that belongs to a value.|SELECT switch(2, MAP {1: 'one', 2: 'two'}, 'many') AS a
        #Text
        position(needle IN text) -> INTEGER|Returns the one-based position of the first match, or zero when absent.|SELECT position('b' IN 'abc')
        replace(text, search, replacement) -> VARCHAR|Replaces every occurrence of the search text.|SELECT replace('banana', 'na', 'NA')
        icu_sort_key(text, collation) -> BLOB|Returns a sort key using a supported collation.|SELECT icu_sort_key('é', 'noaccent')
        create_sort_key(value, order, ...) -> BLOB|Encodes value and sort-order pairs into a comparable key.|SELECT create_sort_key(1, 'ASC NULLS LAST')
        length(text) -> BIGINT|Counts the characters of a text.|SELECT length('abc') AS a
        lower(text) -> VARCHAR|Converts a text to small letters.|SELECT lower('ABC') AS a
        upper(text) -> VARCHAR|Converts a text to capital letters.|SELECT upper('abc') AS a
        trim(text, characters) -> VARCHAR|Removes blanks or other characters at both ends.|SELECT trim('  abc ') AS a
        substring(text, start, length) -> VARCHAR|Returns a part of a text. The first character is 1.|SELECT substring('abcdef', 2, 3) AS a
        concat(value, ...) -> VARCHAR|Joins values as text and ignores nulls.|SELECT concat('a', 1, NULL) AS a
        concat_ws(separator, value, ...) -> VARCHAR|Joins values with a separator and ignores nulls.|SELECT concat_ws(', ', 'a', NULL, 'b') AS a
        contains(text, search) -> BOOLEAN|Tells whether a text contains another one.|SELECT contains('abc', 'b') AS a
        starts_with(text, start) -> BOOLEAN|Tells whether a text starts with another one.|SELECT starts_with('abc', 'a') AS a
        ends_with(text, end) -> BOOLEAN|Tells whether a text ends with another one.|SELECT ends_with('abc', 'c') AS a
        prefix(text, start) -> BOOLEAN|Tells whether a text starts with another one, like starts_with.|SELECT prefix('abc', 'a') AS a
        suffix(text, end) -> BOOLEAN|Tells whether a text ends with another one, like ends_with.|SELECT suffix('abc', 'c') AS a
        split(text, separator) -> VARCHAR[]|Divides a text into a list.|SELECT split('a,b', ',') AS a
        str_split(text, separator) -> VARCHAR[]|Divides a text into a list, like split.|SELECT str_split('a,b', ',') AS a
        string_split(text, separator) -> VARCHAR[]|Divides a text into a list, like split.|SELECT string_split('a,b', ',') AS a
        string_to_array(text, separator) -> VARCHAR[]|Divides a text into a list, like split.|SELECT string_to_array('a,b', ',') AS a
        regexp_matches(text, pattern, options) -> BOOLEAN|Tells whether a regular expression matches a part of a text.|SELECT regexp_matches('abc', 'b.') AS a
        regexp_replace(text, pattern, replacement, options) -> VARCHAR|Replaces matches of a regular expression.|SELECT regexp_replace('a1b2', '[0-9]', '#', 'g') AS a
        regexp_extract(text, pattern, group) -> VARCHAR|Returns the first match of a regular expression, or one of its groups.|SELECT regexp_extract('id 42', '([0-9]+)', 1) AS a
        format(format, value, ...) -> VARCHAR|Writes values into the braces of a text.|SELECT format('{} of {}', 1, 2) AS a
        printf(format, value, ...) -> VARCHAR|Writes values into the percent marks of a text.|SELECT printf('%05d', 42) AS a
        url_encode(text) -> VARCHAR|Escapes a text for a web address.|SELECT url_encode('a b') AS a
        url_decode(text) -> VARCHAR|Reads a text that was escaped for a web address.|SELECT url_decode('a%20b') AS a
        to_base(number, base, length) -> VARCHAR|Writes a number with another base.|SELECT to_base(10, 2) AS a
        bar(value, minimum, maximum, width) -> VARCHAR|Draws a bar of the given width.|SELECT bar(3, 0, 10, 20) AS a
        format_bytes(bytes) -> VARCHAR|Writes a number of bytes with a readable unit.|SELECT format_bytes(5000) AS a
        pg_size_pretty(bytes) -> VARCHAR|Writes a number of bytes with a readable unit, like format_bytes.|SELECT pg_size_pretty(5000) AS a
        formatReadableSize(bytes) -> VARCHAR|Writes a number of bytes with a readable unit, like format_bytes.|SELECT formatReadableSize(5000) AS a
        formatReadableDecimalSize(bytes) -> VARCHAR|Writes a number of bytes with units of 1000.|SELECT formatReadableDecimalSize(5000) AS a
        parse_formatted_bytes(text) -> UBIGINT|Reads a size with a unit and returns its number of bytes.|SELECT parse_formatted_bytes('5 KiB') AS a
        format_sql(sql) -> VARCHAR|Arranges a SQL text over several lines.|SELECT format_sql('select 1 from t') AS a
        len(value) -> BIGINT|Counts the characters of a text or the values of a list, like length.|SELECT len('abc') AS a
        strlen(text) -> BIGINT|Counts the bytes of a text.|SELECT strlen('é') AS a
        char_length(text) -> BIGINT|Counts the characters of a text, like length.|SELECT char_length('abc') AS a
        character_length(text) -> BIGINT|Counts the characters of a text, like length.|SELECT character_length('abc') AS a
        length_grapheme(text) -> INTEGER|Counts what a reader sees as one character.|SELECT length_grapheme('abc') AS a
        octet_length(blob) -> BIGINT|Counts the bytes of binary data.|SELECT octet_length('abc'::BLOB) AS a
        bit_length(text) -> BIGINT|Counts the bits of a text.|SELECT bit_length('abc') AS a
        lcase(text) -> VARCHAR|Changes letters to lower case, like lower.|SELECT lcase('ABC') AS a
        ucase(text) -> VARCHAR|Changes letters to upper case, like upper.|SELECT ucase('abc') AS a
        ltrim(text, characters) -> VARCHAR|Removes spaces, or the given characters, from the start.|SELECT ltrim('  a ') AS a
        rtrim(text, characters) -> VARCHAR|Removes spaces, or the given characters, from the end.|SELECT rtrim(' a  ') AS a
        sqlite_lower(text) -> VARCHAR|Changes only the letters A to Z to lower case, as SQLite does.|SELECT sqlite_lower('ABC') AS a
        sqlite_upper(text) -> VARCHAR|Changes only the letters a to z to upper case, as SQLite does.|SELECT sqlite_upper('abc') AS a
        sqlite_trim(text) -> VARCHAR|Removes only plain spaces at both ends, as SQLite does.|SELECT sqlite_trim(' a ') AS a
        sqlite_ltrim(text) -> VARCHAR|Removes only plain spaces from the start, as SQLite does.|SELECT sqlite_ltrim(' a') AS a
        sqlite_rtrim(text) -> VARCHAR|Removes only plain spaces from the end, as SQLite does.|SELECT sqlite_rtrim('a ') AS a
        lpad(text, length, fill) -> VARCHAR|Adds characters at the start up to a length, and cuts a longer text.|SELECT lpad('7', 3, '0') AS a
        rpad(text, length, fill) -> VARCHAR|Adds characters at the end up to a length, and cuts a longer text.|SELECT rpad('a', 3, '.') AS a
        left(text, count) -> VARCHAR|Returns the first characters.|SELECT left('abc', 2) AS a
        right(text, count) -> VARCHAR|Returns the last characters.|SELECT right('abc', 2) AS a
        left_grapheme(text, count) -> VARCHAR|Returns the first characters as a reader counts them.|SELECT left_grapheme('abc', 2) AS a
        right_grapheme(text, count) -> VARCHAR|Returns the last characters as a reader counts them.|SELECT right_grapheme('abc', 2) AS a
        substr(text, start, length) -> VARCHAR|Returns a part of a text, like substring.|SELECT substr('abc', 2, 1) AS a
        substr_grapheme(text, start, length) -> VARCHAR|Returns a part of a text as a reader counts its characters.|SELECT substr_grapheme('abc', 2, 1) AS a
        substring_grapheme(text, start, length) -> VARCHAR|Returns a part of a text as a reader counts its characters.|SELECT substring_grapheme('abc', 2, 1) AS a
        reverse(text) -> VARCHAR|Turns the order of the characters around.|SELECT reverse('abc') AS a
        repeat(text, count) -> VARCHAR|Repeats a text.|SELECT repeat('ab', 3) AS a
        translate(text, from, to) -> VARCHAR|Replaces single characters by others.|SELECT translate('a-b', '-', '_') AS a
        split_part(text, separator, number) -> VARCHAR|Returns one of the parts between separators, counted from 1.|SELECT split_part('a,b,c', ',', 2) AS a
        strpos(text, search) -> INTEGER|Returns the place of a text in another one, or 0.|SELECT strpos('abc', 'c') AS a
        instr(text, search) -> INTEGER|Returns the place of a text in another one, like strpos.|SELECT instr('abc', 'c') AS a
        ascii(text) -> INTEGER|Returns the Unicode number of the first character.|SELECT ascii('A') AS a
        unicode(text) -> INTEGER|Returns the Unicode number of the first character, like ascii.|SELECT unicode('A') AS a
        ord(text) -> INTEGER|Returns the Unicode number of the first character, like ascii.|SELECT ord('A') AS a
        chr(number) -> VARCHAR|Returns the character with a Unicode number.|SELECT chr(65) AS a
        strip_accents(text) -> VARCHAR|Removes accents from letters.|SELECT strip_accents('café') AS a
        nfc_normalize(text) -> VARCHAR|Writes accents in their combined form, so that equal texts compare as equal.|SELECT nfc_normalize('é') AS a
        regexp_full_match(text, pattern, options) -> BOOLEAN|Tells whether a whole text matches a regular expression.|SELECT regexp_full_match('a1', '[a-z][0-9]') AS a
        regexp_extract_all(text, pattern, group) -> VARCHAR[]|Returns every match of a regular expression.|SELECT regexp_extract_all('a1b22', '[0-9]+') AS a
        regexp_escape(text) -> VARCHAR|Writes a text so that a regular expression finds exactly it.|SELECT regexp_escape('a.b') AS a
        regexp_split_to_array(text, pattern, options) -> VARCHAR[]|Divides a text where a regular expression matches.|SELECT regexp_split_to_array('a1b2c', '[0-9]') AS a
        str_split_regex(text, pattern, options) -> VARCHAR[]|Divides a text where a regular expression matches.|SELECT str_split_regex('a1b2c', '[0-9]') AS a
        string_split_regex(text, pattern, options) -> VARCHAR[]|Divides a text where a regular expression matches.|SELECT string_split_regex('a1b2c', '[0-9]') AS a
        like_escape(text, pattern, escape) -> BOOLEAN|Compares with a LIKE pattern in which a character marks % and _ as ordinary.|SELECT like_escape('a%c', 'a$%c', '$') AS a
        not_like_escape(text, pattern, escape) -> BOOLEAN|Tells whether a text does not match, like like_escape.|SELECT not_like_escape('a%c', 'a$%c', '$') AS a
        ilike_escape(text, pattern, escape) -> BOOLEAN|Compares like like_escape, without regard to case.|SELECT ilike_escape('A%c', 'a$%C', '$') AS a
        not_ilike_escape(text, pattern, escape) -> BOOLEAN|Tells whether a text does not match, without regard to case.|SELECT not_ilike_escape('A%c', 'a$%C', '$') AS a
        levenshtein(first, second) -> BIGINT|Counts the changes of single characters that turn one text into another.|SELECT levenshtein('duck', 'dock') AS a
        editdist3(first, second) -> BIGINT|Counts the changes that turn one text into another, like levenshtein.|SELECT editdist3('duck', 'dock') AS a
        damerau_levenshtein(first, second) -> BIGINT|Counts changes like levenshtein, and two exchanged neighbors as one change.|SELECT damerau_levenshtein('duck', 'udck') AS a
        hamming(first, second) -> BIGINT|Counts the places at which two texts of equal length differ.|SELECT hamming('duck', 'luck') AS a
        mismatches(first, second) -> BIGINT|Counts the places at which two texts differ, like hamming.|SELECT mismatches('duck', 'luck') AS a
        jaccard(first, second) -> DOUBLE|Returns how many characters two texts share, from 0 to 1.|SELECT jaccard('duck', 'luck') AS a
        jaro_similarity(first, second, minimum) -> DOUBLE|Returns how similar two short texts are, from 0 to 1.|SELECT jaro_similarity('duck', 'duke') AS a
        jaro_winkler_similarity(first, second, minimum) -> DOUBLE|Returns how similar two texts are. An equal start counts more.|SELECT jaro_winkler_similarity('duck', 'duke') AS a
        md5(text) -> VARCHAR|Returns the MD5 checksum as hexadecimal text.|SELECT md5('abc') AS a
        hash(value, others) -> UBIGINT|Returns a number that is the same for equal values, on every computer.|SELECT hash('abc', 1) AS a
        md5_number(text) -> UHUGEINT|Returns the MD5 checksum as a number.|SELECT md5_number('abc') AS a
        md5_number_lower(text) -> UBIGINT|Returns the lower half of the MD5 checksum as a number.|SELECT md5_number_lower('abc') AS a
        md5_number_upper(text) -> UBIGINT|Returns the upper half of the MD5 checksum as a number.|SELECT md5_number_upper('abc') AS a
        sha1(text) -> VARCHAR|Returns the SHA-1 checksum as hexadecimal text.|SELECT sha1('abc') AS a
        sha256(text) -> VARCHAR|Returns the SHA-256 checksum as hexadecimal text.|SELECT sha256('abc') AS a
        hex(value) -> VARCHAR|Writes a number, a text or binary data as hexadecimal digits.|SELECT hex(255) AS a
        to_hex(value) -> VARCHAR|Writes a value as hexadecimal digits, like hex.|SELECT to_hex(255) AS a
        unhex(text) -> BLOB|Reads hexadecimal digits as binary data.|SELECT unhex('4142') AS a
        from_hex(text) -> BLOB|Reads hexadecimal digits as binary data, like unhex.|SELECT from_hex('4142') AS a
        bin(value) -> VARCHAR|Writes a value as binary digits.|SELECT bin(5) AS a
        to_binary(value) -> VARCHAR|Writes a value as binary digits, like bin.|SELECT to_binary(5) AS a
        unbin(text) -> BLOB|Reads binary digits as binary data.|SELECT unbin('01000001') AS a
        from_binary(text) -> BLOB|Reads binary digits as binary data, like unbin.|SELECT from_binary('01000001') AS a
        to_base64(blob) -> VARCHAR|Writes binary data as Base64 text.|SELECT to_base64('abc'::BLOB) AS a
        base64(blob) -> VARCHAR|Writes binary data as Base64 text, like to_base64.|SELECT base64('abc'::BLOB) AS a
        from_base64(text) -> BLOB|Reads Base64 text as binary data.|SELECT from_base64('YWJj') AS a
        encode(text) -> BLOB|Turns a text into the bytes of its UTF-8 form.|SELECT encode('abc') AS a
        decode(blob) -> VARCHAR|Reads bytes as UTF-8 text.|SELECT decode('abc'::BLOB) AS a
        parse_path(path, separator) -> VARCHAR[]|Divides a file path into its folders and its name.|SELECT parse_path('data/2026/a.csv') AS a
        parse_filename(path, without_extension, separator) -> VARCHAR|Returns the file name at the end of a path.|SELECT parse_filename('data/2026/a.csv', true) AS a
        parse_dirname(path, separator) -> VARCHAR|Returns the first folder of a path.|SELECT parse_dirname('data/2026/a.csv') AS a
        parse_dirpath(path, separator) -> VARCHAR|Returns a path without its file name.|SELECT parse_dirpath('data/2026/a.csv') AS a
        #Number
        abs(number) -> ANY|Returns a number without its sign.|SELECT abs(-2) AS a
        round(number, digits) -> ANY|Rounds a number to the given digits after the decimal point.|SELECT round(1.256, 2) AS a
        floor(number) -> ANY|Rounds a number down.|SELECT floor(1.7) AS a
        ceil(number) -> ANY|Rounds a number up.|SELECT ceil(1.2) AS a
        mod(number, divisor) -> ANY|Returns the rest of a division.|SELECT mod(7, 3) AS a
        power(number, exponent) -> DOUBLE|Raises a number to a power.|SELECT power(2, 10) AS a
        sqrt(number) -> DOUBLE|Returns the square root.|SELECT sqrt(16) AS a
        random() -> DOUBLE|Returns a random number from 0 to 1.|SELECT random() AS a
        setseed(seed) -> NULL|Sets the start of the random numbers, so that they can be repeated.|SELECT setseed(0.5) AS a
        add(first, second) -> ANY|Adds two values, like the operator +.|SELECT add(1, 2) AS a
        subtract(first, second) -> ANY|Subtracts a value, like the operator -.|SELECT subtract(3, 1) AS a
        multiply(first, second) -> ANY|Multiplies two values, like the operator *.|SELECT multiply(2, 3) AS a
        divide(number, divisor) -> ANY|Divides integers without a remainder, like the operator //.|SELECT divide(7, 2) AS a
        fdiv(number, divisor) -> ANY|Divides and rounds down to a whole number.|SELECT fdiv(7, 2) AS a
        decimal_division(number, divisor, digits) -> DECIMAL|Divides exactly and keeps a number of decimal places, 6 when none is given.|SELECT decimal_division(1, 3, 4) AS a
        fmod(number, divisor) -> ANY|Returns the remainder that belongs to fdiv.|SELECT fmod(7, 2) AS a
        ceiling(number) -> ANY|Rounds up to a whole number, like ceil.|SELECT ceiling(1.2) AS a
        trunc(number, digits) -> ANY|Removes the digits after the decimal point without rounding.|SELECT trunc(1.9) AS a
        round_even(number, digits) -> ANY|Rounds a value exactly between two others to the even one.|SELECT round_even(2.5, 0) AS a
        round_bankers(number, digits) -> ANY|Rounds to the even neighbor, like round_even.|SELECT round_bankers(2.5, 0) AS a
        even(number) -> ANY|Rounds away from zero to an even number.|SELECT even(2.1) AS a
        sign(number) -> TINYINT|Returns -1, 0 or 1 for a negative number, zero or a positive number.|SELECT sign(-5) AS a
        signbit(number) -> BOOLEAN|Tells whether a decimal carries a minus sign, even for zero.|SELECT signbit(-1.5) AS a
        pow(number, exponent) -> DOUBLE|Raises a number to a power, like power.|SELECT pow(2, 10) AS a
        exp(number) -> DOUBLE|Raises e to a power.|SELECT exp(1) AS a
        ln(number) -> DOUBLE|Returns the natural logarithm.|SELECT ln(10) AS a
        log(base, number) -> DOUBLE|Returns the logarithm to a base, or to base 10 with one argument.|SELECT log(2, 8) AS a
        log10(number) -> DOUBLE|Returns the logarithm to base 10.|SELECT log10(1000) AS a
        log2(number) -> DOUBLE|Returns the logarithm to base 2.|SELECT log2(8) AS a
        cbrt(number) -> DOUBLE|Returns the cube root.|SELECT cbrt(27) AS a
        factorial(number) -> ANY|Multiplies the whole numbers up to a number.|SELECT factorial(5) AS a
        binom(number, chosen) -> ANY|Counts the ways to choose some of several things.|SELECT binom(5, 2) AS a
        gcd(first, second) -> ANY|Returns the largest number that divides both numbers.|SELECT gcd(12, 18) AS a
        greatest_common_divisor(first, second) -> ANY|Returns the largest number that divides both numbers, like gcd.|SELECT greatest_common_divisor(12, 18) AS a
        lcm(first, second) -> ANY|Returns the smallest number that both numbers divide.|SELECT lcm(4, 6) AS a
        least_common_multiple(first, second) -> ANY|Returns the smallest number that both numbers divide, like lcm.|SELECT least_common_multiple(4, 6) AS a
        gamma(number) -> DOUBLE|Extends the factorial to decimals. gamma(n) is the factorial of n - 1.|SELECT gamma(5) AS a
        lgamma(number) -> DOUBLE|Returns the logarithm of gamma.|SELECT lgamma(5) AS a
        pi() -> DOUBLE|Returns pi.|SELECT pi() AS a
        degrees(radians) -> DOUBLE|Converts an angle from radians to degrees.|SELECT degrees(pi()) AS a
        radians(degrees) -> DOUBLE|Converts an angle from degrees to radians.|SELECT radians(180) AS a
        sin(radians) -> DOUBLE|Returns the sine of an angle.|SELECT sin(1) AS a
        cos(radians) -> DOUBLE|Returns the cosine of an angle.|SELECT cos(1) AS a
        tan(radians) -> DOUBLE|Returns the tangent of an angle.|SELECT tan(1) AS a
        cot(radians) -> DOUBLE|Returns the cotangent of an angle.|SELECT cot(1) AS a
        asin(number) -> DOUBLE|Returns the angle whose sine is a number.|SELECT asin(1) AS a
        acos(number) -> DOUBLE|Returns the angle whose cosine is a number.|SELECT acos(0) AS a
        atan(number) -> DOUBLE|Returns the angle whose tangent is a number.|SELECT atan(1) AS a
        atan2(y, x) -> DOUBLE|Returns the angle of a point seen from the origin.|SELECT atan2(1, 1) AS a
        sinh(number) -> DOUBLE|Returns the hyperbolic sine.|SELECT sinh(1) AS a
        cosh(number) -> DOUBLE|Returns the hyperbolic cosine.|SELECT cosh(1) AS a
        tanh(number) -> DOUBLE|Returns the hyperbolic tangent.|SELECT tanh(1) AS a
        asinh(number) -> DOUBLE|Returns the inverse hyperbolic sine.|SELECT asinh(1) AS a
        acosh(number) -> DOUBLE|Returns the inverse hyperbolic cosine.|SELECT acosh(2) AS a
        atanh(number) -> DOUBLE|Returns the inverse hyperbolic tangent.|SELECT atanh(0.5) AS a
        nextafter(number, towards) -> DOUBLE|Returns the next decimal that can be stored in the direction of another one.|SELECT nextafter(1::DOUBLE, 2::DOUBLE) AS a
        isfinite(value) -> BOOLEAN|Tells whether a decimal, date or time is an ordinary value.|SELECT isfinite(1.5::DOUBLE) AS a
        isinf(value) -> BOOLEAN|Tells whether a decimal, date or time is infinite.|SELECT isinf('infinity'::DOUBLE) AS a
        isnan(number) -> BOOLEAN|Tells whether a decimal is the result of an impossible calculation.|SELECT isnan('nan'::DOUBLE) AS a
        xor(first, second) -> ANY|Combines the bits that only one of two integers has.|SELECT xor(6, 3) AS a
        bit_count(value) -> BIGINT|Counts the bits that are set.|SELECT bit_count(7) AS a
        bitstring(text, length) -> BIT|Creates bits of a fixed length from binary digits.|SELECT bitstring('101', 8) AS a
        bit_position(search, bits) -> INTEGER|Returns the place of some bits in others, or 0.|SELECT bit_position('01'::BIT, '1101'::BIT) AS a
        get_bit(bits, index) -> INTEGER|Returns one bit, counted from 0.|SELECT get_bit('0110'::BIT, 2) AS a
        set_bit(bits, index, value) -> BIT|Changes one bit, counted from 0.|SELECT set_bit('0110'::BIT, 0, 1) AS a
        #Date and time
        extract(part FROM value) -> ANY|Extracts a named date or time part.|SELECT extract(YEAR FROM DATE '2026-05-17')
        timetz_byte_comparable(value) -> UBIGINT|Returns a sortable key for a time with time zone.|SELECT timetz_byte_comparable(CAST('12:00:00+00:00' AS TIME WITH TIME ZONE))
        d(value) -> BIGINT|Names the day date part. Use date_part to extract it.|SELECT date_part('d', DATE '2026-05-17')
        dayofmonth(value) -> BIGINT|Names the day date part. Use date_part to extract it.|SELECT date_part('dayofmonth', DATE '2026-05-17')
        days(value) -> BIGINT|Names the day date part. Use date_part to extract it.|SELECT date_part('days', DATE '2026-05-17')
        h(value) -> BIGINT|Names the hour date part. Use date_part to extract it.|SELECT date_part('h', TIMESTAMP '2026-05-17 12:34:56.123456')
        hours(value) -> BIGINT|Names the hour date part. Use date_part to extract it.|SELECT date_part('hours', TIMESTAMP '2026-05-17 12:34:56.123456')
        hr(value) -> BIGINT|Names the hour date part. Use date_part to extract it.|SELECT date_part('hr', TIMESTAMP '2026-05-17 12:34:56.123456')
        hrs(value) -> BIGINT|Names the hour date part. Use date_part to extract it.|SELECT date_part('hrs', TIMESTAMP '2026-05-17 12:34:56.123456')
        m(value) -> BIGINT|Names the minute date part. Use date_part to extract it.|SELECT date_part('m', TIMESTAMP '2026-05-17 12:34:56.123456')
        mins(value) -> BIGINT|Names the minute date part. Use date_part to extract it.|SELECT date_part('mins', TIMESTAMP '2026-05-17 12:34:56.123456')
        minutes(value) -> BIGINT|Names the minute date part. Use date_part to extract it.|SELECT date_part('minutes', TIMESTAMP '2026-05-17 12:34:56.123456')
        mon(value) -> BIGINT|Names the month date part. Use date_part to extract it.|SELECT date_part('mon', DATE '2026-05-17')
        mons(value) -> BIGINT|Names the month date part. Use date_part to extract it.|SELECT date_part('mons', DATE '2026-05-17')
        months(value) -> BIGINT|Names the month date part. Use date_part to extract it.|SELECT date_part('months', DATE '2026-05-17')
        milliseconds(value) -> BIGINT|Names the millisecond date part. Use date_part to extract it.|SELECT date_part('milliseconds', TIMESTAMP '2026-05-17 12:34:56.123456')
        ms(value) -> BIGINT|Names the millisecond date part. Use date_part to extract it.|SELECT date_part('ms', TIMESTAMP '2026-05-17 12:34:56.123456')
        msec(value) -> BIGINT|Names the millisecond date part. Use date_part to extract it.|SELECT date_part('msec', TIMESTAMP '2026-05-17 12:34:56.123456')
        msecond(value) -> BIGINT|Names the millisecond date part. Use date_part to extract it.|SELECT date_part('msecond', TIMESTAMP '2026-05-17 12:34:56.123456')
        mseconds(value) -> BIGINT|Names the millisecond date part. Use date_part to extract it.|SELECT date_part('mseconds', TIMESTAMP '2026-05-17 12:34:56.123456')
        msecs(value) -> BIGINT|Names the millisecond date part. Use date_part to extract it.|SELECT date_part('msecs', TIMESTAMP '2026-05-17 12:34:56.123456')
        microseconds(value) -> BIGINT|Names the microsecond date part. Use date_part to extract it.|SELECT date_part('microseconds', TIMESTAMP '2026-05-17 12:34:56.123456')
        us(value) -> BIGINT|Names the microsecond date part. Use date_part to extract it.|SELECT date_part('us', TIMESTAMP '2026-05-17 12:34:56.123456')
        usec(value) -> BIGINT|Names the microsecond date part. Use date_part to extract it.|SELECT date_part('usec', TIMESTAMP '2026-05-17 12:34:56.123456')
        usecond(value) -> BIGINT|Names the microsecond date part. Use date_part to extract it.|SELECT date_part('usecond', TIMESTAMP '2026-05-17 12:34:56.123456')
        useconds(value) -> BIGINT|Names the microsecond date part. Use date_part to extract it.|SELECT date_part('useconds', TIMESTAMP '2026-05-17 12:34:56.123456')
        usecs(value) -> BIGINT|Names the microsecond date part. Use date_part to extract it.|SELECT date_part('usecs', TIMESTAMP '2026-05-17 12:34:56.123456')
        quarters(value) -> BIGINT|Names the quarter date part. Use date_part to extract it.|SELECT date_part('quarters', DATE '2026-05-17')
        s(value) -> BIGINT|Names the second date part. Use date_part to extract it.|SELECT date_part('s', TIMESTAMP '2026-05-17 12:34:56.123456')
        sec(value) -> BIGINT|Names the second date part. Use date_part to extract it.|SELECT date_part('sec', TIMESTAMP '2026-05-17 12:34:56.123456')
        seconds(value) -> BIGINT|Names the second date part. Use date_part to extract it.|SELECT date_part('seconds', TIMESTAMP '2026-05-17 12:34:56.123456')
        secs(value) -> BIGINT|Names the second date part. Use date_part to extract it.|SELECT date_part('secs', TIMESTAMP '2026-05-17 12:34:56.123456')
        y(value) -> BIGINT|Names the year date part. Use date_part to extract it.|SELECT date_part('y', DATE '2026-05-17')
        years(value) -> BIGINT|Names the year date part. Use date_part to extract it.|SELECT date_part('years', DATE '2026-05-17')
        yr(value) -> BIGINT|Names the year date part. Use date_part to extract it.|SELECT date_part('yr', DATE '2026-05-17')
        yrs(value) -> BIGINT|Names the year date part. Use date_part to extract it.|SELECT date_part('yrs', DATE '2026-05-17')
        now() -> TIMESTAMP|Returns the time at which the transaction started.|SELECT now() AS a
        today() -> DATE|Returns the present date.|SELECT today() AS a
        current_date -> DATE|Returns the present date, like today. It is written without parentheses.|SELECT current_date AS a
        current_time -> TIME|Returns the present time. It is written without parentheses.|SELECT current_time AS a
        current_timestamp -> TIMESTAMP|Returns the time at which the transaction started, like now. It is written without parentheses.|SELECT current_timestamp AS a
        localtime -> TIME|Returns the present time without a time zone. It is written without parentheses.|SELECT localtime AS a
        localtimestamp -> TIMESTAMP|Returns the present date and time without a time zone. It is written without parentheses.|SELECT localtimestamp AS a
        date_trunc(part, date) -> TIMESTAMP|Sets the smaller parts of a date to their start.|SELECT date_trunc('month', DATE '2026-05-17') AS a
        date_part(part, date) -> BIGINT|Returns a part of a date, such as year, month or hour.|SELECT date_part('year', DATE '2026-05-17') AS a
        date_diff(part, start, end) -> BIGINT|Counts the borders of a part between two dates.|SELECT date_diff('day', DATE '2026-05-01', DATE '2026-05-17') AS a
        strftime(date, format) -> VARCHAR|Writes a date with a format.|SELECT strftime(DATE '2026-05-17', '%d.%m.%Y') AS a
        strptime(text, format) -> TIMESTAMP|Reads a date with a format.|SELECT strptime('17.05.2026', '%d.%m.%Y') AS a
        transaction_timestamp() -> TIMESTAMP|Returns the time at which the transaction started, like now.|SELECT transaction_timestamp() AS a
        get_current_time() -> TIME|Returns the present time.|SELECT get_current_time() AS a
        get_current_timestamp() -> TIMESTAMP|Returns the present date and time.|SELECT get_current_timestamp() AS a
        current_localtime() -> TIME|Returns the present time of this computer.|SELECT current_localtime() AS a
        current_localtimestamp() -> TIMESTAMP|Returns the present date and time of this computer.|SELECT current_localtimestamp() AS a
        timezone_version() -> VARCHAR|Returns the version of the time zone data.|SELECT timezone_version() AS a
        year(date) -> BIGINT|Returns the year.|SELECT year(DATE '2026-03-01') AS a
        quarter(date) -> BIGINT|Returns the quarter from 1 to 4.|SELECT quarter(DATE '2026-03-01') AS a
        month(date) -> BIGINT|Returns the month from 1 to 12.|SELECT month(DATE '2026-03-01') AS a
        week(date) -> BIGINT|Returns the ISO week of the year.|SELECT week(DATE '2026-03-01') AS a
        w(date) -> BIGINT|Returns the ISO week of the year, like week.|SELECT w(DATE '2026-03-01') AS a
        weeks(date) -> BIGINT|Returns the ISO week of the year, like week.|SELECT weeks(DATE '2026-03-01') AS a
        weekofyear(date) -> BIGINT|Returns the ISO week of the year, like week.|SELECT weekofyear(DATE '2026-03-01') AS a
        yearweek(date) -> BIGINT|Returns the ISO year and week as one number.|SELECT yearweek(DATE '2026-03-01') AS a
        isoyear(date) -> BIGINT|Returns the year to which the ISO week belongs.|SELECT isoyear(DATE '2026-01-01') AS a
        day(date) -> BIGINT|Returns the day of the month.|SELECT day(DATE '2026-03-01') AS a
        dayofweek(date) -> BIGINT|Returns the day of the week, where Sunday is 0.|SELECT dayofweek(DATE '2026-03-01') AS a
        weekday(date) -> BIGINT|Returns the day of the week, where Sunday is 0.|SELECT weekday(DATE '2026-03-01') AS a
        dow(date) -> BIGINT|Returns the day of the week, where Sunday is 0.|SELECT dow(DATE '2026-03-01') AS a
        isodow(date) -> BIGINT|Returns the day of the week, where Monday is 1 and Sunday is 7.|SELECT isodow(DATE '2026-03-01') AS a
        dayofyear(date) -> BIGINT|Returns the day of the year.|SELECT dayofyear(DATE '2026-03-01') AS a
        doy(date) -> BIGINT|Returns the day of the year.|SELECT doy(DATE '2026-03-01') AS a
        dayname(date) -> VARCHAR|Returns the English name of the day.|SELECT dayname(DATE '2026-03-01') AS a
        monthname(date) -> VARCHAR|Returns the English name of the month.|SELECT monthname(DATE '2026-03-01') AS a
        last_day(date) -> DATE|Returns the last day of the month.|SELECT last_day(DATE '2026-02-01') AS a
        days_in_month(date) -> INTEGER|Counts the days of the month.|SELECT days_in_month(DATE '2026-02-01') AS a
        decade(date) -> BIGINT|Returns the year divided by 10.|SELECT decade(DATE '2026-03-01') AS a
        century(date) -> BIGINT|Returns the century.|SELECT century(DATE '2026-03-01') AS a
        millennium(date) -> BIGINT|Returns the millennium.|SELECT millennium(DATE '2026-03-01') AS a
        era(date) -> INTEGER|Returns 1 for a year after Christ and 0 for an earlier one.|SELECT era(DATE '2026-03-01') AS a
        hour(time) -> BIGINT|Returns the hour.|SELECT hour(TIMESTAMP '2026-03-01 14:05:09') AS a
        minute(time) -> BIGINT|Returns the minute.|SELECT minute(TIMESTAMP '2026-03-01 14:05:09') AS a
        second(time) -> BIGINT|Returns the second.|SELECT second(TIMESTAMP '2026-03-01 14:05:09') AS a
        millisecond(time) -> BIGINT|Returns the seconds in thousandths.|SELECT millisecond(TIMESTAMP '2026-03-01 14:05:09.5') AS a
        microsecond(time) -> BIGINT|Returns the seconds in millionths.|SELECT microsecond(TIMESTAMP '2026-03-01 14:05:09.5') AS a
        epoch(time) -> DOUBLE|Returns the seconds since 1970.|SELECT epoch(TIMESTAMP '2026-03-01 00:00:00') AS a
        epoch_ms(time) -> BIGINT|Returns the milliseconds since 1970, or turns such a number into a time.|SELECT epoch_ms(TIMESTAMP '2026-03-01 00:00:00') AS a
        epoch_us(time) -> BIGINT|Returns the microseconds since 1970.|SELECT epoch_us(TIMESTAMP '2026-03-01 00:00:00') AS a
        epoch_ns(time) -> BIGINT|Returns the nanoseconds since 1970.|SELECT epoch_ns(TIMESTAMP '2026-03-01 00:00:00') AS a
        julian(time) -> DOUBLE|Returns the Julian day, which numbers all days without gaps.|SELECT julian(DATE '2026-03-01') AS a
        age(end, start) -> INTERVAL|Returns the time between two moments in years, months and days.|SELECT age(TIMESTAMP '2026-03-01', TIMESTAMP '2025-01-15') AS a
        date_add(date, interval) -> TIMESTAMP|Adds an interval to a date.|SELECT date_add(DATE '2026-03-01', INTERVAL 5 DAY) AS a
        date_sub(part, start, end) -> BIGINT|Counts the complete parts, such as months, between two dates.|SELECT date_sub('month', DATE '2026-01-31', DATE '2026-03-01') AS a
        time_bucket(width, date, origin) -> TIMESTAMP|Returns the start of the interval of any width that contains a date.|SELECT time_bucket(INTERVAL 2 WEEK, DATE '2026-03-05') AS a
        make_date(year, month, day) -> DATE|Creates a date from numbers.|SELECT make_date(2026, 3, 1) AS a
        make_time(hour, minute, seconds) -> TIME|Creates a time of day from numbers.|SELECT make_time(14, 5, 9.5) AS a
        make_timestamp(year, month, day, hour, minute, seconds) -> TIMESTAMP|Creates a time from numbers, or from microseconds since 1970.|SELECT make_timestamp(2026, 3, 1, 14, 5, 9.5) AS a
        make_timestamp_ms(milliseconds) -> TIMESTAMP_MS|Creates a time from milliseconds since 1970.|SELECT make_timestamp_ms(1767225600000) AS a
        make_timestamp_ns(nanoseconds) -> TIMESTAMP_NS|Creates a time from nanoseconds since 1970.|SELECT make_timestamp_ns(1767225600000000000) AS a
        make_timestamptz(year, month, day, hour, minute, seconds, zone) -> TIMESTAMPTZ|Creates a time with a time zone from numbers.|SELECT make_timestamptz(2026, 3, 1, 14, 5, 9.5) AS a
        to_timestamp(seconds) -> TIMESTAMPTZ|Creates a time from seconds since 1970.|SELECT to_timestamp(1767225600) AS a
        try_strptime(text, format) -> TIMESTAMP|Reads a date from a text with a format, or returns null.|SELECT try_strptime('no date', '%d.%m.%Y') AS a
        timezone(zone, time) -> ANY|Converts a time to a time zone, or gives a time without a zone one.|SELECT timezone('UTC', TIMESTAMP '2026-03-01 12:00:00') AS a
        normalized_interval(interval) -> INTERVAL|Turns hours into days and days into months where they are complete.|SELECT normalized_interval(INTERVAL 36 HOUR) AS a
        to_years(number) -> INTERVAL|Creates an interval of years.|SELECT to_years(2) AS a
        to_quarters(number) -> INTERVAL|Creates an interval of quarters.|SELECT to_quarters(2) AS a
        to_months(number) -> INTERVAL|Creates an interval of months.|SELECT to_months(2) AS a
        to_weeks(number) -> INTERVAL|Creates an interval of weeks.|SELECT to_weeks(2) AS a
        to_days(number) -> INTERVAL|Creates an interval of days.|SELECT to_days(2) AS a
        to_hours(number) -> INTERVAL|Creates an interval of hours.|SELECT to_hours(2) AS a
        to_minutes(number) -> INTERVAL|Creates an interval of minutes.|SELECT to_minutes(2) AS a
        to_seconds(number) -> INTERVAL|Creates an interval of seconds.|SELECT to_seconds(2.5) AS a
        to_milliseconds(number) -> INTERVAL|Creates an interval of milliseconds.|SELECT to_milliseconds(2) AS a
        to_microseconds(number) -> INTERVAL|Creates an interval of microseconds.|SELECT to_microseconds(2) AS a
        to_decades(number) -> INTERVAL|Creates an interval of decades.|SELECT to_decades(2) AS a
        to_centuries(number) -> INTERVAL|Creates an interval of centuries.|SELECT to_centuries(2) AS a
        to_millennia(number) -> INTERVAL|Creates an interval of millennia.|SELECT to_millennia(2) AS a
        #Identity
        version() -> VARCHAR|Returns the ReactiveDB version.|SELECT version()
        get_block_size(database) -> BIGINT|Returns the block size of the named file-backed database, or NULL when unavailable.|SELECT get_block_size('reactivedb')
        uuid() -> UUID|Creates a random identifier.|SELECT uuid() AS a
        gen_random_uuid() -> UUID|Creates a random identifier, like uuid.|SELECT gen_random_uuid() AS a
        uuidv4() -> UUID|Creates a random identifier, like uuid.|SELECT uuidv4() AS a
        uuidv7() -> UUID|Creates an identifier that sorts by its time of creation.|SELECT uuidv7() AS a
        txid_current() -> BIGINT|Returns the number of the transaction.|SELECT txid_current() AS a
        nextval(sequence) -> BIGINT|Returns the next number of a sequence. It needs a statement that can write.|CREATE SEQUENCE s; CREATE TABLE t AS SELECT 1 AS id; UPDATE t SET id = nextval('s')
        currval(sequence) -> BIGINT|Returns the number that nextval gave last.|CREATE SEQUENCE s; CREATE TABLE t(id BIGINT); INSERT INTO t VALUES (nextval('s')); INSERT INTO t VALUES (currval('s'))
        uuid_extract_timestamp(uuid) -> TIMESTAMPTZ|Returns when a UUID of version 7 was created.|SELECT uuid_extract_timestamp('01890a5d-ac96-774b-bcce-b302099a8057'::UUID) AS a
        uuid_extract_version(uuid) -> INTEGER|Returns the version of a UUID.|SELECT uuid_extract_version('01890a5d-ac96-774b-bcce-b302099a8057'::UUID) AS a
        current_database() -> VARCHAR|Returns the name of the present database.|SELECT current_database() AS a
        current_catalog() -> VARCHAR|Returns the name of the present database, like current_database.|SELECT current_catalog() AS a
        current_schema() -> VARCHAR|Returns the name of the present schema.|SELECT current_schema() AS a
        current_schemas(system) -> VARCHAR[]|Returns the schemas in which names are searched.|SELECT current_schemas(true) AS a
        in_search_path(database, schema) -> BOOLEAN|Tells whether names are searched in a schema.|SELECT in_search_path('reactivedb', 'main') AS a
        current_setting(name) -> VARCHAR|Returns the value of a setting.|SELECT current_setting('bignum_max_digits') AS a
        current_query() -> VARCHAR|Returns the text of the running statement.|SELECT current_query() AS a
        current_query_id() -> UBIGINT|Returns the number of the running statement.|SELECT current_query_id() AS a
        getvariable(name) -> ANY|Returns a value stored with SET VARIABLE, or null.|SELECT getvariable('limit') AS a
        #Types
        cast(value AS type) -> ANY|Converts a value to the specified SQL type.|SELECT cast('42' AS INTEGER)
        try_cast(value AS type) -> ANY|Converts a value to the specified SQL type, returning NULL when conversion fails.|SELECT try_cast('abc' AS INTEGER)
        typeof(value) -> VARCHAR|Returns the type of a value as text.|SELECT typeof(1.5) AS a
        pg_typeof(value) -> VARCHAR|Returns the PostgreSQL name of a type.|SELECT pg_typeof(1) AS a
        get_type(value) -> TYPE|Returns the type of a value.|SELECT get_type(1) AS a
        cast_to_type(value, example) -> ANY|Converts a value to the type of another one.|SELECT cast_to_type('1', 2) AS a
        can_cast_implicitly(value, example) -> BOOLEAN|Tells whether a value converts to the type of another one by itself.|SELECT can_cast_implicitly(1, 1.5) AS a
        make_type(name) -> TYPE|Creates a type from its name.|SELECT make_type('INTEGER') AS a
        stats(value) -> STRUCT|Shows what the engine knows about the values of an expression.|SELECT stats(1) AS a
        replace_type(value, type, replacement) -> ANY|Converts a value, or its parts of one type, to another type. Examples give both types.|SELECT replace_type(1, 0::INTEGER, ''::VARCHAR) AS a
        sleep_ms(milliseconds) -> NULL|Waits before it returns null, for tests of slow statements.|SELECT sleep_ms(1) AS a
        #Lists
        array_aggr(list, name, ...) -> ANY|Applies a named aggregate to list elements, like list_aggregate.|SELECT array_aggr([1, 2, 3], 'sum')
        list_aggr(list, name, ...) -> ANY|Applies a named aggregate to list elements, like list_aggregate.|SELECT list_aggr([1, 2, 3], 'sum')
        array_apply(list, function) -> ANY[]|Applies a function to each list element, like list_transform.|SELECT array_apply([1, 2], x -> x + 1)
        list_apply(list, function) -> ANY[]|Applies a function to each list element, like list_transform.|SELECT list_apply([1, 2], x -> x + 1)
        list_value(value, ...) -> ANY[]|Creates a list.|SELECT list_value(1, 2) AS a
        list_pack(value, ...) -> ANY[]|Creates a list, like list_value.|SELECT list_pack(1, 2) AS a
        array_value(value, ...) -> ANY[]|Creates a list, like list_value.|SELECT array_value(1, 2) AS a
        list_concat(list, ...) -> ANY[]|Joins lists.|SELECT list_concat([1], [2]) AS a
        list_cat(list, ...) -> ANY[]|Joins lists, like list_concat.|SELECT list_cat([1], [2]) AS a
        array_concat(list, ...) -> ANY[]|Joins lists, like list_concat.|SELECT array_concat([1], [2]) AS a
        array_cat(list, ...) -> ANY[]|Joins lists, like list_concat.|SELECT array_cat([1], [2]) AS a
        list_zip(list, ...) -> STRUCT[]|Joins the elements of lists at the same place.|SELECT list_zip([1, 2], ['a', 'b']) AS a
        array_zip(list, ...) -> STRUCT[]|Joins the elements of lists at the same place, like list_zip.|SELECT array_zip([1, 2], ['a', 'b']) AS a
        list_transform(list, function) -> ANY[]|Applies a function to every element.|SELECT list_transform([1, 2], x -> x + 1) AS a
        list_filter(list, function) -> ANY[]|Keeps the elements for which a function is true.|SELECT list_filter([1, 2, 3], x -> x > 1) AS a
        list_reduce(list, function, start) -> ANY|Combines all elements to one value.|SELECT list_reduce([1, 2, 3], (x, y) -> x + y) AS a
        list_aggregate(list, name) -> ANY|Applies an aggregate function to the elements of a list.|SELECT list_aggregate([1, 2, 3], 'sum') AS a
        list_sum(list) -> ANY|Adds the elements of a list. Other aggregates exist in the same form, such as list_max.|SELECT list_sum([1, 2, 3]) AS a
        list_avg(list) -> DOUBLE|Returns the mean of the elements of a list.|SELECT list_avg([1, 2, 3]) AS a
        list_min(list) -> ANY|Returns the smallest element of a list.|SELECT list_min([3, 1, 2]) AS a
        list_max(list) -> ANY|Returns the largest element of a list.|SELECT list_max([3, 1, 2]) AS a
        list_count(list) -> BIGINT|Counts the elements that are not null.|SELECT list_count([1, NULL]) AS a
        list_mean(list) -> DOUBLE|Returns the mean of the elements of a list, like list_avg.|SELECT list_mean([1, 2, 6]) AS a
        list_favg(list) -> DOUBLE|Returns the mean of the elements with a more exact sum.|SELECT list_favg([1, 2, 6]) AS a
        list_fsum(list) -> DOUBLE|Adds the elements of a list with a correction for rounding.|SELECT list_fsum([0.1, 0.2]) AS a
        list_kahan_sum(list) -> DOUBLE|Adds the elements of a list with a correction for rounding, like list_fsum.|SELECT list_kahan_sum([0.1, 0.2]) AS a
        list_sumkahan(list) -> DOUBLE|Adds the elements of a list with a correction for rounding, like list_fsum.|SELECT list_sumkahan([0.1, 0.2]) AS a
        list_sum_no_overflow(list) -> ANY|Adds the elements of a list, like list_sum.|SELECT list_sum_no_overflow([1, 2, 3]) AS a
        list_product(list) -> DOUBLE|Multiplies the elements of a list.|SELECT list_product([2, 3, 4]) AS a
        list_median(list) -> ANY|Returns the middle element of a list.|SELECT list_median([1, 2, 9]) AS a
        list_mode(list) -> ANY|Returns the most frequent element of a list.|SELECT list_mode([1, 2, 2]) AS a
        list_mad(list) -> ANY|Returns the median distance of the elements from their median.|SELECT list_mad([1, 2, 9]) AS a
        array_mad(list) -> ANY|Returns the median distance of the elements from their median, like list_mad.|SELECT array_mad([1, 2, 9]) AS a
        list_quantile(list, part) -> ANY|Returns the element below which a part of the list lies, from 0 to 1.|SELECT list_quantile([1, 2, 3, 4], 0.25) AS a
        list_quantile_disc(list, part) -> ANY|Returns the element below which a part of the list lies, like list_quantile.|SELECT list_quantile_disc([1, 2, 3, 4], 0.25) AS a
        list_quantile_cont(list, part) -> DOUBLE|Returns the value below which a part of the list lies, also between two elements.|SELECT list_quantile_cont([1, 2, 3, 4], 0.25) AS a
        list_approx_quantile(list, part) -> ANY|Estimates the value below which a part of the list lies.|SELECT list_approx_quantile([1, 2, 3, 4], 0.25) AS a
        list_reservoir_quantile(list, part) -> ANY|Estimates the value below which a part of the list lies from a sample of it.|SELECT list_reservoir_quantile([1, 2, 3, 4], 0.25) AS a
        list_stddev(list) -> DOUBLE|Returns the standard deviation of the elements as a sample.|SELECT list_stddev([1, 2, 6]) AS a
        list_stddev_samp(list) -> DOUBLE|Returns the standard deviation of the elements as a sample, like list_stddev.|SELECT list_stddev_samp([1, 2, 6]) AS a
        list_stddev_pop(list) -> DOUBLE|Returns the standard deviation when the elements are all there are, not a sample.|SELECT list_stddev_pop([1, 2, 6]) AS a
        list_variance(list) -> DOUBLE|Returns the variance of the elements as a sample.|SELECT list_variance([1, 2, 6]) AS a
        list_var_samp(list) -> DOUBLE|Returns the variance of the elements as a sample, like list_variance.|SELECT list_var_samp([1, 2, 6]) AS a
        list_var_sample(list) -> DOUBLE|Returns the variance of the elements as a sample, like list_variance.|SELECT list_var_sample([1, 2, 6]) AS a
        list_var_pop(list) -> DOUBLE|Returns the variance when the elements are all there are, not a sample.|SELECT list_var_pop([1, 2, 6]) AS a
        list_variance_pop(list) -> DOUBLE|Returns the variance when the elements are all there are, like list_var_pop.|SELECT list_variance_pop([1, 2, 6]) AS a
        list_sem(list) -> DOUBLE|Returns the standard error of the mean of the elements.|SELECT list_sem([1, 2, 6]) AS a
        list_skewness(list) -> DOUBLE|Tells whether the elements reach further to one side of their mean.|SELECT list_skewness([1, 2, 9]) AS a
        list_kurtosis(list) -> DOUBLE|Tells how much of the spread comes from a few extreme elements, for a sample.|SELECT list_kurtosis([1, 2, 3, 9]) AS a
        list_kurtosis_pop(list) -> DOUBLE|Tells how much of the spread comes from a few extreme elements, when they are all there are.|SELECT list_kurtosis_pop([1, 2, 3, 9]) AS a
        list_entropy(list) -> DOUBLE|Returns how evenly the elements are spread over the different values, in bits.|SELECT list_entropy(['a', 'a', 'b']) AS a
        list_geomean(list) -> DOUBLE|Returns the geometric mean of the elements.|SELECT list_geomean([1, 4]) AS a
        list_geometric_mean(list) -> DOUBLE|Returns the geometric mean of the elements, like list_geomean.|SELECT list_geometric_mean([1, 4]) AS a
        list_first(list) -> ANY|Returns the first element of a list.|SELECT list_first([3, 1, 2]) AS a
        list_arbitrary(list) -> ANY|Returns an element of a list, like list_first.|SELECT list_arbitrary([3, 1, 2]) AS a
        list_last(list) -> ANY|Returns the last element of a list.|SELECT list_last([3, 1, 2]) AS a
        list_any_value(list) -> ANY|Returns the first element that is not null.|SELECT list_any_value([NULL, 1, 2]) AS a
        list_approx_count_distinct(list) -> BIGINT|Estimates how many different elements a list has.|SELECT list_approx_count_distinct([1, 1, 2]) AS a
        list_approx_top_k(list, k) -> ANY[]|Estimates the most frequent elements of a list.|SELECT list_approx_top_k([1, 1, 2], 1) AS a
        list_histogram(list) -> MAP|Counts how often each element occurs in a list.|SELECT list_histogram([1, 1, 2]) AS a
        list_histogram_exact(list, elements) -> MAP|Counts how often the given elements occur in a list.|SELECT list_histogram_exact([1, 1, 2], [1, 2]) AS a
        is_histogram_other_bin(value) -> BOOLEAN|Tells whether a key of a histogram stands for all values outside its ranges.|SELECT is_histogram_other_bin(1) AS a
        list_string_agg(list) -> VARCHAR|Joins the elements of a list with commas.|SELECT list_string_agg(['a', 'b']) AS a
        list_group_concat(list) -> VARCHAR|Joins the elements of a list with commas, like list_string_agg.|SELECT list_group_concat(['a', 'b']) AS a
        list_listagg(list) -> VARCHAR|Joins the elements of a list with commas, like list_string_agg.|SELECT list_listagg(['a', 'b']) AS a
        list_list(list) -> ANY[]|Collects the elements of a list in a new one.|SELECT list_list([1, 2]) AS a
        list_array_agg(list) -> ANY[]|Collects the elements of a list in a new one, like list_list.|SELECT list_array_agg([1, 2]) AS a
        list_bool_and(list) -> BOOLEAN|Tells whether every element is true.|SELECT list_bool_and([true, false]) AS a
        list_bool_or(list) -> BOOLEAN|Tells whether an element is true.|SELECT list_bool_or([true, false]) AS a
        list_bit_and(list) -> BIGINT|Combines the bits of the elements with AND.|SELECT list_bit_and([5, 6]) AS a
        list_bit_or(list) -> BIGINT|Combines the bits of the elements with OR.|SELECT list_bit_or([5, 6]) AS a
        list_bit_xor(list) -> BIGINT|Combines the bits of the elements with exclusive OR.|SELECT list_bit_xor([5, 6]) AS a
        list_bitstring_agg(list) -> BIT|Returns bits that show which numbers occur in a list.|SELECT list_bitstring_agg([1, 3]) AS a
        list_bitstring(list) -> BIT|Returns bits that show which numbers occur in a list, like list_bitstring_agg.|SELECT list_bitstring([1, 3]) AS a
        unnest(list) -> TABLE|Returns a row for each element of a list.|SELECT unnest([1, 2, 3]) AS a
        array_transform(list, function) -> ANY[]|Applies a function to every element, like list_transform.|SELECT array_transform([1, 2], x -> x + 1) AS a
        array_filter(list, function) -> ANY[]|Keeps the elements for which a function is true, like list_filter.|SELECT array_filter([1, 2], x -> x > 1) AS a
        array_reduce(list, function) -> ANY|Combines all elements, like list_reduce.|SELECT array_reduce([1, 2], (x, y) -> x + y) AS a
        unpivot_list(value, ...) -> ANY[]|Creates a list of the values that are used by UNPIVOT.|SELECT unpivot_list(1, 2) AS a
        equi_width_bins(minimum, maximum, bins, nice) -> ANY[]|Returns the upper borders of ranges with equal width.|SELECT equi_width_bins(0, 10, 2, true) AS a
        list_append(list, value) -> ANY[]|Adds a value to the end of a list.|SELECT list_append([1, 2], 3) AS a
        list_prepend(value, list) -> ANY[]|Adds a value to the start of a list.|SELECT list_prepend(1, [2, 3]) AS a
        array_push_back(list, value) -> ANY[]|Adds a value to the end of a list.|SELECT array_push_back([1, 2], 3) AS a
        array_push_front(list, value) -> ANY[]|Adds a value to the start of a list.|SELECT array_push_front([2, 3], 1) AS a
        array_pop_back(list) -> ANY[]|Removes the last value of a list.|SELECT array_pop_back([1, 2, 3]) AS a
        array_pop_front(list) -> ANY[]|Removes the first value of a list.|SELECT array_pop_front([1, 2, 3]) AS a
        list_contains(list, value) -> BOOLEAN|Tells whether a list has a value.|SELECT list_contains([1, 2], 2) AS a
        list_has(list, value) -> BOOLEAN|Tells whether a list has a value, like list_contains.|SELECT list_has([1, 2], 2) AS a
        list_has_all(list, values) -> BOOLEAN|Tells whether a list has every value of another one.|SELECT list_has_all([1, 2, 3], [1, 3]) AS a
        list_has_any(list, values) -> BOOLEAN|Tells whether two lists share a value.|SELECT list_has_any([1, 2], [2, 9]) AS a
        list_position(list, value) -> INTEGER|Returns the place of a value, counted from 1.|SELECT list_position(['a', 'b'], 'b') AS a
        list_indexof(list, value) -> INTEGER|Returns the place of a value, like list_position.|SELECT list_indexof(['a', 'b'], 'b') AS a
        list_extract(list, index) -> ANY|Returns one value, counted from 1. A negative number counts from the end.|SELECT list_extract([4, 5, 6], -1) AS a
        list_element(list, index) -> ANY|Returns one value, like list_extract.|SELECT list_element([4, 5, 6], 2) AS a
        list_slice(list, start, end, step) -> ANY[]|Returns a part of a list.|SELECT list_slice([4, 5, 6], 1, 2) AS a
        list_sort(list, order, nulls) -> ANY[]|Sorts the values of a list.|SELECT list_sort([3, 1, 2], 'DESC') AS a
        list_reverse_sort(list, nulls) -> ANY[]|Sorts the values of a list with the largest one first.|SELECT list_reverse_sort([3, 1, 2]) AS a
        list_reverse(list) -> ANY[]|Turns the order of the values around.|SELECT list_reverse([1, 2, 3]) AS a
        list_distinct(list) -> ANY[]|Returns the different values of a list, without nulls.|SELECT list_distinct([1, 1, 2]) AS a
        list_unique(list) -> BIGINT|Counts the different values of a list.|SELECT list_unique([1, 1, 2]) AS a
        list_intersect(list, values) -> ANY[]|Returns the values that two lists share.|SELECT list_intersect([1, 2], [2, 3]) AS a
        list_resize(list, size, fill) -> ANY[]|Cuts a list, or fills it up to a size.|SELECT list_resize([1, 2], 4, 0) AS a
        list_select(list, indexes) -> ANY[]|Returns the values at some places.|SELECT list_select(['a', 'b', 'c'], [3, 1]) AS a
        list_where(list, conditions) -> ANY[]|Returns the values whose place in a second list is true.|SELECT list_where([1, 2, 3], [true, false, true]) AS a
        list_grade_up(list, order, nulls) -> BIGINT[]|Returns the places of the values in sorted order.|SELECT list_grade_up([30, 10, 20]) AS a
        grade_up(list, order, nulls) -> BIGINT[]|Returns the places of the values in sorted order, like list_grade_up.|SELECT grade_up([30, 10, 20]) AS a
        list_distance(first, second) -> DOUBLE|Returns the straight distance between two points or vectors.|SELECT list_distance([0.0, 0.0], [3.0, 4.0]) AS a
        list_dot_product(first, second) -> DOUBLE|Multiplies two vectors value by value and adds the results.|SELECT list_dot_product([1.0, 2.0], [3.0, 4.0]) AS a
        list_inner_product(first, second) -> DOUBLE|Multiplies two vectors and adds the results, like list_dot_product.|SELECT list_inner_product([1.0, 2.0], [3.0, 4.0]) AS a
        list_negative_dot_product(first, second) -> DOUBLE|Returns the negative dot product, smallest for the most similar vector.|SELECT list_negative_dot_product([1.0, 2.0], [3.0, 4.0]) AS a
        list_negative_inner_product(first, second) -> DOUBLE|Returns the negative dot product, like list_negative_dot_product.|SELECT list_negative_inner_product([1.0, 2.0], [3.0, 4.0]) AS a
        list_cosine_similarity(first, second) -> DOUBLE|Returns how much two vectors point in the same direction, from -1 to 1.|SELECT list_cosine_similarity([1.0, 0.0], [1.0, 1.0]) AS a
        list_cosine_distance(first, second) -> DOUBLE|Returns 1 minus the cosine similarity of two vectors.|SELECT list_cosine_distance([1.0, 0.0], [1.0, 1.0]) AS a
        array_cross_product(first, second) -> DOUBLE[]|Returns the vector that stands at a right angle to two others in space.|SELECT array_cross_product([1.0, 0.0, 0.0], [0.0, 1.0, 0.0]) AS a
        array_length(list, dimension) -> INTEGER|Counts the values of a list.|SELECT array_length([4, 5, 6]) AS a
        array_lower(list, dimension) -> INTEGER|Returns the place of the first value of a list, which is 1.|SELECT array_lower([4, 5, 6], 1) AS a
        array_upper(list, dimension) -> INTEGER|Returns the place of the last value of a list.|SELECT array_upper([4, 5, 6], 1) AS a
        array_ndims(list) -> INTEGER|Counts how deep lists lie inside each other.|SELECT array_ndims([[1], [2]]) AS a
        array_to_string(list, separator) -> VARCHAR|Joins the values of a list.|SELECT array_to_string([1, 2, 3], '-') AS a
        array_to_string_comma_default(list) -> VARCHAR|Joins the values of a list with commas.|SELECT array_to_string_comma_default([1, 2, 3]) AS a
        flatten(lists) -> ANY[]|Joins the lists inside a list.|SELECT flatten([[1, 2], [3]]) AS a
        generate_subscripts(list, dimension) -> TABLE|Returns one row for each place of a list.|SELECT * FROM generate_subscripts([4, 5, 6], 1)
        #Maps, structs and unions
        map(keys, values) -> MAP|Creates a map from a list of keys and a list of values.|SELECT map(['a', 'b'], [1, 2]) AS a
        map_from_entries(entries) -> MAP|Creates a map from a list of pairs.|SELECT map_from_entries([{'k': 'a', 'v': 1}]) AS a
        map_concat(first, second) -> MAP|Joins two maps. The second one wins when both have a key.|SELECT map_concat(MAP {'a': 1}, MAP {'b': 2}) AS a
        map_entries(map) -> STRUCT[]|Returns the pairs of a map.|SELECT map_entries(MAP {'a': 1}) AS a
        map_keys(map) -> ANY[]|Returns the keys of a map.|SELECT map_keys(MAP {'a': 1}) AS a
        map_values(map) -> ANY[]|Returns the values of a map.|SELECT map_values(MAP {'a': 1}) AS a
        map_contains(map, key) -> BOOLEAN|Tells whether a map has a key.|SELECT map_contains(MAP {'a': 1}, 'a') AS a
        map_contains_value(map, value) -> BOOLEAN|Tells whether a map has a value.|SELECT map_contains_value(MAP {'a': 1}, 1) AS a
        map_contains_entry(map, key, value) -> BOOLEAN|Tells whether a map has a pair.|SELECT map_contains_entry(MAP {'a': 1}, 'a', 1) AS a
        map_extract(map, key) -> ANY[]|Returns the value of a key as a list, which is empty for a missing key.|SELECT map_extract(MAP {'a': 1}, 'a') AS a
        map_extract_value(map, key) -> ANY|Returns the value of a key, or null.|SELECT map_extract_value(MAP {'a': 1}, 'a') AS a
        element_at(map, key) -> ANY[]|Returns the value of a key as a list, like map_extract.|SELECT element_at(MAP {'a': 1}, 'a') AS a
        cardinality(map) -> BIGINT|Counts the pairs of a map.|SELECT cardinality(MAP {'a': 1}) AS a
        struct_pack(name := value, ...) -> STRUCT|Creates a value with named fields.|SELECT struct_pack(x := 1, y := 2) AS a
        row(value, ...) -> STRUCT|Creates a value with fields that have no names.|SELECT row(1, 'a') AS a
        struct_extract(struct, name) -> ANY|Returns a field.|SELECT struct_extract({'x': 1}, 'x') AS a
        struct_extract_at(struct, index) -> ANY|Returns a field by its place, counted from 1.|SELECT struct_extract_at({'x': 1}, 1) AS a
        struct_insert(struct, name := value) -> STRUCT|Adds a field.|SELECT struct_insert({'x': 1}, y := 2) AS a
        struct_update(struct, name := value) -> STRUCT|Changes or adds a field.|SELECT struct_update({'x': 1}, x := 2) AS a
        struct_concat(struct, ...) -> STRUCT|Joins the fields of structs.|SELECT struct_concat({'x': 1}, {'y': 2}) AS a
        struct_keys(struct) -> VARCHAR[]|Returns the names of the fields.|SELECT struct_keys({'x': 1}) AS a
        struct_values(struct) -> ANY|Returns the values of the fields.|SELECT struct_values({'x': 1}) AS a
        struct_contains(struct, value) -> BOOLEAN|Tells whether a struct without names has a value.|SELECT struct_contains(row(1, 2), 2) AS a
        struct_position(struct, value) -> INTEGER|Returns the place of a value in a struct without names.|SELECT struct_position(row(1, 2), 2) AS a
        struct_indexof(struct, value) -> INTEGER|Returns the place of a value, like struct_position.|SELECT struct_indexof(row(1, 2), 2) AS a
        remap_struct(struct, target, mapping, defaults) -> STRUCT|Renames and completes fields so that a struct fits another one.|SELECT remap_struct({'x': 1}, {'y': 0}, {'y': 'x'}, NULL) AS a
        union_value(name := value) -> UNION|Creates a value that remembers which of several types it has.|SELECT union_value(number := 1) AS a
        union_tag(union) -> VARCHAR|Returns the name of the type that a union holds.|SELECT union_tag(union_value(number := 1)) AS a
        union_extract(union, name) -> ANY|Returns the value of a union when it has the named type.|SELECT union_extract(union_value(number := 1), 'number') AS a
        #JSON
        json_extract(json, path) -> JSON|Returns a part of a JSON value.|SELECT json_extract('{"a": 1}', '$.a') AS a
        json_extract_string(json, path) -> VARCHAR|Returns a part of a JSON value as text.|SELECT json_extract_string('{"a": "x"}', '$.a') AS a
        to_json(value) -> JSON|Converts a value to JSON.|SELECT to_json([1, 2]) AS a
        json_each(json) -> TABLE|Returns a row for each member of a JSON value.|SELECT * FROM json_each('{"a": 1}')
        json_tree(json) -> TABLE|Returns a row for each value inside a JSON value.|SELECT * FROM json_tree('{"a": 1}')
        row_to_json(struct) -> JSON|Converts a structure to JSON.|SELECT row_to_json({'a': 1}) AS a
        array_to_json(list) -> JSON|Converts a list to JSON.|SELECT array_to_json([1, 2]) AS a
        json_group_array(value) -> JSON|Collects the values of a group as a JSON array.|SELECT json_group_array(v) AS a FROM range(3) t(v)
        json_group_object(key, value) -> JSON|Collects the values of a group as a JSON object.|SELECT json_group_object(v::VARCHAR, v) AS a FROM range(3) t(v)
        json_group_structure(json) -> JSON|Describes the common structure of the JSON values of a group.|SELECT json_group_structure('{"a": 1}') AS a
        variant_group_array(value) -> VARIANT|Collects the values of a group as one variant.|SELECT variant_group_array(v) AS a FROM range(3) t(v)
        variant_group_object(key, value) -> VARIANT|Collects named values of a group as one variant.|SELECT variant_group_object(v::VARCHAR, v) AS a FROM range(3) t(v)
        variant_extract(variant, path) -> VARIANT|Returns a part of a variant.|SELECT variant_extract({'a': 1}::VARIANT, 'a') AS a
        variant_extract_string(variant, path) -> VARCHAR|Returns a part of a variant as text.|SELECT variant_extract_string({'a': 'x'}::VARIANT, 'a') AS a
        variant_type(variant) -> VARCHAR|Returns the kind of value that a variant holds.|SELECT variant_type({'a': 1}::VARIANT) AS a
        variant_typeof(variant) -> VARCHAR|Returns the type of a variant with the names of its fields.|SELECT variant_typeof({'a': 1}::VARIANT) AS a
        variant_keys(variant) -> VARCHAR[]|Lists the names of the fields of a variant.|SELECT variant_keys({'a': 1, 'b': 2}::VARIANT) AS a
        variant_array_length(variant) -> BIGINT|Counts the elements of a list in a variant.|SELECT variant_array_length([1, 2]::VARIANT) AS a
        variant_exists(variant, path) -> BOOLEAN|Tells whether a variant has a part.|SELECT variant_exists({'a': 1}::VARIANT, 'a') AS a
        variant_contains(variant, part) -> BOOLEAN|Tells whether a variant contains another one.|SELECT variant_contains({'a': 1, 'b': 2}::VARIANT, {'a': 1}::VARIANT) AS a
        variant_normalize(variant) -> VARIANT|Writes a variant with its fields in a fixed order.|SELECT variant_normalize({'b': 1, 'a': 2}::VARIANT) AS a
        variant_comparator(variant) -> BLOB|Returns bytes that sort in the same order as the variants.|SELECT variant_comparator(1::VARIANT) AS a
        json(text) -> JSON|Checks a text and writes it as compact JSON.|SELECT json('{"a": 1}') AS a
        json_valid(text) -> BOOLEAN|Tells whether a text is JSON.|SELECT json_valid('{"a": 1}') AS a
        json_type(json, path) -> VARCHAR|Returns the type of a JSON value.|SELECT json_type('{"a": 1}', '$.a') AS a
        json_value(json, path) -> JSON|Returns a single value of a document, or null for an object or a list.|SELECT json_value('{"a": 1}', '$.a') AS a
        json_exists(json, path) -> BOOLEAN|Tells whether a document has a path.|SELECT json_exists('{"a": 1}', '$.a') AS a
        json_contains(json, part) -> BOOLEAN|Tells whether a document contains another one.|SELECT json_contains('{"a": 1, "b": 2}', '{"a": 1}') AS a
        json_extract_path(json, path) -> JSON|Returns a part of a document, like json_extract.|SELECT json_extract_path('{"a": 1}', '$.a') AS a
        json_extract_path_text(json, path) -> VARCHAR|Returns a part of a document as text, like json_extract_string.|SELECT json_extract_path_text('{"a": "b"}', '$.a') AS a
        json_keys(json, path) -> VARCHAR[]|Returns the names in an object.|SELECT json_keys('{"a": 1, "b": 2}') AS a
        json_array_length(json, path) -> UBIGINT|Counts the values of a JSON list.|SELECT json_array_length('[1, 2, 3]') AS a
        json_array(value, ...) -> JSON|Creates a JSON list.|SELECT json_array(1, 'a') AS a
        json_object(key, value, ...) -> JSON|Creates a JSON object.|SELECT json_object('a', 1) AS a
        json_quote(value) -> JSON|Writes a value as JSON.|SELECT json_quote('a') AS a
        json_set(json, path, value) -> JSON|Changes or adds a value.|SELECT json_set('{"a": 1}', '$.b', 2) AS a
        json_insert(json, path, value) -> JSON|Adds a value unless the path exists.|SELECT json_insert('{"a": 1}', '$.b', 2) AS a
        json_replace(json, path, value) -> JSON|Changes a value when the path exists.|SELECT json_replace('{"a": 1}', '$.a', 2) AS a
        json_remove(json, path) -> JSON|Removes a value.|SELECT json_remove('{"a": 1, "b": 2}', '$.b') AS a
        json_merge_patch(json, changes) -> JSON|Applies the changes of another document. A null in it removes a name.|SELECT json_merge_patch('{"a": 1}', '{"b": 2}') AS a
        json_merge_patch_diff(first, second) -> JSON|Returns the changes that turn one document into another.|SELECT json_merge_patch_diff('{"a": 1}', '{"a": 2}') AS a
        json_deep_merge(first, second) -> JSON|Joins two documents and the objects inside them.|SELECT json_deep_merge('{"a": {"x": 1}}', '{"a": {"y": 2}}') AS a
        json_strip_nulls(json) -> JSON|Removes the names whose value is null.|SELECT json_strip_nulls('{"a": 1, "b": null}') AS a
        json_normalize(json) -> JSON|Writes equal documents in the same way, with sorted names.|SELECT json_normalize('{"b": 1, "a": 2}') AS a
        json_pretty(json) -> VARCHAR|Writes a document on several lines.|SELECT json_pretty('{"a": [1, 2]}') AS a
        json_structure(json) -> JSON|Returns the types in a document.|SELECT json_structure('{"a": 1}') AS a
        json_transform(json, structure) -> ANY|Reads a document as typed values.|SELECT json_transform('{"a": 1}', '{"a": "INTEGER"}') AS a
        from_json(json, structure) -> ANY|Reads a document as typed values, like json_transform.|SELECT from_json('{"a": 1}', '{"a": "INTEGER"}') AS a
        json_transform_strict(json, structure) -> ANY|Reads a document as typed values and fails when a value does not fit.|SELECT json_transform_strict('{"a": 1}', '{"a": "INTEGER"}') AS a
        from_json_strict(json, structure) -> ANY|Reads a document as typed values and fails when a value does not fit.|SELECT from_json_strict('{"a": 1}', '{"a": "INTEGER"}') AS a
        #Enumerations
        enum_code(value) -> INTEGER|Returns the number of an enumeration value.
        enum_first(value) -> VARCHAR|Returns the first value of the enumeration of a value.
        enum_last(value) -> VARCHAR|Returns the last value of the enumeration of a value.
        enum_range(value) -> VARCHAR[]|Returns every value of the enumeration of a value.
        enum_range_boundary(first, last) -> VARCHAR[]|Returns the values between two values of an enumeration.
        #File metadata
        parquet_file_metadata(path) -> TABLE|Shows file-level metadata such as row counts. Use QueryFilesSqlAsync.|SELECT * FROM reactivedb_functions() WHERE function_name='parquet_file_metadata'
        parquet_kv_metadata(path) -> TABLE|Shows key-value metadata from Parquet footers. Use QueryFilesSqlAsync.|SELECT * FROM reactivedb_functions() WHERE function_name='parquet_kv_metadata'
        parquet_metadata(path) -> TABLE|Shows Parquet row groups and column chunk metadata. Use QueryFilesSqlAsync.|SELECT * FROM reactivedb_functions() WHERE function_name='parquet_metadata'
        read_xlsx(path) -> TABLE|Reads a worksheet using the column layout and sheet selected by a host-registered reader.|SELECT * FROM reactivedb_functions() WHERE function_name='read_xlsx'
        read_avro(path) -> TABLE|Reads an Avro container file using a host-registered reader and declared columns.|SELECT * FROM reactivedb_functions() WHERE function_name='read_avro'
        read_orc(path) -> TABLE|Reads an ORC file using a host-registered reader and declared columns.|SELECT * FROM reactivedb_functions() WHERE function_name='read_orc'
        iceberg_scan(path) -> TABLE|Reads an Iceberg metadata file using a host-registered reader and snapshot selection.|SELECT * FROM reactivedb_functions() WHERE function_name='iceberg_scan'
        delta_scan(path) -> TABLE|Reads a Delta table directory at the version selected by a host-registered reader.|SELECT * FROM reactivedb_functions() WHERE function_name='delta_scan'
        parquet_schema(path) -> TABLE|Shows the schema recorded in Parquet footers. Use QueryFilesSqlAsync.|SELECT * FROM reactivedb_functions() WHERE function_name='parquet_schema'
        #Tables
        histogram_values(relation, column, bin_count, technique) -> TABLE|Shows histogram boundaries and counts.|WITH t AS (SELECT * FROM range(5) r(i)) SELECT * FROM histogram_values(t, i, 2)
        query_table(relation, by_name) -> TABLE|Reads named relations, optionally aligning columns by name.|CREATE TABLE orders(id INTEGER); SELECT * FROM query_table('orders')
        pragma_storage_info(table_name, include_segment_info) -> TABLE|Shows table and segment storage.|CREATE TABLE orders(id INTEGER); SELECT * FROM pragma_storage_info('orders', true)
        pragma_table_info(table_name) -> TABLE|Shows column definitions for a table.|CREATE TABLE orders(id INTEGER); SELECT * FROM pragma_table_info('orders')
        reactivedb_pragma_database_list() -> TABLE|Lists open and attached databases.|SELECT * FROM pragma_database_list()
        reactivedb_pragma_show_tables() -> TABLE|Lists visible tables.|SELECT * FROM pragma_show_tables()
        reactivedb_pragma_show_tables_expanded() -> TABLE|Lists tables with their catalogs, schemas and columns.|SELECT * FROM pragma_show_tables_expanded()
        reactivedb_pragma_version() -> TABLE|Returns version information for ReactiveDB.|SELECT * FROM pragma_version()
        reactivedb_pragma_platform() -> TABLE|Returns the runtime platform.|SELECT * FROM pragma_platform()
        range(start, stop, step) -> TABLE|Returns numbers up to, but without, the end.|SELECT * FROM range(3)
        generate_series(start, stop, step) -> TABLE|Returns numbers up to and with the end.|SELECT * FROM generate_series(1, 3)
        sql_tokenize(sql) -> TABLE|Divides a SQL text into its words and symbols.|SELECT * FROM sql_tokenize('SELECT 1')
        pg_timezone_names() -> TABLE|Lists the time zones.|SELECT * FROM pg_timezone_names() LIMIT 3
        regexp_split_to_table(text, pattern) -> TABLE|Returns a row for each part of a divided text.|SELECT * FROM regexp_split_to_table('a,b', ',')
        repeat_row(value, ..., num_rows) -> TABLE|Repeats a row.|SELECT * FROM repeat_row(1, 'a', num_rows = 2)
        reactivedb_database_size() -> TABLE|Shows the size of the open databases.|SELECT * FROM reactivedb_database_size()
        reactivedb_tables() -> TABLE|Lists the tables with their estimated number of rows.|SELECT * FROM reactivedb_tables()
        reactivedb_columns() -> TABLE|Lists the columns of every table.|SELECT * FROM reactivedb_columns()
        reactivedb_views() -> TABLE|Lists the views and their queries.|SELECT * FROM reactivedb_views()
        reactivedb_indexes() -> TABLE|Lists the indexes.|SELECT * FROM reactivedb_indexes()
        reactivedb_index_methods() -> TABLE|Lists spatial, vector and collation indexes with their method, state and version.|SELECT * FROM reactivedb_index_methods()
        reactivedb_constraints() -> TABLE|Lists keys, foreign keys and checks.|SELECT * FROM reactivedb_constraints()
        reactivedb_schemas() -> TABLE|Lists the schemas.|SELECT * FROM reactivedb_schemas()
        reactivedb_databases() -> TABLE|Lists the open and attached databases.|SELECT * FROM reactivedb_databases()
        reactivedb_sequences() -> TABLE|Lists the sequences.|SELECT * FROM reactivedb_sequences()
        reactivedb_types() -> TABLE|Lists the data types.|SELECT * FROM reactivedb_types()
        reactivedb_functions() -> TABLE|Lists the functions.|SELECT * FROM reactivedb_functions()
        reactivedb_settings() -> TABLE|Lists the settings with their values.|SELECT * FROM reactivedb_settings()
        reactivedb_variables() -> TABLE|Lists the values stored with SET VARIABLE.|SELECT * FROM reactivedb_variables()
        reactivedb_rejects() -> TABLE|Lists the records that read_csv left out with store_rejects = true. RESET REJECTS clears the list.|SELECT * FROM reactivedb_rejects()
        reactivedb_reject_scans() -> TABLE|Lists the files with stored rejects, their read options and the number of records left out.|SELECT * FROM reactivedb_reject_scans()
        reactivedb_logs() -> TABLE|Lists the stored log entries. SET enable_logging = true starts the log.|SELECT * FROM reactivedb_logs()
        reactivedb_log_status() -> TABLE|Shows the state of the log and how many entries it dropped.|SELECT * FROM reactivedb_log_status()
        reactivedb_dependencies() -> TABLE|Lists which objects need others.|SELECT * FROM reactivedb_dependencies()
        reactivedb_prepared_statements() -> TABLE|Lists the statements stored with PREPARE.|SELECT * FROM reactivedb_prepared_statements()
        reactivedb_keywords() -> TABLE|Lists the words with a meaning in SQL.|SELECT * FROM reactivedb_keywords()
        reactivedb_version() -> TABLE|Returns the version of ReactiveDB.|SELECT * FROM reactivedb_version()
        pragma_version() -> TABLE|Returns the version of ReactiveDB and of its source.|SELECT * FROM pragma_version()
        pragma_database_size() -> TABLE|Shows how much space the database uses in its file and in memory.|SELECT * FROM pragma_database_size()
        pragma_metadata_info() -> TABLE|Shows how the database file is built.|SELECT * FROM pragma_metadata_info()
        pragma_platform() -> TABLE|Returns the system that ReactiveDB runs on.|SELECT * FROM pragma_platform()
        pragma_database_list() -> TABLE|Lists the open and attached databases with their files.|SELECT * FROM pragma_database_list()
        pragma_show_tables() -> TABLE|Lists the names of the tables and views.|SELECT * FROM pragma_show_tables()
        pragma_show_tables_expanded() -> TABLE|Lists the tables and views with their columns and types.|SELECT * FROM pragma_show_tables_expanded()
        """;
}
