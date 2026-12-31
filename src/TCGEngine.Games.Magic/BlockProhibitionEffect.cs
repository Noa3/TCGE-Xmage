// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>What a printed "can't be blocked" sentence allows.</summary>
/// <remarks>
/// Three printed forms, one rule: "can't be blocked", "is unblockable", and "can't be blocked
/// except by creatures with defender". The last one names an exception, and the exception is the
/// whole difference between a card nothing can stop and a card only ground creatures can stop.
/// </remarks>
public enum BlockProhibitionScope
{
    /// <summary>Nothing blocks it. "can't be blocked", "is unblockable".</summary>
    Nobody,

    /// <summary>
    /// Only creatures carrying one of the printed keywords may block.
    /// "except by creatures with flying or reach", "except by creatures with defender".
    /// </summary>
    ExceptByKeywords,
}

/// <summary>
/// "Enchanted creature can't be blocked" - three printed forms, nine sentences in the 82 decks.
/// </summary>
/// <remarks>
/// <para>
/// <b>The sibling of the attack prohibition, and the same trap.</b> It is not a keyword and not a
/// stat: it is checked where a blocker is named, in <c>ValidateBlock</c>, and nowhere else. A reader
/// that treated it as a keyword would give the creature an ability the rules do not have - and the
/// game would look right until someone tried to block it.
/// </para>
/// <para>
/// <b>Two sentences mean two rules, and the card is only half-usable without both.</b> "Vow of
/// Malice" prints "+2/+2, has intimidate, and can't attack you"; "Geist of St. Vengance" prints
/// "has defender and can't be blocked". Read the stat and drop the block rule, the card is a buff
/// that can be stopped. Read the block rule and drop the stat, the card is a wall with the wrong
/// numbers. Neither is the card.
/// </para>
/// <para>
/// <b>"except by" is not a weaker form.</b> "can't be blocked except by creatures with defender"
/// still has defenders on the board as a real answer, and a reader that collapsed it into
/// "unblockable" would make Spectral Grasp immune to a defender it was specifically written to be
/// beatable by. The exception is stored, not dropped - a prohibition whose exception nobody can
/// name is a prohibition nobody can plan around.
/// </para>
/// <para>
/// <b>"All creatures able to block enchanted creature do so" is refused, and named in the tests.</b>
/// That is a requirement on the <i>defending</i> player - a rule the defending player cannot opt out
/// of - and the blocker validator is the wrong place for it, because it is not a statement about one
/// assignment. A validator that rejected every legal defence because the card demands all of them
/// would make the card unplayable, not powerful.
/// </para>
/// </remarks>
public sealed class BlockProhibitionEffect : EffectComponent
{
    private BlockProhibitionEffect(BlockProhibitionScope scope, IReadOnlyList<string> ausnahmen)
    {
        Scope = scope;
        Ausnahmen = ausnahmen;
    }

    /// <summary>Whether the exception is read or not.</summary>
    public BlockProhibitionScope Scope { get; }

    /// <summary>
    /// The printed keyword an exception names, or null when the sentence names none.
    /// </summary>
    /// <remarks>
    /// Null and "defender" are different states and both are reachable. "can't be blocked" has no
    /// exception; "can't be blocked except by creatures with defender" has one, and it is honoured
    /// through the rules module's own keyword table, so a keyword the engine does not know is
    /// refused here instead of becoming an exception that nothing can satisfy.
    /// </remarks>
    public IReadOnlyList<string> Ausnahmen { get; }

    public override string Id => $"block_prohibition:{Scope}"
        + (Ausnahmen.Count == 0 ? string.Empty : ":" + string.Join("|", Ausnahmen));

    /// <summary>Whether this creature may be blocked by the given creature.</summary>
    public bool MayBeBlockedBy(CardInstanceId attacker, CardInstanceId blocker, MatchState state)
    {
        if (Scope == BlockProhibitionScope.Nobody || Ausnahmen.Count == 0)
            return false;

        // Die Ausnahme wird ueber die Keyword-Tabelle des Regelwerks geprueft, nicht ueber einen
        // Vergleich mit "flying": eine Regel, die eine Karte prueft, an die sie sich selbst haengt,
        // ist an zwei Stellen gepflegt und an einer davon falsch.
        //
        // "except by creatures with flying or reach" ist EINE Ausnahme aus ZWEI Schluesselwortern,
        // kein Schluesselwort mit einem Anhang. "reach" allein zu lesen waere eine Karte, die nur von
        // Wesen mit Erreichen geblockt werden kann, obwohl sie von jedem fliegenden geblockt werden
        // darf - und das ist bei Shimmering Wings der Unterschied zwischen der Aura und einem
        // Ding, das nur Erreichen auf seinem Kopf tragen kann.
        var def = state.Cards.GetDefinition(blocker);

        foreach (var wort in Ausnahmen)
        {
            if (OracleInterpreter.ReadKeywords.KeywordFor(wort) is not null && def.HasKeyword(wort))
                return true;
        }

        return false;
    }

    /// <summary>The sentence this reads, for logs and card views.</summary>
    public override string Describe() => Scope switch
    {
        BlockProhibitionScope.Nobody => "can't be blocked",
        _ => "can't be blocked except by creatures with " + string.Join(" or ", Ausnahmen),
    };

