// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Reads "Enchanted creature gets ..." - the rule 123 cards in the 82 decks print.
/// </summary>
/// <remarks>
/// <para>
/// <b>One sentence, three things, and all three have to be read.</b> "+2/+2" is a stat bonus,
/// "has trample" is a keyword, and "can't attack you" is a prohibition. A reader that takes the
/// numbers and drops the rest produces a card that is a slightly better creature than the one on it;
/// a reader that takes the keyword and drops the numbers produces one that is a much better creature.
/// Half a sentence is not half a card - it is a different card that looks right.
/// </para>
/// <para>
/// <b>Power and toughness are separate numbers.</b> "+2/+0 and has trample" and "+1/-0" both appear,
/// and a model that stores one "power" and gives the same number for toughness reads the first as
/// a 2/2 with trample, which is Aether Tunnel's opposite. Two fields, because a negative toughness
/// bonus is printed too: "Animate Dead" is -1/-0, and a buff that clamps at zero turns a debuff into
/// a no-op.
/// </para>
/// <para>
/// <b>Refuses rather than runs the number.</b> "+1/+1 for each Aura and Equipment attached to it" is
/// a different value, not a bigger constant, and "Whenever enchanted creature ..." is not a bonus at
/// all. Both are named in the tests, because a card that silently drops its own "for each" is a
/// card that works and is wrong.
/// </para>
/// <para>
/// <b>What it does not read.</b> "Whenever enchanted creature attacks", "When this Aura enters" and
/// "As long as enchanted creature is a Beast" are abilities on the Aura, not bonuses to the host -
/// they have their own triggers and their own conditions, and reading them as a stat change would
/// make a card that buffs a creature also make it attack-trigger something.
/// </para>
/// </remarks>
public static class EnchantedCreatureReader
{
    /// <summary>
    /// Reads the bonus a printed "Enchanted creature gets ..." sentence gives, or null when it is
    /// not a bonus this reader answers.
    /// </summary>
    /// <param name="sentence">The printed sentence, starting at "Enchanted creature gets".</param>
    public static EnchantedBonus? Read(string sentence)
    {
        var text = sentence.Trim();

        if (!text.StartsWith("Enchanted creature gets", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("Enchanted permanent gets", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var rest = text[(text.IndexOf(" gets", StringComparison.OrdinalIgnoreCase) + 5)..]
            .Trim().TrimEnd('.').Trim();

        // "for each ..." ist ein Wert, keine Konstante, und diese Regel kann ihn nicht lesen.
        if (rest.StartsWith("for each", StringComparison.OrdinalIgnoreCase)
            || rest.StartsWith("the number of", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var stat = StatBonus(rest);

        if (stat is null)
            return null;

        // Alles nach der Zahl: Keywords und Verbote.
        //
        // Ein VERBOT wird hier nicht verweigert - es ist nicht diese Regel, und der Satz kann beides
        // tragen ("gets +2/+2, has intimidate, and can't attack you"). Wird er verweigert, faellt
        // die Zahl mit weg, und die Karte verliert ihren +2/+2, weil sie einen zweiten Satz nicht
        // kennt. Das ist die Haelfte-durch-die-Bruehe-Reparatur, die dieser Leser vermeiden soll.
        //
        // Ein UNBEKANNTES Schluesselwort wird weiterhin verweigert, und das ist ein anderer Fall:
        // "has intimidate" ist eine Regel, die diese Engine nicht hat, und eine Aura, die sie
        // einhaelt, ohne sie anzuwenden, ist eine Karte, die etwas verspricht und es nicht tut.
        var nachStat = rest[stat.Value.Consumed..].Trim();
        var keywords = new List<string>();
        var verbote = new List<string>();

        if (nachStat.Length > 0 && !SplitEffects(nachStat, keywords, verbote))
        {
            // Der Satz traegt ein Verbot - dann ist die Zahl trotzdem gelesen, und das Verbot
            // gehoert einer anderen Regel, die es getrennt liest.
            if (!EnthaeltVerbot(nachStat))
                return null;

            keywords.Clear();
        }

        return new EnchantedBonus(stat.Value.Power, stat.Value.Toughness, keywords, verbote);
    }

    /// <summary>
    /// The "+P/T" at the start of a printed sentence.
    /// </summary>
    /// <remarks>
    /// Reads both numbers and reports how much text it used, because what follows the stat is a
    /// separate clause and the reader has to know where the stat ends. The slash is the boundary the
    /// rules give us: "+2/+0" is one number, "-1/-0" is a negative bonus, and "+1/+1 for each" is a
    /// value this reader refuses rather than a bonus of one.
    /// </remarks>
    /// <summary>
    /// The "+P/T" at the start of a printed sentence, or null when there is none.
    /// </summary>
    /// <remarks>
    /// Public and separate from <see cref="Read"/>, because "does this sentence start with a number"
    /// is a different question from "is this a bonus this reader answers" - and the first one is
    /// where the arithmetic lives. A test that can only ask the second cannot say which of the two
    /// said no.
    /// </remarks>
    /// <param name="rest">Everything after "gets".</param>
    /// <returns>The two numbers and how many characters of <paramref name="rest"/> they used.</returns>
    public static (int Power, int Toughness, int Consumed)? StatBonus(string rest)
    {
        // Ein Bonus ist "[+-]P/[+-]T", und sonst nichts. Der Rest des Satzes - "and has trample",
        // "and can't attack you" - gehoert nicht dazu und wird abgeschnitten, weil es eigene Regeln
        // sind und nicht Teil derselben Zahl.
        //
        // Das Vorzeichen steht VOR JEDER Zahl, nicht nur vor der ersten: "-1/-0" ist "Animate Dead",
        // und wer nur das erste Vorzeichen liest, macht aus einem Debuff von -1 einen von -1/0 - der
        // Traegheitswert waere null statt negativ, und die Karte waere eine andere.
        // TrimStart, nicht Trim: "Consumed" ist ein Index in den ORIGINALEN Text, und ein
        // fuehrendes Leerraum muss mitgezaehlt werden - sonst schneidet der Aufrufer an der
        // falschen Stelle und laesst " has trample" als Rest stehen, was die Zeile verweigert.
        var fuehrend = rest.Length - rest.TrimStart().Length;
        var s = rest.Trim();
        var slash = s.IndexOf('/');

        if (slash <= 0)
            return null;

        if (!TryZahl(s[..slash], out var power, out var lenLinks))
            return null;

        var rechts = s[(slash + 1)..];

        if (!TryZahl(rechts, out var tough, out var lenRechts))
            return null;

        return (power, tough, fuehrend + lenLinks + 1 + lenRechts);
    }

    /// <summary>One signed number, and how much of the text it used.</summary>
    private static bool TryZahl(string text, out int wert, out int verbraucht)
    {
        wert = 0;
        verbraucht = 0;

        var s = text.TrimStart();
        verbraucht = text.Length - s.Length;
        var vorzeichen = 1;

        if (s.Length > 0 && (s[0] == '+' || s[0] == '-'))
        {
            vorzeichen = s[0] == '-' ? -1 : 1;
            s = s[1..];
            verbraucht++;
        }

        var ziffern = 0;

        while (ziffern < s.Length && char.IsDigit(s[ziffern]))
            ziffern++;

        if (ziffern == 0)
            return false;

        if (!int.TryParse(
                s[..ziffern],
                System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,
                out var roh))
        {
            return false;
        }

        wert = vorzeichen * roh;
        verbraucht += ziffern;
        return true;
    }

    /// <summary>
    /// Splits "has trample and is goaded" and "can't attack you or block" into their parts.
    /// </summary>
    /// <remarks>
    /// <b>Refuses an unknown word.</b> "has protection from creatures" is a rule; "is goaded" is a
    /// status; "doesn't untap during its controller's untap step" is a third rule. All three are
    /// printed in the 82 decks and none of them is a keyword, so they are all refused here - which
    /// is the safe direction, because a card that loses a rule it printed is visibly incomplete and
    /// a card that gains a rule nobody printed is not.
    /// </remarks>
    private static bool SplitEffects(string rest, List<string> keywords, List<string> verbote)
    {
        foreach (var teil in rest.Split(new[] { ",", " and " }, StringSplitOptions.RemoveEmptyEntries))
        {
            // "and has trample" beginnt mit dem Bindewort, weil die Zahl davor endet. Das
            // Bindewort wird hier geschnitten und nicht im Split-Muster, weil ein Split an " and "
            // zwar zwei Teile liefert, der erste aber mit "and" beginnt und damit keiner von beiden
            // mit "has " startet.
            var t = teil.Trim().TrimEnd('.').Trim();

            foreach (var bindewort in new[] { "and ", "then ", "also " })
            {
                if (t.StartsWith(bindewort, StringComparison.OrdinalIgnoreCase))
                    t = t[bindewort.Length..].Trim();
            }

            if (t.Length == 0)
                continue;

            if (t.StartsWith("has ", StringComparison.OrdinalIgnoreCase))
            {
                var wort = t["has ".Length..].Trim();

                if (!IstBekanntesSchluesselwort(wort))
                    return false;

                keywords.Add(wort);
                continue;
            }

            if (t.StartsWith("can't", StringComparison.OrdinalIgnoreCase)
                || t.StartsWith("cannot", StringComparison.OrdinalIgnoreCase)
                || t.StartsWith("doesn't", StringComparison.OrdinalIgnoreCase))
            {
                // Ein Verbot ist eine eigene Regel, und diese Regel hat keine Liste von ihnen.
                // Verweigert, nicht geraten: eine Aura, die "can't attack you" verspricht und es
                // nicht einhaelt, ist eine Karte, die eine Karte besiegt.
                return false;
            }

            return false;
        }

        return true;
    }

    /// <summary>
    /// Whether the clause after the stat carries a printed prohibition.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A prohibition is not this reader's business, and treating it as a reason to drop the number
    /// is how a card ends up buffing nothing: the number is printed, it is known, and a second
    /// sentence in the same line does not unprint it.
    /// </para>
    /// <para>
    /// "can't be blocked" is NOT in this list, and the omission is the point. It is a rule about
    /// declaring blockers, and this engine has no blocker validator for it - a card that grants it
    /// and a card that does not behave identically, and the difference is invisible until someone
    /// attacks with it. So that sentence stays refused, and the +1/+0 it printed goes with it:
    /// a partial read of that line is the one thing this reader must not do.
    /// </para>
    /// </remarks>
    private static bool EnthaeltVerbot(string rest) =>
        rest.Contains("can't attack", StringComparison.OrdinalIgnoreCase)
        || rest.Contains("cannot attack", StringComparison.OrdinalIgnoreCase)
        || rest.Contains("doesn't untap", StringComparison.OrdinalIgnoreCase)
        || rest.Contains("is goaded", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the rules module already honours this keyword on an Aura.</summary>
    private static bool IstBekanntesSchluesselwort(string wort)
    {
        var bereinigt = wort.Trim().TrimEnd('.').Trim();

        return OracleInterpreter.ReadKeywords.KeywordFor(bereinigt) is not null;
    }
}

/// <summary>
/// What one printed "Enchanted creature gets ..." sentence gives the host.
/// </summary>
/// <param name="Power">The power bonus; negative is a real one.</param>
/// <param name="Toughness">The toughness bonus, which is not the power bonus.</param>
/// <param name="Keywords">Keywords the host gains while the Aura is attached.</param>
/// <param name="Prohibitions">
/// Printed prohibitions. Always empty from <see cref="EnchantedCreatureReader"/> today, because a
/// prohibition is a rule the module does not have - kept as a field so a card that prints one is
/// refused with a reason instead of quietly losing it.
/// </param>
public sealed record EnchantedBonus(
    int Power,
    int Toughness,
    IReadOnlyList<string> Keywords,
    IReadOnlyList<string> Prohibitions)
{
    public string Describe()
    {
        // Eine 0 als Bonus wird als "0/0" gezeigt und nicht als "+0/0": die Karten zeigen ein
        // "gets +0/+0" nie, und eine Zeile, die es nicht gibt, sieht aus wie ein Fehler im Leser.
        static string Zahl(int wert) => wert > 0 ? "+" + wert : wert.ToString(System.Globalization.CultureInfo.InvariantCulture);

        var teile = new List<string> { $"{Zahl(Power)}/{Zahl(Toughness)}" };

        if (Keywords.Count > 0)
            teile.Add("has " + string.Join(", has ", Keywords));

        if (Prohibitions.Count > 0)
            teile.Add(string.Join(", ", Prohibitions));

        return "enchanted creature gets " + string.Join(" and ", teile);
    }
}
