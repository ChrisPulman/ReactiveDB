// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Pins the order of each supported locale to its CLDR 46 rules.</summary>
public sealed class LocaleCollationOrderTests
{
    /// <summary>Checks that every listed text sorts strictly before all later ones, in comparisons and sort keys.</summary>
    /// <param name="locale">Collation name.</param>
    /// <param name="ordered">Texts in ascending order, separated by spaces.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("root", "_ - 1 2 a A ª á Á ä æ b d đ ð e o ø œ s ß t z þ α ά б и й")]
    [Arguments("en", "co-op coop COOP cote coté côte côté")]
    [Arguments("de", "Ofen öffnen Öffnung Ofz Strasse Straße Strasser")]
    [Arguments("fr", "cote coté côte côté ŒUFS oeuvre")]
    [Arguments("it", "perche perché perchè perciò")]
    [Arguments("nl", "ij IJ ĳs ik y")]
    [Arguments("pt", "avó avô avoado caca caça cacau")]
    [Arguments("es", "canto caña cañón caos nz ñ Ñ o")]
    [Arguments("sv", "d D đ Đ ð Ð e t þ Þ u y ü Ü ű z å Å ä Ä æ Æ ę ö Ö ø Ø ő œ ô Ô ǀ")]
    [Arguments("da", "D d Đ đ Ð ð oe œ TH Th Þ th þ Y y Ü ü Z z Æ æ Ä ä Ø ø Ö ö Ő ő Å AA Aa å aa ǀ")]
    [Arguments("nb", "d D đ Đ ð Ð th þ y ü Ü z æ Æ ä Ä ę ø Ø ö Ö ő œ å Å aa Aa AA ǀ")]
    [Arguments("fi", "d đ Đ dz g ǥ Ǥ h n ŋ Ŋ o t ŧ Ŧ v w y ü Ü z ʒ Ʒ å Å ä Ä æ Æ ö Ö ø Ø ǀ")]
    [Arguments("pl", "a A ą Ą b c ć Ć d e ę f l ł Ł m n ń o ó Ó p s ś t z ź Ź ż Ż")]
    [Arguments("cs", "c cz č Č d h hz ch cH Ch CH i r ř Ř s š Š z ž Ž")]
    [Arguments("tr", "c ç Ç d g ğ Ğ h ı I i İ j o ö Ö p s ş Ş t u ü Ü v")]
    public async Task Fixtures(string locale, string ordered)
    {
        var policy = SqlCollation.Parse(locale);
        var texts = ordered.Split(' ');
        for (var left = 0; left < texts.Length; left++)
        {
            for (var right = left + 1; right < texts.Length; right++)
            {
                var label = $"{texts[left]} < {texts[right]}";
                await Assert.That(policy.Compare(texts[left], texts[right])).IsLessThan(0).Because(label);
                await Assert.That(policy.Compare(texts[right], texts[left])).IsGreaterThan(0).Because(label);
                await Assert.That(policy.SortKey(texts[left]).AsSpan().SequenceCompareTo(policy.SortKey(texts[right]))).IsLessThan(0).Because(label);
            }
        }
    }

    /// <summary>Keeps precomposed and decomposed text equal at every strength, including tailored letters.</summary>
    /// <param name="locale">Locale name.</param>
    /// <param name="composed">Precomposed text.</param>
    /// <param name="decomposed">Canonically equivalent text.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("fr", "Élève", "E\u0301le\u0300ve")]
    [Arguments("sv", "Å", "A\u030A")]
    [Arguments("sv", "\u212B", "A\u030A")]
    [Arguments("sv", "ạ\u030A", "å\u0323")]
    [Arguments("tr", "İ", "I\u0307")]
    [Arguments("tr", "I\u0323\u0307", "İ\u0323")]
    [Arguments("pl", "ą́", "á\u0328")]
    [Arguments("cs", "ǰ", "j\u030C")]
    [Arguments("root", "й", "и\u0306")]
    [Arguments("root", "각", "\u1100\u1161\u11A8")]
    public async Task CanonicalEquivalence(string locale, string composed, string decomposed)
    {
        foreach (var modifier in new[] { string.Empty, ".primary", ".secondary", ".noaccent" })
        {
            var policy = SqlCollation.Parse(locale + modifier);
            await Assert.That(policy.Equals(composed, decomposed)).IsTrue();
            await Assert.That(policy.GetHashCode(composed)).IsEqualTo(policy.GetHashCode(decomposed));
            await Assert.That(policy.SortKey(composed)).IsEquivalentTo(policy.SortKey(decomposed), TUnit.Assertions.Enums.CollectionOrdering.Matching);
        }
    }