    /// <summary>Nothing to do: the rule holds while the Aura is attached and is read from the board (CR 611.3a).</summary>
    public override void Resolve(EffectContext ctx) { }

    /// <summary>
    /// Reads a printed block prohibition, or null when it is not one this reader answers.
    /// </summary>
    /// <param name="sentence">The printed sentence.</param>
    public static BlockProhibitionEffect? Read(string sentence)
    {
        var text = sentence.Trim().TrimEnd('.').Trim();

        if (!text.StartsWith("Enchanted", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("Creatures you control that are enchanted", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        // "All creatures able to block enchanted creature do so" ist eine Pflicht fuer den
        // Verteidiger, keine Aussage ueber eine Zuordnung. Sie wird hier nicht gelesen.
        // Jede Bedingung, unter der die Regel gilt, macht sie zu einer ANDEREN Regel. Ohne die
        // Bedingung zu lesen, gilt sie an allen Tagen - und das ist hier keine Teilinterpretation,
        // sondern eine Karte, die mehr verbietet als sie druckt.
        //
        //   "unless defending player pays {3}"  - der Block ist nicht verboten, er kostet
        //   "as long as enchanted creature is blue" - gilt nur bei einer Farbe
        //   "must be blocked if able"          - ist eine Pflicht fuer den Verteidiger
        //   "All creatures able to block ... do so" - dieselbe Pflicht, anders gedruckt
        //
        // Die Zahlungsform ist die heimtueckischste: sie enthaelt "can't be blocked" woertlich, und
        // ohne diese Liste waere "Awesome Presence" eine Aura, die den Block verbietet statt ihn zu
        // bepreisen - eine strengere Karte als jede, die sie druckt.
        foreach (var bedingung in new[] { "unless", "as long as", "otherwise", "while", "do so", "must be blocked" })
        {
            if (text.Contains(bedingung, StringComparison.OrdinalIgnoreCase))
                return null;
        }

        if (!text.Contains("can't be blocked", StringComparison.OrdinalIgnoreCase)
            && !text.Contains("is unblockable", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        // "can't be blocked by more than one creature" is a blocker ceiling
        // (MagicRules.MaxBlockersFor), not the absolute prohibition.
        if (text.Contains("can't be blocked by more than one creature", StringComparison.OrdinalIgnoreCase))
            return null;

        // "except by creatures with defender" - die Ausnahme wird gelesen, nicht verworfen.
        var ausnahmen = AusnahmenVon(text);

        // Eine Ausnahme, die auf ein Schluesselwort zeigt, das es hier nicht gibt, waere eine Regel,
        // die nie greift - und die Karte waere staerker als gedruckt. Verweigert, und ALLE, denn
        // eine Liste zur Haelfte zu lesen heisst, dass die Haelfte, die man kennt, zu viel gilt.
        foreach (var wort in ausnahmen)
        {
            if (OracleInterpreter.ReadKeywords.KeywordFor(wort) is null)
                return null;
        }

        return new BlockProhibitionEffect(
            ausnahmen.Count == 0 ? BlockProhibitionScope.Nobody : BlockProhibitionScope.ExceptByKeywords,
            ausnahmen);
    }

    /// <summary>
    /// Every keyword an "except by creatures with X" names.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A list, because the printed exceptions are lists. "except by creatures with flying or reach"
    /// names two keywords, and either one opens the block. Reading only the first would make
    /// Shimmering Wings a creature that flying creatures cannot stop.
    /// </para>
    /// <para>
    /// "creatures with" and "creature with" are stripped because they describe the thing, not the
    /// property. "defender" is a keyword; "creatures with defender" is not - and a keyword that
    /// nobody's card carries is an exception nothing can satisfy, which is a card that is strictly
    /// better than printed.
    /// </para>
    /// </remarks>
    private static IReadOnlyList<string> AusnahmenVon(string text)
    {
        const string marker = "except by ";

        var at = text.IndexOf(marker, StringComparison.OrdinalIgnoreCase);

        if (at < 0)
            return Array.Empty<string>();

        var rest = text[(at + marker.Length)..];

        // Der Nebensatz endet mit einer Klammer oder einem Punkt: "creatures with flying or reach.)"
        // Der Punkt am Ende ist Satzzeichen, nicht Teil des letzten Schluesselworts.
        var ende = rest.IndexOfAny(new[] { '.', ')' });

        if (ende >= 0)
            rest = rest[..ende];

        var woerter = new List<string>();

        foreach (var teil in rest.Split(new[] { " or ", " and " }, StringSplitOptions.RemoveEmptyEntries))
        {
            var wort = teil.Trim();

            foreach (var form in new[] { "creatures with ", "creature with " })
            {
                if (wort.StartsWith(form, StringComparison.OrdinalIgnoreCase))
                    wort = wort[form.Length..].Trim();
            }

            // Nur der erste Buchstabenrest: "defender" ja, "defender's" nein.
            var laenge = 0;

            while (laenge < wort.Length && char.IsLetter(wort[laenge]))
                laenge++;

            if (laenge > 0)
                woerter.Add(wort[..laenge].ToLowerInvariant());
        }

        return woerter;
    }
}