    /// <summary>Separates base letters, accents and case by strength.</summary>
    /// <param name="name">Collation name.</param>
    /// <param name="accent">Whether an accent makes a difference.</param>
    /// <param name="letterCase">Whether case makes a difference.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("de", true, true)]
    [Arguments("de.tertiary", true, true)]
    [Arguments("de.secondary", true, false)]
    [Arguments("de.nocase", true, false)]
    [Arguments("de.noaccent", false, true)]
    [Arguments("de.primary", false, false)]
    [Arguments("de.noaccent.nocase", false, false)]
    public async Task Strength(string name, bool accent, bool letterCase)
    {
        const string plain = "resume";
        var policy = SqlCollation.Parse(name);
        await Assert.That(policy.Equals(plain, "résumé")).IsEqualTo(!accent);
        await Assert.That(policy.Equals(plain, "RESUME")).IsEqualTo(!letterCase);
        await Assert.That(policy.Equals(plain, "resumes")).IsFalse();
        await Assert.That(policy.Equals("Apfel", "Äpfel")).IsEqualTo(!accent);
        await Assert.That(policy.Equals("a\u00AD\0b", "ab")).IsTrue();
    }

    /// <summary>Pairs the Turkish dotted and dotless letters with their own capitals.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TurkishLetters()
    {
        var turkish = SqlCollation.Parse("tr.nocase");
        await Assert.That(turkish.Equals("ı", "I")).IsTrue();
        await Assert.That(turkish.Equals("i", "İ")).IsTrue();
        await Assert.That(turkish.Equals("i", "I")).IsFalse();
        await Assert.That(turkish.Equals("ISPARTA", "ısparta")).IsTrue();
        await Assert.That(SqlCollation.Parse("en.nocase").Equals("i", "I")).IsTrue();
    }

    /// <summary>Applies contractions only where the locale defines them and never across an unrelated letter.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Contractions()
    {
        var danish = SqlCollation.Parse("da.primary");
        await Assert.That(danish.Equals("Aabenraa", "Åbenrå")).IsTrue();
        await Assert.That(danish.Equals("a\u0301a", "å\u0301")).IsFalse();
        await Assert.That(danish.Equals("aaa", "åa")).IsTrue();
        await Assert.That(SqlCollation.Parse("sv.primary").Equals("Aabenraa", "Åbenrå")).IsFalse();

        // Marks of one combining class block each other, so the ring does not reach the letter.
        var swedish = SqlCollation.Parse("sv");
        await Assert.That(swedish.Compare("a\u0301\u030A", "b")).IsLessThan(0);
        await Assert.That(swedish.Compare("a\u0323\u030A", "z")).IsGreaterThan(0);
        await Assert.That(swedish.Compare("a\u0323b", "z")).IsLessThan(0);
        var root = SqlCollation.Parse("root");
        await Assert.That(root.Compare("l·a", "la")).IsGreaterThan(0);
        await Assert.That(root.Compare("l", "l·")).IsLessThan(0);
    }

    /// <summary>Sorts scripts outside the embedded data after it, ideographs first.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ImplicitWeights()
    {
        var policy = SqlCollation.Parse("en");
        string[] ordered = ["я", "\U00017000", "\U0001B170", "\U00018B00", "一", "中", "\uFA0E", "\u3400", "\U00020000", "א", "あ", "\U00010330", "\U000F0000", "\uFFFD", "\uFFFF"];
        for (var index = 1; index < ordered.Length; index++)
        {
            await Assert.That(policy.Compare(ordered[index - 1], ordered[index])).IsLessThan(0).Because($"position {index}");
        }

        await Assert.That(policy.Equals("\uD800", "\uFFFD")).IsTrue();
    }
}
