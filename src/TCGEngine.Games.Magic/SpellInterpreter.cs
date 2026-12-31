// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Reads a spell's printed text into the effect the engine runs when it resolves.
/// </summary>
/// <remarks>
/// <para>
/// Without this, every spell in the catalogue casts for its real mana cost and does nothing: the
/// pool's fallback gives an unread card an empty effect, so it looks like a card a player paid for
/// and got nothing from. That is the worst kind of wrong - it is indistinguishable from a rules bug
/// once it is in a match.
/// </para>
/// <para>
/// The patterns here are the most frequent spell texts in the file, measured rather than guessed:
/// "draw a card" 1,257, "counter target spell" 651, "return target permanent" 556, "destroy target
/// creature" 444, "you gain N life" 110. Each maps onto an effect the rules module already runs.
/// </para>
/// <para>
/// A pattern that does not match produces no spell ability at all, so the card is cast as it was
/// printed but does nothing - and the loader reports it. Half-reading a sentence is worse than not
/// reading it: a card that draws one card when the text says two is a card a player will report as
/// cheating, and it will be impossible to see why from the outside.
/// </para>
/// </remarks>
public static partial class SpellInterpreter
{
    [GeneratedRegex(@"^You have no maximum hand size\.?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NoMaximumHandSize();

    /// <summary>"Draw a card." and "You draw a card."</summary>
    /// <remarks>
    /// "cards?" with the plural optional, and a clause capture for anything that follows in the same
    /// sentence. Without the plural the match ended at "card" and left "s." behind, which the reader
    /// then saw as a second instruction it did not understand - so every "draw two cards" in the
    /// catalogue, the single most common spell text in the file, was refused.
    /// </remarks>
    [GeneratedRegex(@"^(?:You )?Draw (?<count>a|an|two|three|four|five|six|seven|eight|nine|ten|\d+) cards?\b", RegexOptions.IgnoreCase)]
    private static partial Regex DrawCards();

    /// <summary>"Destroy target creature." and its "It can't be regenerated" tail.</summary>
    [GeneratedRegex(@"^Destroy target (?<what>attacking or blocking creature|tapped creature|enchanted creature|enchanted permanent|non-outlaw creature|nonblack creature|non-[A-Z][a-z]+ creature|creature or Vehicle|artifact, creature, or enchantment|artifact or enchantment|creature or planeswalker|artifact or creature|creature|artifact|enchantment|planeswalker|land|permanent)\b(?=(?<restriction>[^.$]*))", RegexOptions.IgnoreCase)]
    private static partial Regex DestroyTarget();

    /// <summary>"Destroy target land and all other lands with the same name as that land." (Echoing Ruin cycle).</summary>
    [GeneratedRegex(@"^Destroy target (?<what>artifact|enchantment|land) and all other (?<plural>artifacts|enchantments|lands) with the same name as that (?:artifact|enchantment|land)\b(?=(?<restriction>[^.$]*))", RegexOptions.IgnoreCase)]
    private static partial Regex DestroySameName();

    /// <summary>"Return target permanent to its owner's hand."</summary>
    [GeneratedRegex(@"^Return target (?<what>noncreature permanent|nonland permanent|creature card|creature|permanent)\b(?=(?<restriction>[^.$]*))", RegexOptions.IgnoreCase)]
    private static partial Regex ReturnTarget();
    /// <summary>"Counter target spell." and "Counter target activated ability."</summary>
    /// <remarks>
    /// The card is in 30 of the 82 real Commander decks, and until this existed it cast and did
    /// nothing - the worst kind of broken card, because a player who counters a Counterspell believes
    /// they were countered and plays on. "target spell" and "target ability" are separate abilities in
    /// the rules, and one that counters either would be wrong in the other direction.
    /// </remarks>
    /// <remarks>
    /// The tail is captured and refused rather than skipped, because a counter's usual form is
    /// conditional: "Counter target spell unless its controller pays {4}". Reading that as a plain
    /// counter is wrong in both directions at once - a player pays nothing and is countered anyway,
    /// and a player pays {4} and is spared with nothing said. Both are worse than a card that does
    /// nothing and is reported.
    /// </remarks>
    /// <remarks>
    /// "noncreature spell" and "nonland spell" are Negate and its siblings, and the qualifier is the
    /// whole card: counting a creature spell with Negate would be a card that does nothing and looks
    /// like it worked, the same failure as reading a conditional counter as an unconditional one.
    /// </remarks>
    [GeneratedRegex(@"^Counter target (?<qualifier>artifact or enchantment|instant or sorcery|artifact or creature|creature or planeswalker|creature or sorcery|noncreature|nonland|creature|instant|sorcery|artifact|enchantment|land)?\s*(?<what>spell, activated ability, or triggered ability|spell|activated or triggered ability|activated ability|ability)\b(?<tail>(?= unless )[^.$]*\.?|.*$)", RegexOptions.IgnoreCase)]
    private static partial Regex CounterTarget();
    /// <summary>"Permanents you control gain a keyword until end of turn."</summary>
    /// <remarks>
    /// Heroic Intervention is in 18 of the 82 real Commander decks. The duration is the sentence:
    /// a buff with no expiry is a permanent rule change, and one with an expiry and nowhere to
    /// record it is a buff that never wears off. Both are wrong in the direction a player notices.
    /// </remarks>
    [GeneratedRegex(@"^Permanents you control gain (?<keywords>[a-z ]+) until end of turn\b", RegexOptions.IgnoreCase)]
    private static partial Regex GrantKeywordsUntilEndOfTurn();

    // "Creatures you control gain flying, vigilance, and double strike until end of turn." (Akroma's Will):
    // the controlled-creatures twin of the permanents grant above.
    [GeneratedRegex(@"^Creatures you control gain (?<keywords>[a-z ,]+?) until end of turn\b", RegexOptions.IgnoreCase)]
    private static partial Regex GrantCreaturesKeywordsUntilEndOfTurn();

    // "Creatures you control get +1/+1 until end of turn." (Gleam of Resistance and the pump-all cycle).
    [GeneratedRegex(@"^Creatures you control get (?<p>[+-]\d+)/(?<t>[+-]\d+) until end of turn\b", RegexOptions.IgnoreCase)]
    private static partial Regex ControlledCreaturesGet();

    // "Untap those creatures." closing a pump-all sentence.
    [GeneratedRegex(@"^Untap those creatures\b", RegexOptions.IgnoreCase)]
    private static partial Regex UntapThoseCreatures();

    // "Each player shuffles their hand and graveyard into their library, then draws seven cards." (Memory).
    [GeneratedRegex(@"^each player shuffles their hand and graveyard into their library, then draws seven cards\b", RegexOptions.IgnoreCase)]
    private static partial Regex EachPlayerShuffleHandGraveyard();

    // "Each player shuffles their graveyard into their library." (Survive).
    [GeneratedRegex(@"^each player shuffles their graveyard into their library\b", RegexOptions.IgnoreCase)]
    private static partial Regex EachPlayerShuffleGraveyard();

    // "Exile any number of target creatures that have -1/-1 counters on them." (Grind).
    [GeneratedRegex(@"^Exile any number of target creatures that have -1/-1 counters on them\b", RegexOptions.IgnoreCase)]
    private static partial Regex ExileAnyNumberWithMinusCounters();
    /// <summary>"Each land is a Forest in addition to its other land types."</summary>
    /// <remarks>
    /// Read the whole unconditional field: an unread trailing condition must not become an
    /// unconditional global effect. CR 305.7 preserves existing types and abilities here.
    /// </remarks>
    [GeneratedRegex(@"^Each land is a (?<colour>[A-Za-z]+) in addition to its other land types\b\.?$", RegexOptions.IgnoreCase)]
    private static partial Regex EachLandIsA();

    /// <summary>
    /// "Each creature gets +1/+1 for each other creature on the battlefield that shares at least one
    /// creature type with it" - a bonus for every creature, counted from the board as it stands.
    /// </summary>
    /// <remarks>
    /// Anchored on "each creature" and "creature type" together, because either alone also matches
    /// cards that are not this one: "creatures you control get +1/+1" is a different sentence about
    /// a different set, and "creature type" appears on cards that name a type to choose.
    /// </remarks>
    [GeneratedRegex(
        @"^Each creature gets \+(?<amount>\d+)/\+(?<amount2>\d+) for each other creature on the battlefield that shares at least one creature type with it\.?(?: \(For example, if two Goblin Warriors and a Goblin Shaman are on the battlefield, each gets \+2/\+2\.\))?$",
        RegexOptions.IgnoreCase)]
    private static partial Regex SharedCreatureTypeStat();
    /// <summary>
    /// "The owner of target permanent shuffles it into their library, then reveals the top card of
    /// their library."
    /// </summary>
    /// <remarks>
    /// Only the first sentence, and the "If it's a permanent card..." after it is the effect's own
    /// condition rather than a second instruction - Chaos Warp is one sentence of effect with a
    /// conditional ending, and reading the ending as a separate instruction would ask the interpreter
    /// for a second effect the card does not have.
    /// </remarks>
    [GeneratedRegex(
        @"^The owner of target (?<what>permanent|creature|artifact|enchantment|land) shuffles it into their library, then reveals the top card of their library\.",
        RegexOptions.IgnoreCase)]
    private static partial Regex ChaosWarp();

    /// <summary>
    /// "Enchanted creature gets +2/+2" - one number pair, whatever the host is called.
    /// </summary>
    /// <remarks>
    /// <para>
    /// 123 distinct Auras in the 82 decks, in 43 of them, and this is the whole of the reading for
    /// the stat line. The host is written four ways across those cards - "enchanted creature",
    /// "enchanted permanent", "enchanted Goblin", "enchanted artifact or creature" - and none of them
    /// changes what the number does, so none of them is in the pattern.
    /// </para>
    /// <para>
    /// A clause after the number is not a failure. "gets +2/+2 and has \"Whenever this creature
    /// attacks...\"" is one sentence, and refusing the whole Aura over the keyword it also grants
    /// would drop 123 cards for the sake of a clause the stat line does not need. The number is
    /// taken and the rest is left, which is what makes the class grow by cards instead of by rules.
    /// </para>
    /// <para>
    /// Negative numbers are real: Animate Dead and Gloom Surgeon print -1/-0, and a reader that
    /// insisted on a plus would refuse two auras in six decks.
    /// </para>
    /// </remarks>
    [GeneratedRegex(
        // Zwei Formen, und die zweite hat KEIN "gets":
        //
        //   "Enchanted creature gets +2/+2, has intimidate, and can't attack you"   - Zahl UND Verbot
        //   "Enchanted creature can't attack you or a planeswalker you control"     - nur Verbot
        //
        // Das Muster verlangte "gets" und verwarf damit jede Aura, deren einzige Regel ein Verbot
        // ist. Spectral Grasp hat keine Zahl, und seine Statik war leer - die Karte lag auf dem
        // Feld und tat nichts, was sichtbar war. Der optionale Teil des Musters ist genau das, was
        // die beiden Formen gemeinsam haben.
        // Drei Subjektformen, alle gedruckt, alle mit demselben Satzbau dahinter:
        //
        //   "Enchanted creature can't be blocked"                                 - der Gast
        //   "Creatures you control that are enchanted get +1/+1 and can't ..."     - eine Menge
        //   "Enchanted creature has flying. (It can't be blocked except by ...)"   - mit Klammer
        //
        // Nur die erste zu kennen heisst, dass "Infiltrator's Magemark" und "Fishliver Oil" ohne
        // Regel auf dem Feld liegen - bei beiden steht die GANZE Wirkung in diesem Satz.
        //
        // Der Teil zwischen Subjekt und Verbot ist EINE benannte Gruppe und keine optionale. Als
        // optionale Gruppe war sie das Problem: sie stand VOR dem Verbot, und Regex braucht die
        // Verbot-Gruppe zuerst, um sie zu pruefen - also griff der ganze Ausdruck bei
        // "Enchanted creature can't attack you" nicht, weil die optionale Gruppe den Weg zum
        // Verbot versperrte. Mit der Zwischengruppe als Text ist die Reihenfolge egal, und beide
        // Formen matchen. Die Zahl wird danach aus der Zwischengruppe gelesen, nicht daraus, was das
        // Muster fuer sie gefangen hat - sie ist ein Wert, kein Begrenzer.
        // Accept a numeric bonus without requiring an additional prohibition. Otherwise plain
        // "Enchanted creature gets +1/+2" never reaches the existing stat reader.
        @"(?:Enchanted (?:creature|permanent|artifact or creature|land|planeswalker)"
        + @"|Creatures you control that are enchanted)\b(?<zwischen>[^$]*?)"
        + @"(?<verbot>gets [+-]?\d+/[+-]?\d+|can't attack you|can't attack a planeswalker|cannot attack you|is goaded"
        + @"|can't be blocked|is unblockable)\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex EnchantedCreatureStatsOrProhibition();

    // Continuous attached keyword grants have no runtime consumer yet. A prohibition reader
    // recognizing another clause must not turn a partial sentence into a fully supported spell.
    [GeneratedRegex(@"\b(?:has|have|gains?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex UnimplementedAttachedKeywordGrant();

    /// <summary>"Goad target creature", "Goad each creature ..." - CR 702.19b.</summary>
    [GeneratedRegex(@"\bGoad (?:target creature(?: (?:that player|defending player|an opponent) controls| you don't control)?|(?:each|all) creatures? (?:your opponents control|you don't control|target player controls|that player controls))\.?",
        RegexOptions.IgnoreCase)]
    private static partial Regex GoadSentence();
    [GeneratedRegex(@"\bGoad (?<who>(?:each|all) creatures? (?:your opponents control|you don't control))\. Until your next turn, those creatures can't block\.", RegexOptions.IgnoreCase)]
    private static partial Regex GoadThenCannotBlock();

    /// <summary>
    /// The whole "$"-delimited oracle sentence a match lies in, trimmed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The match is a prefix, never the sentence. "Enchanted creature gets +2/+2, has intimidate,
    /// and can't attack you or a planeswalker you control." - the pattern has to stop at "can't
    /// attack you" to keep its groups small, so the match ends there and the rest of the sentence
    /// is outside every capture.
    /// </para>
    /// <para>
    /// Handing the match to a reader is handing it half a sentence, and the readers refuse half a
    /// sentence on purpose: they check whether anything is left over. So the sentence is recovered
    /// from the field separator, and the index says which one.
    /// </para>
    /// </remarks>
    /// <param name="index">Where the match starts inside <paramref name="oracle"/>.</param>
    /// <param name="oracle">The printed oracle text, with "$" between sentences.</param>
    private static string SentenceAt(int index, string oracle)
    {
        if (oracle is null)
            return string.Empty;

        var von = 0;

        for (var i = 0; i < index && i < oracle.Length; i++)
        {
            if (oracle[i] == '$')
                von = i + 1;
        }

        var bis = oracle.IndexOf('$', von);

        if (bis < 0)
            bis = oracle.Length;

        return oracle[von..bis].Trim().TrimStart('.').Trim().TrimEnd('.').Trim();
    }

    /// <summary>
    /// "Untap target attacking creature", "Untap target permanent", "Untap another target permanent".
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>"another" is the word that kept 339 cards unreadable.</b> The pattern was anchored on
    /// "Untap target", and "Untap another target permanent" is a different sentence - Unbender
    /// Tine, Sol Ring's siblings, every "untap another" in the catalogue. The engine has
    /// UntapTargetEffect and the sentence to hang it on, and the one word between the two was
    /// missing.
    /// </para>
    /// <para>
    /// <b>"another" changes what is legal, so it is read and not ignored.</b> "Untap target
    /// creature" may name the creature this ability is on; "untap another target" may not, because
    /// "another" is a word about a different object. An engine that reads both as the same thing
    /// would let a card untap itself when the printed text forbids it, which is a card that breaks
    /// a bluff.
    /// </para>
    /// </remarks>
    [GeneratedRegex(
        @"^Untap (?<another>another )?target (?<what>attacking creature|snow permanent|snow creature|creature|permanent|artifact|land)\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex UntapTarget();

    /// <summary>"You may cast spells this turn as though they had flash." (Borne Upon a Wind).</summary>
    [GeneratedRegex(@"\AYou may cast (?<what>.+?) this turn as though they had flash\.", RegexOptions.CultureInvariant)]
    private static partial Regex FlashPermissionStep();

    /// <summary>"Prevent all combat damage that would be dealt to any target this turn."</summary>
    /// <remarks>
    /// The wording varies - "all combat damage", "the next 3 damage that would be dealt to you" -
    /// and both are read here because both are one sentence with a number in it. A pattern that
    /// matched only one phrasing would leave the other as an unread tail, and an unread tail refuses
    /// the whole card rather than half of it.
    /// </remarks>
    [GeneratedRegex(@"^Prevent (?<all>all )?(?<what>combat damage|damage|the next (?<count>a|an|two|three|four|five|six|seven|eight|nine|ten|\d+) damage) that would be dealt to (?<whom>you|any target|target (?:artifact |legendary )?creature(?: you control)?|target player)\b", RegexOptions.IgnoreCase)]
    private static partial Regex PreventDamage();

    /// <summary>"This spell costs {N} less to cast for each creature on the battlefield."</summary>
    /// <remarks>
    /// Blasphemous Act is in 19 of the 82 real Commander decks and is the most expensive card in the
    /// game at {8}{R}. The reduction is the whole card: four creatures makes it {4}{R}, eight makes
    /// it uncastable, and a player who cannot read that difference is playing a different game.
    /// </remarks>
    [GeneratedRegex(@"^(?:\w[\w ,-]* )?costs \{(?<amount>[0-9]+)\} less to cast for each creature on the battlefield\b", RegexOptions.IgnoreCase)]
    private static partial Regex SelfCostReduction();
    /// <summary>"Blasphemous Act deals 13 damage to each creature."</summary>
    /// <remarks>
    /// The card names itself, so the pattern has to accept a name where other damage sentences say
    /// "this spell" or nothing at all. A pattern that only read "deals N damage to each creature"
    /// would refuse the card because it printed its name first.
    /// </remarks>
    [GeneratedRegex(@"^(?:(?<who>\w[\w ,-]*) )?deals (?<count>a|an|two|three|four|five|six|seven|eight|nine|ten|\d+) damage to each creature(?<fly> with flying| without flying)?(?<players> and each player)?\b", RegexOptions.IgnoreCase)]
    private static partial Regex DamageEachCreaturePattern();

    /// <summary>
    /// The activation cost at the front of an ability: "{T}:", "{tap}:", "{3}, {T}:", "{1}:".
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>5,921 cards print one, and the engine had no branch for it at all.</b> Every other
    /// pattern in this file matches the effect, and the effect is not where the sentence starts -
    /// "{3}, {T}: Target creature gets -2/-0 until end of turn" begins with a cost, so a pattern
    /// anchored on "Target creature" never sees the sentence it would match. That is why the pump
    /// added in the previous commit moved 280 cards instead of 1,264: the other 984 print a cost
    /// first.
    /// </para>
    /// <para>
    /// <b>{T} and {tap} are one rule.</b> xmage writes both, 2,088 times the first and 1,106 the
    /// second, and an engine that reads one of them has half of the tap abilities and cannot say
    /// why the other half is missing.
    /// </para>
    /// <para>
    /// <b>A cost is a cost, not an effect.</b> It becomes <c>ICost</c> and is paid when the ability
    /// is activated, which is a different moment from the ability resolving. A branch that read a
    /// cost into the effect list would let an ability resolve without ever paying, which is the
    /// one thing a cost is for.
    /// </para>
    /// </remarks>
    [GeneratedRegex(
        @"^(?<kosten>(?:\{T\}|\{tap\}|\{[0-9]+\}|\{[A-Z]\}|\{\d+\},?\s*)+):\s*",
        RegexOptions.IgnoreCase)]
    private static partial Regex Aktivierungskosten();

    /// <summary>
    /// "Target creature gets +2/+2 until end of turn." - CR 701.2, and 1,264 cards in the catalogue
    /// print it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The effect already existed; the subject did not.</b> The engine could read "Enchanted
    /// creature gets +2/+2" - the same <c>ModifyStatsEffect</c>, a different host. A pump that
    /// works on the creature an aura is attached to and not on a creature a player names is a rule
    /// that exists for one card shape and is missing for every other, which is 1,264 cards
    /// including Giant Growth, Coral Helm, Heart of Yavimaya and Fevered Strength.
    /// </para>
    /// <para>
    /// <b>The keyword tail is a separate pattern, deliberately.</b> 216 of those cards read "gets
    /// +2/+2 and gains trample until end of turn" - two effects in one sentence, and a pattern that
    /// matched the whole thing would either lose the keyword or refuse the card. The pattern below
    /// matches the numbers and stops there; the chain continues on the rest, which is the contract
    /// every other branch here works under.
    /// </para>
    /// <para>
    /// <b>Both signs are read.</b> "gets -1/-1" is as common as "gets +1/+1" and is a different
    /// card, and a pattern that only matched the plus would leave the minus as unread text - which
    /// is the whole card being refused, not a wrong number.
    /// </para>
    /// </remarks>
    /// <summary>
    /// "Target creature gets +4/+2 and gains trample until end of turn" - one sentence, two effects.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The number alone was 216 cards that read it and then threw it away.</b> The pattern
    /// matched the numbers and stopped, so the trailing clause stayed as unread text, and unread
    /// text refuses the whole card. Colossal Might, Coral Helm and 213 more got their stat change
    /// matched - and then discarded, which is the failure this file has been about all along, in
    /// the shape I wrote into a pattern comment a day ago and then repeated.
    /// </para>
    /// <para>
    /// <b>Both halves or none.</b> The keyword list is checked against the words the engine
    /// honours, and a clause containing a word it does not refuses the whole sentence: a card that
    /// pumps and cannot trample is a card that works and is wrong.
    /// </para>
    /// <para>
    /// The character class is [a-zA-Z] rather than [a-z] even under IgnoreCase, because the keyword
    /// group is split on spaces and compared against GrantableKeywords in lower case - and a group
    /// that cannot match "Flying" fails silently for the cards that print it capitalised.
    /// </para>
    /// </remarks>
    [GeneratedRegex(
        @"^Target creature gets (?<power>[+-]?\d+)/(?<toughness>[+-]?\d+)"
        + @"(?:\s+and\s+gains\s+(?<keywords>[a-zA-Z ]+?))?\s+until end of turn\b"
        + @"(?:\.\s+(?<reachReminder>\(It can block creatures with flying\.\)))?",
        RegexOptions.IgnoreCase)]
    private static partial Regex TargetCreatureGetsStats();

    /// <summary>"Target attacking creature gets +1/+1 until end of turn." - a combat-only pump.</summary>
    /// <remarks>
    /// The numbers are read exactly like the ordinary pump; the difference is the target domain,
    /// and a creature that is not currently attacking is not a legal target (CR 508.1, 115.1).
    /// Reading this as the plain creature pump would let the activation target a creature that
    /// never attacked.
    /// </remarks>
    [GeneratedRegex(
        @"^Target attacking creature gets (?<power>[+-]?\d+)/(?<toughness>[+-]?\d+) until end of turn\.?$",
        RegexOptions.IgnoreCase)]
    private static partial Regex TargetAttackingCreatureGetsStats();

    /// <summary>"Add {B}{B}{B}." — a ritual line that adds one mana per printed symbol.</summary>
    /// <remarks>
    /// Every listed symbol produces its own mana in printed order: "Add {R}{R}{R}{R}{R}" is five
    /// red and "Add {W}{U}{B}{R}{G}" is one of each. Anchored to the whole line, so a ritual with a
    /// trailing instruction stays unread instead of adding mana and dropping the rest.
    /// </remarks>
    [GeneratedRegex(@"^Add (?<symbols>(?:\{[WUBRG]\})+)\.$", RegexOptions.IgnoreCase)]
    private static partial Regex AddManaSymbolsLine();


    /// <summary>
    /// "Tap target permanent" / "Tap target creature" - the other half of untapping.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The effect existed and the sentence did not.</b> TapTargetEffect and UntapTargetEffect
    /// are both in the engine, and the untap half had a pattern while the tap half did not. 110
    /// cards print it behind an activation cost, and they reached the pool with no ability at all.
    /// </para>
    /// <para>
    /// <b>"Tap or untap target permanent" is not this card.</b> It is a choice, and an engine that
    /// reads it as a plain tap gives the controller a card that does something nobody printed. The
    /// pattern is anchored on "Tap target" and stops there, so a card with an "or" after it is
    /// refused rather than half-played - which is the same rule the burn and pump patterns follow.
    /// </para>
    /// </remarks>
    [GeneratedRegex(
        @"^Tap target (?<what>creature|permanent|artifact|enchantment|another permanent)"
        + @"(?<tail>\s+unless\s+[^.]+|\s+with\s+[^.]+|\s+or\s+untap\s+[^.]+)?",
        RegexOptions.IgnoreCase)]
    private static partial Regex TapTarget();

    /// <summary>
    /// "Tap target creature without flying that's attacking you. It doesn't untap during its
    /// controller's untap step for as long as Ice Floe remains tapped." (CR 502.3): two printed
    /// sentences, one instruction - the freeze lasts while the source remains tapped.
    /// </summary>
    [GeneratedRegex(
        @"^Tap target (?<what>.+?)\. It doesn't untap during its controller's untap step for as long as (?<who>.+?) remains tapped\.",
        RegexOptions.IgnoreCase)]
    private static partial Regex FreezeTap();

    /// <summary>
    /// The freeze instruction of <see cref="FreezeTap"/> as a target spec and effect, for a named
    /// source: the land path reads it before the spell walk, which refuses a land's own text.
    /// </summary>
    internal static (ITargetSpec Spec, FreezeWhileSourceTappedEffect Effect)? ReadFreezeTap(string text, string cardName)
    {
        if (FreezeTap().Match(text) is not { Success: true } match) return null;
        var who = match.Groups["who"].Value;
        if (!(who == cardName || who is "this land" or "this permanent" or "~"
                || cardName.Contains(',') && who == cardName[..cardName.IndexOf(',')])) return null;
        var what = match.Groups["what"].Value;
        if (PermanentSubject.Read(what) is not { } subjectTest) return null;
        return (new TargetSpec($"target {what}", (state, chooser, id) =>
            state.Cards.TryGet(id) is { } card && subjectTest(state, card, chooser)),
            new FreezeWhileSourceTappedEffect());
    }

    /// <summary>
    /// "Create a token that's a copy of target artifact or enchantment you control, except it's
    /// legendary." (CR 707.2): the token sentence has no printed characteristics of its own, so the
    /// plain token step refuses it; the copied subject is the target description.
    /// </summary>
    [GeneratedRegex(@"^(?<sentence>(?:create|put) [^.]*\bcop(?:y|ies) of target [^.]*)\.", RegexOptions.IgnoreCase)]
    private static partial Regex CopyTokenSentence();

    /// <summary>
    /// "Lightning Bolt deals 3 damage to any target." - CR 510.1d, the commonest sentence in Magic.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>It was missing, and the card that proves it is the game's most-played spell.</b> The
    /// engine had a damage effect, a damage-to-each-creature pattern, and a damage-prevention
    /// pattern, and nothing for "damage to a target" - which is what most burn spells print, and
    /// which no burn spell in the catalogue printed as anything else.
    /// </para>
    /// <para>
    /// <b>Three wordings, one effect.</b> "any target" (an instant, the target chosen on cast),
    /// "target creature" and "target player" are the same sentence to the engine and different
    /// words on the card. Reading only one would leave the others unimplemented for the sake of a
    /// tidiness no player ever sees.
    /// </para>
    /// <para>
    /// <b>The count is read, never guessed.</b> A number the card does not print is a number the
    /// engine invented, and a burn spell with the wrong amount is worse than one that refuses to
    /// resolve: the first is a wrong game, the second is a visible gap.
    /// </para>
    /// </remarks>
    [GeneratedRegex(
        @"\bdeals (?<count>a|an|two|three|four|five|six|seven|eight|nine|ten|\d+) damage to (any target|target creature|target player|target opponent|target you)\b(?=(?<continuation>[^.$]*)(?:[.$]|$))",
        RegexOptions.IgnoreCase)]
    private static partial Regex DamageTargetPattern();

    [GeneratedRegex(@"\b(?:target\s+(?:player|opponent|you)|(?:or|and/or)\s+player)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ExplicitPlayerDamageTarget();

    /// <summary>
    /// Damage to a player: "Mana Crypt deals 3 damage to you" and "you take 3 damage".
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Two word orders, one rule.</b> The catalogue prints both and they are the same thing:
    /// 477 cards say the first, and "you take N damage" is the same sentence the other way round.
    /// Reading only one leaves cards that do damage to a player working on cards that do not.
    /// </para>
    /// <para>
    /// <b>Not a target and not a permanent.</b> "To you" names a player, and every damage branch in
    /// this module points at something on the battlefield. Without this the sentence reads as a
    /// damage effect with no legal target, logs it, and does nothing - a card that looks read and is
    /// not, which is the failure this branch exists to prevent.
    /// </para>
    /// </remarks>
    [GeneratedRegex(
        @"\bdeals (?<count>a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d+) damage to "
        + @"(?<whom>you|target opponent|each opponent|each player)\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex DamagePlayerPattern();

    /// <summary>"You take 3 damage", the same rule printed the other way round.</summary>
    [GeneratedRegex(
        @"\byou take (?<count>a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d+) damage\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex TakeDamagePattern();

    /// <summary>
    /// "Flip a coin. If you win the flip, Winter Sky deals 1 damage to each creature an opponent
    /// controls." and the plain "Flip a coin." with nothing after it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The tail is captured, not matched.</b> Whether a card prints one branch or two is the
    /// difference between a coin flip that gates an effect and one that only flips. "If you lose the
    /// flip" appears in the text of a handful of cards and is the same shape with the other word, so
    /// both are captured and the handler decides which branch has content.
    /// </para>
    /// <para>
    /// <b>Anchored on "flip a coin" and not on "flip".</b> "Flip your attacker" and "Flip a
    /// creature over" are coin-flip-shaped sentences that are not coin flips, and a looser pattern
    /// would read them and attach a coin gate to an attacker that never gets tossed.
    /// </para>
    /// </remarks>
    [GeneratedRegex(
        @"flip a coin\.?\s*(?:(?:if you (?<result>win|lose) the flip)|"
        + @"(?:if it comes up (?<side>heads|tails)))[,]?\s*(?<rest>.+)?$",
        RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex CoinFlipPattern();

    /// <summary>
    /// "You may X. If you do, Y" - CR 118, and 2399 catalogue cards print it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Both halves are captured, because "If you do" is a condition on the choice.</b> Reading
    /// them as two effects in sequence would give the player the second one whether or not they took
    /// the first, which is not a card with a choice - it is a card with a free second half.
    /// </para>
    /// <para>
    /// <b>Anchored at "you may".</b> "you may pay {1} and return a land to your hand" is a cost
    /// statement and has no follow-up; without the anchor this pattern would match it, find no
    /// "if you do", and either refuse a card that reads fine or - worse - invent one.
    /// </para>
    /// <para>
    /// <b>The first half may itself contain a period's worth of text.</b> "You may cast X from your
    /// graveyard by paying {W}{U}{B}{R}{G}. If you do, it deals 3 damage to any target" - so the
    /// split is on the literal "if you do" and not on the first period.
    /// </para>
    /// </remarks>
    [GeneratedRegex(
        @"^you may (?<may>.+?)\.\s*if you do,?\s+(?<then>.+?)\s*\.?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex MayDoPattern();

    [GeneratedRegex(@"^Target opponent discards a card at random, then discards a card\.?\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex StuporDiscardPattern();

    /// <summary>"Discard a card" and "target opponent discards two cards".</summary>
    /// <remarks>
    /// <para>
    /// <b>The optional subject is what makes it one pattern.</b> Three shapes print the same rule -
    /// "discard a card", "target opponent discards a card", "each player discards a card" - and a
    /// pattern per shape would be three patterns that agree until they do not.
    /// </para>
    /// <para>
    /// <b>Anchored on "discard", not on "card".</b> "Put a card from your hand onto the battlefield"
    /// is a different instruction about the same object, and a pattern that looked for "card" would
    /// match it and move a card to a graveyard nobody asked for.
    /// </para>
    /// </remarks>
    [GeneratedRegex(
        @"^(?:(?<whom>you|target opponent|each player|each opponent|a player)\s+)?discards?\s+"
        + @"(?<count>a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d+)?\s*cards?\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex DiscardPattern();

    /// <summary>
    /// "Sacrifice a creature" and its three siblings - 6784 catalogue sentences in this form.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The article decides what the card is pointing at.</b> "a creature" is a filter over the
    /// player's own field and the player chooses from it (CR 701.7a); "target creature" is a target
    /// and goes into the target list instead. Putting both through one path would give a card with
    /// "sacrifice target creature" a choice prompt over the whole field, which is a different card.
    /// </para>
    /// <para>
    /// <b>The name is a third group, not part of the type.</b> "sacrifice Illusory Demon" names a
    /// card and "sacrifice a creature" names a kind, and a pattern that merged them would look for a
    /// creature-type card called "demon".
    /// </para>
    /// <para>
    /// <b>Counts are refused rather than guessed.</b> "sacrifice three creatures" is a different
    /// card with a different cost, and reading it as one sacrifice would make a card the player
    /// pays less for than it should.
    /// </para>
    /// </remarks>
    [GeneratedRegex(
        @"^sacrific\w*\s+"
        + @"(?:(?<count>one|two|three|four|five|\d+)\s+)?"
        + @"(?:(?<another>another)\s+)?"
        // "target" steht vor allem anderen und ist der einzige Fall mit Ziel. Es ist eine eigene
        // Gruppe und kein Teil von "kind", weil "target creature" kein Artikel hat und ein Muster,
        // das den Artikel erwartet, es nicht findet.
        + @"(?:(?<target>target)\s+)?"
        + @"(?:(?<kind>a|an)\s+)?"
        // Die Reihenfolge der beiden letzten Alternativen ist die ganze Sache: der Typ steht VOR
        // dem Namen. "sacrifice a creature" ist ein Typ, und mit dem Namen zuerst gewinnt dort
        // "creature" - eine Karte, die nach einem Kreaturtyp namens "creature" sucht.
        // Die Typ-Liste ist eine Liste und kein \w+: "Illusory Demon" ist ein Name, und mit einem
        // \w+ als Typ-Alternative frisst sie jedes Wort. Die Liste enthaelt die Typen, die im
        // Katalog als Opferziel vorkommen, und ein Wort ausserhalb davon ist ein Name.
        + @"(?:(?<type>creature|artifact|enchantment|land|planeswalker|permanent|"
        + @"token|colorless|spell|basic(?: land)?|non(?:creature|land|token|basic|vault|spell)"
        + @"(?: \w+)?|another|any)"
        + @"|(?<name>[A-Z][\w'’]*(?:\s+[A-Z][\w'’]*)*))",
        RegexOptions.CultureInvariant)]
    private static partial Regex SacrificePattern();

    /// <summary>
    /// "Put a card from your hand onto the battlefield" - 209 catalogue sentences.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The destination is a group, not a guess.</b> 209 of these end on the battlefield and a
    /// smaller family ends on the bottom of the library. Both begin with a card in the hand, and
    /// the engine has to keep them apart: one is a permanent appearing, the other is a card the
    /// player was counting on being shuffled away.
    /// </para>
    /// <para>
    /// <b>Anchored on "put", not on "card".</b> The sacrifice pattern needed the same care and got
    /// it wrong twice - a pattern that looks for "card" matches "discard a card" and files a
    /// creature the sentence was going to keep.
    /// </para>
    /// </remarks>
    [GeneratedRegex(
        @"^put\s+(?:a|an|another|target|this)\s+"
        // "a card" und "a creature card" - das Substantiv "card" ist Pflicht und nicht optional.
        // Ohne es matchte nur die Form mit Typ, und 209 Karten blieben unlesbar.
        + @"(?:(?<type>creature|artifact|enchantment|land|planeswalker|spell|permanent|"
        + @"non(?:creature|land|token|basic|vault|colorless)[a-z ]*)\s+)?"
        + @"card\s+from your hand\s+"
        // "onto", "on" und "into" sind drei Woerter fuer dieselbe Bewegung. "in[to]" waere eine
        // Zeichenklasse und kein Alternativzweig - es matcht "ino" und "int" mit.
        + @"(?:onto|on|into)\s+(?:the\s+)?"
        + @"(?:(?<to>top|bottom)\s+of your library|battlefield)"
        // Die Ankunftsbedingungen stehen HINTER dem Ziel und das Muster muss sie lesen, sonst
        // weiss der Zweig nicht ob die Karte angetappt ankommt. Sie sind eine eigene Gruppe und
        // kein Raten aus dem Satz - "tapped" steht in einem Kartennamen auch.
        + @"(?:\s*,?\s*(?<arrival>tapped and attacking|tapped|face up|face down|"
        + @"(?:tapped and )?attacking))*",
        RegexOptions.IgnoreCase)]
    private static partial Regex PutFromHandPattern();





  /// <summary>
    /// "If you control a commander, you may cast this spell without paying its mana cost."
    /// </summary>
    /// <remarks>
    /// <para>
    /// The condition is captured rather than assumed, because the sentence is not always about a
    /// commander: "If you control a dragon, you may cast this spell without paying its mana cost"
    /// is the same shape with a different condition, and hard-coding "commander" would make the
    /// engine cast a card free that its own text did not say.
    /// </para>
    /// <para>
    /// Read as a condition and not as a cost reduction, deliberately. Whether the cost is actually
    /// waived depends on a commander being on the battlefield under the caster's control at cast
    /// time, and a cost rule is evaluated at cast time while this card's effect resolves later. The
    /// two are not the same moment, and a card that checks the condition twice can disagree with
    /// itself between the two.
    /// </para>
    /// </remarks>
    // Anker ist das Feldende, nicht das Zeilenende. xmage trennt die Felder mit "$" innerhalb
    // EINER Zeile (das ist die eigene Feldtrennung des Formats), und ein Multiline-Anker auf \n
    // findet dort nichts - das Musstrick war nie getroffen, und die Karte las sich als "unlesbar",
    // was aussieht wie ein Regelproblem und ein Datenproblem ist.
    [GeneratedRegex(@"^If (?<condition>.+?), you may cast this spell without paying its mana cost\.?(?=$|\n|\$)", RegexOptions.IgnoreCase)]
    private static partial Regex CommanderFreeCast();

    /// <summary>"You may choose new targets for target spell or ability." - CR 608.10.</summary>
    /// <remarks>
    /// <para>
    /// Only the effect sentence, never the cost sentence in front of it. "If you control a
    /// commander, you may cast this spell without paying its mana cost" is a cost rule and belongs
    /// to a different reader; if this pattern started there, Deflecting Swat would be a card that
    /// retargets and costs nothing, which is two wrong cards in one.
    /// </para>
    /// <para>
    /// "may" and not "must": the effect exists either way, because "you may choose" means the player
    /// chooses or does not, and both are legal. What the retargeting does when nothing is chosen is
    /// nothing, which is a property of the empty list rather than a second card.
    /// </para>
    /// </remarks>
    [GeneratedRegex(@"^You may choose new targets for target (?:spell or ability|spell|ability)\.", RegexOptions.IgnoreCase)]
    private static partial Regex RetargetPattern();

    [GeneratedRegex(@"^Change the target of target (?<what>spell or ability|spell|ability) with a single target\.", RegexOptions.IgnoreCase)]
    private static partial Regex ChangeTargetPattern();

    /// <summary>
    /// "Destroy all creatures." / "Exile all creatures." - with the bracketed filter xmage uses for
    /// the narrowed sweep.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The word is the mode and the bracket is a filter, kept apart because they are different
    /// rules: destroying is answered by indestructible, prevention and regeneration, exiling is not.
    /// A single "remove all creatures" would be wrong for one of the two, and wrong in the way that
    /// only shows up in a game somebody wins with indestructible.
    /// </para>
    /// <para>
    /// The bounded whole-text reader preserves the printed prohibition on regeneration.
    /// </para>
    /// </remarks>
    // Kein \b am Ende. Nach "Destroy all creatures." steht ein Punkt, nach der Variante mit
    // Klammer eine schliessende Klammer - beides keine Wortgrenze, und ein \b dort verlangt, dass
    // das Muster direkt an einem Wortende endet. Der Lookahead nimmt stattdessen nur zurueck, was
    // nicht zur Karte gehoert, ohne den Rest zu erzwingen.
    [GeneratedRegex(@"^(?<mode>Destroy|Exile) (?:all creatures|(?<each>each creature))(?: with (?:mana value|converted mana cost) (?<limit>\d+) or less|\s*\[with mana value (?<limit>\d+) or less\])?\s*(?=\.|$)", RegexOptions.IgnoreCase)]
    private static partial Regex SweepCreaturesPattern();

    [GeneratedRegex(@"^Destroy all creatures with toughness (?<limit>\d+) or greater\s*(?=\.|$)", RegexOptions.IgnoreCase)]
    private static partial Regex SweepCreaturesToughnessPattern();

    [GeneratedRegex(@"^(?<mode>Destroy|Exile) all creatures with (?:mana value|converted mana cost) (?<limit>\d+) or greater\s*(?=\.|$)", RegexOptions.IgnoreCase)]
    private static partial Regex SweepCreaturesManaValueGreaterPattern();

    // "Destroy all creatures with power 3 or greater." (Dusk).
    [GeneratedRegex(@"^(?<mode>Destroy|Exile) all creatures with power (?<limit>\d+) or greater\s*(?=\.|$)", RegexOptions.IgnoreCase)]
    private static partial Regex SweepCreaturesPowerPattern();

    // "Return all creature cards with power 2 or less from your graveyard to your hand." (Dawn).
    [GeneratedRegex(@"^Return all creature cards with power (?<limit>\d+) or less from your graveyard to your hand\.?\z", RegexOptions.IgnoreCase)]
    private static partial Regex ReturnWeakGraveyardCreaturesPattern();

    /// <summary>"Exile target creature."</summary>
    [GeneratedRegex(@"^Exile target (?<what>artifact or enchantment|creature or planeswalker|artifact or creature|creature|artifact|enchantment|planeswalker|permanent|spell)\b(?=(?<restriction>[^.$]*))", RegexOptions.IgnoreCase)]

    private static partial Regex ExileTarget();

    /// <summary>"Search your library for a basic land card, put that card onto the battlefield tapped."</summary>
    /// <remarks>
    /// Farseek (11 decks), Rampant Growth, Solemn Simulacrum (16) and Cultivate (14) all print this
    /// sentence with a different filter. The filter is read from the text rather than matched per card
    /// name, so a card that searches for something the engine has not heard of is refused instead of
    /// being fetched without a filter.
    /// </remarks>
    /// <summary>
    /// The clause ends at "card", not at a comma: Farseek prints "a Plains, Island, Swamp, or Mountain
    /// card", whose name list is full of commas, and Cultivate prints "up to two basic land cards",
    /// whose plural is not the word the rest of the pattern was built around. Splitting on the comma
    /// took "Plains" as the whole filter and lost the other three, which is a search that fetches a
    /// Plains and is confident about it.
    /// </summary>
    // The rest is the search sentence itself and an optional closing "Then shuffle." sentence; whatever follows is the next
    // instruction (read by the walk), and SearchTail() decides whether the rest of the search sentence is one this reads.
    [GeneratedRegex(@"^Search your library for (?<count>up to two|up to three|two|three|four|five|one|an|a)?\s*(?<what>[^.$]+? cards?)\b[,]?\s*(?<rest>[^.$]*\.(?:\s*(?:Then shuffle|Shuffle)(?: your library)?\.)?)", RegexOptions.IgnoreCase)]
    private static partial Regex SearchLibrary();

    // "reveal it, put it into your hand, then shuffle.", "and put that card onto the battlefield tapped. Then shuffle your library.":
    // the rest of a search sentence when it says only where the found cards go (a filter or another clause is refused).
    [GeneratedRegex(@"\A(?:(?:and )?reveal (?:it|that card|them|those cards)(?:,|, and| and) )?(?:(?:and |then )?put (?:it|that card|them|those cards) (?:into your hand|onto the battlefield(?: tapped)?)|(?:and )?put one (?:of them )?onto the battlefield tapped and the other into your hand)(?:,? (?:then|and) shuffle(?: your library)?)?\.(?:\s*(?:Then shuffle|Shuffle)(?: your library)?\.)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex SearchTail();

    /// <summary>"You gain N life."</summary>
    [GeneratedRegex(@"^(?:You )?[Gg]ain (?<count>a|an|two|three|four|five|six|seven|eight|nine|ten|\d+) life\b(?=(?<unconsumedLifeQualifier>[^$]*))", RegexOptions.IgnoreCase)]
    private static partial Regex GainLife();

    /// <summary>"You lose N life."</summary>
    [GeneratedRegex(@"^You lose (?<count>a|an|two|three|four|five|six|seven|eight|nine|ten|\d+) life\b", RegexOptions.IgnoreCase)]
    private static partial Regex YouLoseLife();

    /// <summary>"Venture into the dungeon."</summary>
    [GeneratedRegex(@"^(?:You )?venture into (?:the dungeon|Undercity)\b", RegexOptions.IgnoreCase)]
    private static partial Regex VentureSentence();

    /// <summary>"Target opponent loses N life."</summary>
    [GeneratedRegex(@"^(?:Target (?:opponent|player|any other player)|Each opponent) loses (?<count>a|an|two|three|four|five|\d+) life", RegexOptions.IgnoreCase)]
    private static partial Regex OpponentLosesLife();

    /// <summary>
    /// The spell ability for a card, or null when its text is not one this reads.
    /// </summary>
    /// <param name="definition">The card, for its cost, its id and its printed targets.</param>
    /// <param name="cost">The printed mana cost, charged when the spell resolves.</param>
    public static ICardAbility? Read(CardDefinition definition, MagicMana.ManaCost cost) => TrailingQuestion(ReadAnyProgram(definition, cost));

    // A question asked on resolution (tap or untap) waits only as the program's last instruction (ResolutionChoice.Trailing).
    // A spell's resolution question is found only as its last instruction (ResolutionChoice.EntryFor); a land put from hand
    // is chosen after the program, so it closes it too.
    private static ICardAbility? TrailingQuestion(ICardAbility? read) =>
        read is ActivatedAbility { Effects: { Count: > 1 } effects }
        && effects.Take(effects.Count - 1).Any(effect => effect is TapOrUntapTargetEffect or ScryChoiceEffect or UntapUpToLandsEffect
            or MayDiscardThenEffect or PopulateEffect or AmassEffect or OptionalLandFromHandEffect or PutLandFromHandChoiceEffect
            or HandPickChoiceEffect or ChooseNewTargetsEffect) ? null : read;

    private static ICardAbility? ReadAnyProgram(CardDefinition definition, MagicMana.ManaCost cost) =>
        definition.Name is GoblinBombardmentRecipe.Name or SkirkProspectorRecipe.Name or AttritionRecipe.Name
            or SealOfDoomRecipe.Name or ExecutionersCapsuleRecipe.Name or StrongholdAssassinRecipe.Name or HaywireMiteRecipe.Name
            or MyrIncubatorRecipe.Name or OriqLoremageRecipe.Name or VileEntomberRecipe.Name or DisciplesOfGixRecipe.Name or VoyagerStaffRecipe.Name
            || GoblinSacrificePumpRecipe.Knows(definition.Name)
            || CreatureSacrificeCounterRecipe.Knows(definition.Name) || GraveyardSacrificeExileRecipe.Knows(definition.Name)
            || RepeatableGraveyardExileRecipe.Knows(definition.Name)
            || FixedDeathTokenRecipe.Knows(definition.Name) || SpellCastGrowthRecipe.Knows(definition.Name)
            || BattleCryRecipe.Knows(definition.Name) || OptionalCreatureTapRecipe.Knows(definition.Name)
            || definition.Name == AngelicGuardianRecipe.Name
            || definition.Name == NevinyrralsDiskRecipe.Name
            || SmallCreatureReanimationRecipe.Knows(definition.Name)
            || RaidEntryRecipe.Knows(definition.Name) || OpponentDiscardEntryRecipe.Knows(definition.Name)
            || ArtifactEntryGraveyardDrawRecipe.Knows(definition.Name) || SupplyArtifactRecipe.Knows(definition.Name)
            || ManaConversionArtifactRecipe.Knows(definition.Name) || CreatureControlArtifactRecipe.Knows(definition.Name)
            || DistinctManaArtifactRecipe.Knows(definition.Name)
            || TheHiveRecipe.IsCandidate(definition.Name, definition.SetCode)
            || FoodDrawArtifactRecipe.Knows(definition.Name) || ScrySacrificeArtifactRecipe.Knows(definition.Name)
            || OmenEnchantmentRecipe.Knows(definition.Name)
            || EntryOneDamageRecipe.Knows(definition.Name)
            || EntryCreatureAdjustmentRecipe.Knows(definition.Name)
            || EntryLifeChangeRecipe.Knows(definition.Name)
            || EntryLootRecipe.Knows(definition.Name)
            || EntryRummageRecipe.Knows(definition.Name)
            || EntryExploreRecipe.Knows(definition.Name)
            || EntryOtherCreatureCountersRecipe.Knows(definition.Name)
            || EntryGroupUntapRecipe.Knows(definition.Name)
            || EntryPlayerMillRecipe.Knows(definition.Name)
            || EntrySurveilOneCreatureRecipe.Knows(definition.Name)
            || EntrySeekRecipe.Knows(definition.Name)
            || EntryLifeDrawRecipe.IsCandidate(definition.Name, definition.SetCode)
            ? null : SpellFieldsOnly(definition) is var own && (own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))
                && ExileIfDies.Base(own.OracleText) is { Length: > 0 } unridden
                && IsPrintedProgram(own)
                // The composed readers take the base program the legacy walk refuses (Disintegrate's
                // "can't be regenerated" sentence after the damage).
                ? WithExileRider(ReadInternal(WithOracleText(own, unridden), partial: false, cost)
                    ?? Composed(WithOracleText(own, unridden), cost), own)
            : SpellFieldsOnly(definition) is var kickedOwn && (kickedOwn.HasType(MagicCardTypes.Instant) || kickedOwn.HasType(MagicCardTypes.Sorcery))
                && (kickedOwn.OracleText.Contains(" was kicked, ", StringComparison.Ordinal) || kickedOwn.OracleText.Contains(" was bargained, ", StringComparison.Ordinal))
                // Rite of Replication's instead-sentence counts in words ("five tokens"), which ReadInstead's digit shapes cannot carry.
                ? WithBeseechTheMirror(kickedOwn, cost) ?? WithBreathOfDarigaaz(kickedOwn, cost) ?? WithRiteOfReplication(kickedOwn, cost) ?? WithViciousOffering(kickedOwn, cost) ?? WithOrimsThunder(kickedOwn, cost) ?? Kicker.ReadSpell(kickedOwn, cost, part => ReadInternal(part, partial: false, cost))
                : ReadInternal(kickedOwn, partial: false, cost) ?? WithUntargetedTail(kickedOwn, cost) ?? WithTargetedBody(kickedOwn, cost)
                    ?? WithSyphonFlesh(kickedOwn, cost) ?? WithParadoxicalOutcome(kickedOwn, cost)
                    ?? WithDarkPetition(kickedOwn, cost)
                    ?? WithEmptyThePits(kickedOwn, cost)
                    ?? WithNecromanticSelection(kickedOwn, cost)
                    ?? WithInspiringCall(kickedOwn, cost) ?? WithDecreeOfPain(kickedOwn, cost) ?? WithSyphonMind(kickedOwn, cost) ?? WithPonder(kickedOwn, cost) ?? WithPortent(kickedOwn, cost) ?? WithFranticSearch(kickedOwn, cost) ?? WithDisharmony(kickedOwn, cost) ?? WithTapOrUntapTail(kickedOwn, cost) ?? WithDamagePreventRegen(kickedOwn, cost) ?? WithTeamworkSpells(kickedOwn, cost) ?? WithDrainLife(kickedOwn, cost) ?? WithFireball(kickedOwn, cost) ?? WithDelayedCantrips(kickedOwn, cost) ?? WithCantripLeftovers(kickedOwn, cost) ?? WithBalduvianRage(kickedOwn, cost) ?? WithPowerSink(kickedOwn, cost) ?? WithCounterUnlessPay(kickedOwn, cost) ?? WithBiomassMutation(kickedOwn, cost) ?? WithReverseDamage(kickedOwn, cost) ?? WithCurseOfTheSwine(kickedOwn, cost) ?? WithCribSwap(kickedOwn, cost) ?? WithTribalFlames(kickedOwn, cost) ?? WithKeywordOnlySpell(kickedOwn, cost) ?? WithTellingTime(kickedOwn, cost) ?? WithIncrementalGrowth(kickedOwn, cost) ?? WithIncrementalBlight(kickedOwn, cost) ?? WithGiftsUngiven(kickedOwn, cost) ?? WithBeseechTheMirror(kickedOwn, cost) ?? WithExhume(kickedOwn, cost) ?? WithBecomeColor(kickedOwn, cost) ?? WithOrimsThunder(kickedOwn, cost) ?? WithCutADeal(kickedOwn, cost) ?? WithEyeForAnEye(kickedOwn, cost) ?? WithGoblinLore(kickedOwn, cost) ?? WithBandTogether(kickedOwn, cost) ?? WithConflagrate(kickedOwn, cost) ?? WithVolcanicEruption(kickedOwn, cost) ?? WithJuxtapose(kickedOwn, cost) ?? WithWildRicochet(kickedOwn, cost) ?? WithWheelOfMisfortune(kickedOwn, cost) ?? WithCleverConcealment(kickedOwn, cost) ?? WithSleightOfMind(kickedOwn, cost) ?? WithMagicalHack(kickedOwn, cost) ?? WithMindBend(kickedOwn, cost) ?? WithWhimOfVolrath(kickedOwn, cost) ?? WithCracklingDoom(kickedOwn, cost) ?? WithBribery(kickedOwn, cost) ?? WithAssassinsTrophy(kickedOwn, cost) ?? WithRecall(kickedOwn, cost) ?? WithReinsOfPower(kickedOwn, cost) ?? WithInsurrection(kickedOwn, cost) ?? WithWildfire(kickedOwn, cost) ?? WithSlaughterTheStrong(kickedOwn, cost) ?? WithBlackSunsZenith(kickedOwn, cost) ?? WithGazeOfGranite(kickedOwn, cost) ?? XManaValueSpells.Read(kickedOwn, cost) ?? WithDetonate(kickedOwn, cost) ?? WithSlottedDamage(kickedOwn, cost) ?? WithCometStorm(kickedOwn, cost) ?? WithDividedXDamage(kickedOwn, cost) ?? WithDrainPower(kickedOwn, cost) ?? WithDeathReturnPump(kickedOwn, cost) ?? WithDeathReturnVariants(kickedOwn, cost) ?? WithReturnSuspected(kickedOwn, cost) ?? WithTorrentOfSouls(kickedOwn, cost) ?? WithSlaveOfBolas(kickedOwn, cost) ?? WithSimulacrum(kickedOwn, cost) ?? WithSulfurousBlast(kickedOwn, cost) ?? WithMindsDesire(kickedOwn, cost) ?? WithDiminishingReturns(kickedOwn, cost) ?? WithHuntersInsight(kickedOwn, cost) ?? WithExpressiveIteration(kickedOwn, cost) ?? WithCullingRitual(kickedOwn, cost) ?? WithKirtarsWrath(kickedOwn, cost) ?? WithFarWanderings(kickedOwn, cost) ?? WithBrowbeat(kickedOwn, cost) ?? WithDuneblast(kickedOwn, cost) ?? WithChooseTypeBounce(kickedOwn, cost) ?? WithManaClash(kickedOwn, cost) ?? WithChainLightning(kickedOwn, cost) ?? WithVictimize(kickedOwn, cost) ?? WithProphecy(kickedOwn, cost) ?? WithAwakenSpells(kickedOwn, cost) ?? WithBalance(kickedOwn, cost) ?? WithPact(kickedOwn, cost) ?? WithDisruptingShoal(kickedOwn, cost) ?? WithSpellSnuff(kickedOwn, cost) ?? WithDiscardCostSpells(kickedOwn, cost) ?? WithLandTypeChange(kickedOwn, cost) ?? WithNextFlashSpells(kickedOwn, cost) ?? WithTwoTargetPump(kickedOwn, cost) ?? WithHatred(kickedOwn, cost) ?? WithBattleAtTheBridge(kickedOwn, cost) ?? WithViciousOffering(kickedOwn, cost) ?? WithDawnsTruce(kickedOwn, cost) ?? WithWearDown(kickedOwn, cost) ?? WithDewdropCure(kickedOwn, cost) ?? WithPeerlessRecycling(kickedOwn, cost) ?? WithLongRiversPull(kickedOwn, cost) ?? WithStarfallInvocation(kickedOwn, cost) ?? WithCoilingRebirth(kickedOwn, cost) ?? WithPullFromTomorrow(kickedOwn, cost) ?? WithOverwhelmingStampede(kickedOwn, cost) ?? WithMindTwist(kickedOwn, cost) ?? WithRunAwayTogether(kickedOwn, cost) ?? WithMartialCoup(kickedOwn, cost) ?? WithTimeWipe(kickedOwn, cost) ?? WithKindredDominance(kickedOwn, cost) ?? WithFinalFortune(kickedOwn, cost) ?? WithPeelFromReality(kickedOwn, cost) ?? WithManaGeyser(kickedOwn, cost) ?? WithAkromasVengeance(kickedOwn, cost) ?? WithDamnablePact(kickedOwn, cost) ?? WithEchoingTruth(kickedOwn, cost) ?? WithSeverTheBloodline(kickedOwn, cost) ?? WithMacabreWaltz(kickedOwn, cost) ?? WithPropheticBolt(kickedOwn, cost) ?? WithCruelUltimatum(kickedOwn, cost) ?? WithPromiseOfLoyalty(kickedOwn, cost) ?? WithTragicArrogance(kickedOwn, cost) ?? WithExsanguinate(kickedOwn, cost) ?? WithDebtToTheDeathless(kickedOwn, cost) ?? WithTormentOfHailfire(kickedOwn, cost) ?? WithDoomsday(kickedOwn, cost) ?? WithExhaustion(kickedOwn, cost) ?? WithWhiteSunsZenith(kickedOwn, cost) ?? WithEerieInterlude(kickedOwn, cost) ?? WithBlink(kickedOwn, cost) ?? WithFistsOfFlame(kickedOwn, cost) ?? WithDeemInferior(kickedOwn, cost) ?? WithCerebralVortex(kickedOwn, cost) ?? WithFractalAnomaly(kickedOwn, cost) ?? WithDecreeOfJustice(kickedOwn, cost) ?? WithExiledPowerDamage(kickedOwn, cost) ?? WithReturnToDust(kickedOwn, cost) ?? WithMoveCountersBetweenTargets(kickedOwn, cost) ?? WithUntargetedClauses(kickedOwn, cost) ?? WithTopCardsPick(kickedOwn, cost) ?? WithFightOrBite(kickedOwn, cost)
                    ?? WithToxicDeluge(kickedOwn, cost) ?? WithArcaneDenial(kickedOwn, cost) ?? WithCompulsiveResearch(kickedOwn, cost) ?? WithRiteOfReplication(kickedOwn, cost) ?? WithTargetedProgram(kickedOwn, cost) ?? WithLibrarySearch(kickedOwn, cost) ?? WithLifeFromTheLoam(kickedOwn, cost) ?? WithMultiTarget(kickedOwn, cost) ?? WithSeparateTargets(kickedOwn, cost)
                    ?? WithUpToOneTarget(kickedOwn, cost) ?? WithSelfExile(kickedOwn, cost) ?? WithDividedDamage(kickedOwn, cost)
                    ?? WithSacrificedOrRevealedPump(kickedOwn, cost) ?? WithCastingSacrifice(kickedOwn, cost) ?? WithCastSpentRiders(kickedOwn, cost);

    // The composed readers of Read, for a program with a closing sentence taken off (WithSelfExile).
    private static ICardAbility? Composed(CardDefinition own, MagicMana.ManaCost? cost) => TrailingQuestion(ComposedAny(own, cost));

    private static ICardAbility? ComposedAny(CardDefinition own, MagicMana.ManaCost? cost) =>
        ReadInternal(own, partial: false, cost) ?? WithUntargetedTail(own, cost) ?? WithTargetedBody(own, cost)
        ?? WithSyphonFlesh(own, cost) ?? WithParadoxicalOutcome(own, cost)
        ?? WithDarkPetition(own, cost)
        ?? WithEmptyThePits(own, cost)
        ?? WithNecromanticSelection(own, cost)
        ?? WithInspiringCall(own, cost) ?? WithDecreeOfPain(own, cost) ?? WithSyphonMind(own, cost) ?? WithPonder(own, cost) ?? WithPortent(own, cost) ?? WithFranticSearch(own, cost) ?? WithDisharmony(own, cost) ?? WithTapOrUntapTail(own, cost) ?? WithDamagePreventRegen(own, cost) ?? WithTeamworkSpells(own, cost) ?? WithDrainLife(own, cost) ?? WithFireball(own, cost) ?? WithDelayedCantrips(own, cost) ?? WithCantripLeftovers(own, cost) ?? WithBalduvianRage(own, cost) ?? WithPowerSink(own, cost) ?? WithCounterUnlessPay(own, cost) ?? WithBiomassMutation(own, cost) ?? WithReverseDamage(own, cost) ?? WithCurseOfTheSwine(own, cost) ?? WithCribSwap(own, cost) ?? WithTribalFlames(own, cost) ?? WithKeywordOnlySpell(own, cost) ?? WithTellingTime(own, cost) ?? WithIncrementalGrowth(own, cost) ?? WithIncrementalBlight(own, cost) ?? WithGiftsUngiven(own, cost) ?? WithBeseechTheMirror(own, cost) ?? WithExhume(own, cost) ?? WithBecomeColor(own, cost) ?? WithOrimsThunder(own, cost) ?? WithCutADeal(own, cost) ?? WithEyeForAnEye(own, cost) ?? WithGoblinLore(own, cost) ?? WithBandTogether(own, cost) ?? WithConflagrate(own, cost) ?? WithVolcanicEruption(own, cost) ?? WithJuxtapose(own, cost) ?? WithWildRicochet(own, cost) ?? WithWheelOfMisfortune(own, cost) ?? WithCleverConcealment(own, cost) ?? WithSleightOfMind(own, cost) ?? WithMagicalHack(own, cost) ?? WithMindBend(own, cost) ?? WithWhimOfVolrath(own, cost) ?? WithCracklingDoom(own, cost) ?? WithBribery(own, cost) ?? WithAssassinsTrophy(own, cost) ?? WithRecall(own, cost) ?? WithReinsOfPower(own, cost) ?? WithInsurrection(own, cost) ?? WithWildfire(own, cost) ?? WithSlaughterTheStrong(own, cost) ?? WithBlackSunsZenith(own, cost) ?? WithGazeOfGranite(own, cost) ?? XManaValueSpells.Read(own, cost) ?? WithDetonate(own, cost) ?? WithSlottedDamage(own, cost) ?? WithCometStorm(own, cost) ?? WithDividedXDamage(own, cost) ?? WithDrainPower(own, cost) ?? WithDeathReturnPump(own, cost) ?? WithDeathReturnVariants(own, cost) ?? WithReturnSuspected(own, cost) ?? WithTorrentOfSouls(own, cost) ?? WithSlaveOfBolas(own, cost) ?? WithSimulacrum(own, cost) ?? WithSulfurousBlast(own, cost) ?? WithMindsDesire(own, cost) ?? WithDiminishingReturns(own, cost) ?? WithHuntersInsight(own, cost) ?? WithExpressiveIteration(own, cost) ?? WithCullingRitual(own, cost) ?? WithKirtarsWrath(own, cost) ?? WithFarWanderings(own, cost) ?? WithBrowbeat(own, cost) ?? WithDuneblast(own, cost) ?? WithChooseTypeBounce(own, cost) ?? WithManaClash(own, cost) ?? WithChainLightning(own, cost) ?? WithVictimize(own, cost) ?? WithProphecy(own, cost) ?? WithAwakenSpells(own, cost) ?? WithBalance(own, cost) ?? WithPact(own, cost) ?? WithDisruptingShoal(own, cost) ?? WithSpellSnuff(own, cost) ?? WithDiscardCostSpells(own, cost) ?? WithLandTypeChange(own, cost) ?? WithNextFlashSpells(own, cost) ?? WithTwoTargetPump(own, cost) ?? WithHatred(own, cost) ?? WithBattleAtTheBridge(own, cost) ?? WithViciousOffering(own, cost) ?? WithDawnsTruce(own, cost) ?? WithWearDown(own, cost) ?? WithDewdropCure(own, cost) ?? WithPeerlessRecycling(own, cost) ?? WithLongRiversPull(own, cost) ?? WithStarfallInvocation(own, cost) ?? WithCoilingRebirth(own, cost) ?? WithPullFromTomorrow(own, cost) ?? WithOverwhelmingStampede(own, cost) ?? WithMindTwist(own, cost) ?? WithRunAwayTogether(own, cost) ?? WithMartialCoup(own, cost) ?? WithTimeWipe(own, cost) ?? WithKindredDominance(own, cost) ?? WithFinalFortune(own, cost) ?? WithPeelFromReality(own, cost) ?? WithManaGeyser(own, cost) ?? WithAkromasVengeance(own, cost) ?? WithDamnablePact(own, cost) ?? WithEchoingTruth(own, cost) ?? WithSeverTheBloodline(own, cost) ?? WithMacabreWaltz(own, cost) ?? WithPropheticBolt(own, cost) ?? WithCruelUltimatum(own, cost) ?? WithPromiseOfLoyalty(own, cost) ?? WithTragicArrogance(own, cost) ?? WithExsanguinate(own, cost) ?? WithDebtToTheDeathless(own, cost) ?? WithTormentOfHailfire(own, cost) ?? WithDoomsday(own, cost) ?? WithExhaustion(own, cost) ?? WithWhiteSunsZenith(own, cost) ?? WithEerieInterlude(own, cost) ?? WithBlink(own, cost) ?? WithFistsOfFlame(own, cost) ?? WithDeemInferior(own, cost) ?? WithCerebralVortex(own, cost) ?? WithFractalAnomaly(own, cost) ?? WithDecreeOfJustice(own, cost) ?? WithExiledPowerDamage(own, cost) ?? WithReturnToDust(own, cost) ?? WithMoveCountersBetweenTargets(own, cost) ?? WithUntargetedClauses(own, cost) ?? WithTopCardsPick(own, cost) ?? WithFightOrBite(own, cost)
        ?? WithToxicDeluge(own, cost) ?? WithArcaneDenial(own, cost) ?? WithCompulsiveResearch(own, cost) ?? WithRiteOfReplication(own, cost) ?? WithTargetedProgram(own, cost) ?? WithLibrarySearch(own, cost) ?? WithLifeFromTheLoam(own, cost) ?? WithMultiTarget(own, cost) ?? WithSeparateTargets(own, cost) ?? WithUpToOneTarget(own, cost) ?? WithCastSpentRiders(own, cost);

    /// <summary>A printed program with its last sentence taken off by a composed reader that performs that sentence itself.</summary>
    internal const string StrippedClosingKey = "magic.spell.stripped-closing";

    /// <summary>
    /// "&lt;program&gt;. Exile ~." (Praetor's Counsel, Time Stop): the rest of the printed program, then the spell exiles itself
    /// instead of going to the graveyard (ExileSelfSpellEffect, CR 608.2n).
    /// </summary>
    private static ICardAbility? WithSelfExile(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)
            || ProgramText(own) is not { } programText) return null;
        var closing = $" Exile {own.Name}.";
        if (!programText.EndsWith(closing, StringComparison.Ordinal) || programText.Length <= closing.Length + 2) return null;
        var stripped = WithOracleText(own, programText[..^closing.Length]);
        stripped = new CardDefinition
        {
            Id = stripped.Id, Name = stripped.Name, OracleText = stripped.OracleText, RulesText = stripped.RulesText, Types = stripped.Types,
            Keywords = stripped.Keywords, Tags = stripped.Tags, Stats = stripped.Stats, Costs = stripped.Costs,
            Abilities = stripped.Abilities, ManaValue = stripped.ManaValue, ManaColors = stripped.ManaColors,
            PrintedManaCost = stripped.PrintedManaCost, SetCode = stripped.SetCode, CollectorNumber = stripped.CollectorNumber,
            Rarity = stripped.Rarity, RulesVersion = stripped.RulesVersion, LocalizedNames = stripped.LocalizedNames,
            Extra = new Dictionary<string, System.Text.Json.JsonElement>(stripped.Extra)
            {
                [StrippedClosingKey] = System.Text.Json.JsonSerializer.SerializeToElement(true),
            },
        };
        return Composed(stripped, cost) is ActivatedAbility { Effects.Count: > 0 } program
            && !program.Effects.Any(effect => effect is ResolutionChoiceEffect or OptionalTriggerEffect)
            && program.Costs.All(item => item is MagicManaCost)
            ? new ActivatedAbility(program.Id, program.Name, program.Costs, program.Targets, [.. program.Effects, new ExileSelfSpellEffect()],
                own.OracleText, program.CanActivateOnSelf, program.Activation, program.IsManaAbility)
            : null;
    }

    /// <summary>
    /// "&lt;complete spell&gt;. &lt;one or two untargeted closing sentences&gt;." ("Destroy target creature with power 2 or less.
    /// Investigate.", "... You lose 2 life."): the base program followed by the closing instructions, read by the strict clause
    /// reader. Closing sentences that refer back (it, that, they, target) or ask a question are refused.
    /// </summary>
    // Composed readers complete only printed programs (or a mode of a printed modal spell), not edited texts.
    // The generic whole-program fallbacks also hold the row's number, cost, rarity and timing to a printed row; the mode of
    // a printed modal spell is admitted through its parent.
    // "Sorcery - Arcane Adventure": the subtypes are kept as one phrase, so a layout word is looked for word by word.
    private static bool HasTypeWord(CardDefinition own, string word) =>
        own.Types.Any(type => type.Split(' ').Contains(word, StringComparer.OrdinalIgnoreCase));

    internal static bool IsPrintedRowOrMode(CardDefinition own) =>
        own.Extra.ContainsKey(ModalSpells.SelectedModeKey) || own.Extra.ContainsKey(StrippedClosingKey)
        // A split face definition is built by the loader from a printed two-face row, like a modal mode.
        || own.Extra.ContainsKey(MagicCardPool.SelectedSplitFaceKey)
        // An instant or sorcery prints no power or toughness and no permanent type.
        || own.Stats is { Power: 0, Toughness: 0 } && !MagicCardTypes.IsPermanent(own.Types) && BundledMagicCatalogue.IsPrintedRow(own)
            // A half of an Adventure, Omen, split or flip card is read only through its own layout path, never standalone.
            && (own.Extra.ContainsKey(Adventure.SelectedKey)
                || !HasTypeWord(own, "Adventure") && !HasTypeWord(own, "Omen")
                    // The front face of a modal double-faced card with a land back is a whole spell of its own (CR 712.8a).
                    && (!BundledMagicCatalogue.HasSeparateHalf(own.SetCode, own.CollectorNumber)
                        || BundledMagicCatalogue.LandBackPair(own.SetCode, own.CollectorNumber) is { } mdfc && mdfc.Front == own.Name)
                    && !BundledMagicCatalogue.IsLetteredFace(own.SetCode, own.CollectorNumber));

    [System.Text.RegularExpressions.GeneratedRegex(@"\A(?:Devoid|Changeling|Convoke|Delve|Split second|Improvise|Rebound|Storm|Wither|(?:Flashback|Buyback|(?:[A-Z][a-z]+)?[Cc]ycling) (?:\{[^}]+\})+)\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ProgramNeutralKeyword();

    private static bool IsPrintedProgram(CardDefinition own) =>
        own.Extra.ContainsKey(ModalSpells.SelectedModeKey) || own.Extra.ContainsKey(StrippedClosingKey)
        || own.Extra.ContainsKey(MagicCardPool.SelectedSplitFaceKey)
        || BundledMagicCatalogue.IsPrintedText(own.Name, own.SetCode, own.OracleText);

    [System.Text.RegularExpressions.GeneratedRegex(@"\s*(?:<i>)?\([^()]*\)(?:</i>)?\s*(?:<i>|</i>)?", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ReminderText();

    /// <summary>
    /// The printed spell text as one paragraph for the whole-spell fallbacks: reminder text dropped and sentence lines
    /// ("... any target.$Scry 2.") joined. Null when a line is not a sentence (a keyword line such as "Cycling {2}" belongs
    /// to its own reader).
    /// </summary>
    /// <remarks>Every whole-spell reader asks for it, one after the other for the same card, so each thread keeps its last answer.</remarks>
    private static string? ProgramText(CardDefinition own)
    {
        if (_lastProgramText is { } last && ReferenceEquals(last.Own, own)) return last.Text;
        var text = ReadProgramText(own);
        _lastProgramText = (own, text);
        return text;
    }

    [ThreadStatic] private static (CardDefinition Own, string? Text)? _lastProgramText;

    private static string? ReadProgramText(CardDefinition own)
    {
        // Keyword lines that leave what the spell does on resolution unchanged (Devoid, Flashback, Cycling, Convoke, Delve, ...) belong
        // to their own readers and are not part of the spell's program. The flash-pay cast
        // sentence ("You may cast Rout as though it had flash if you pay {2} more...") is the
        // same kind of line: cast-side only, never resolution-side.
        var lines = own.OracleText.Split('$').Select(line => ReminderText().Replace(line, string.Empty).Trim())
            .Where(line => line.Length > 0 && !ProgramNeutralKeyword().IsMatch(line) && !FlashPayCast.IsLine(line, own.Name)).ToArray();
        // A closing quoted token ability ends with its own full stop inside the quotes (".\"").
        return lines.Length == 0 || lines.Any(line => !line.EndsWith('.') && !line.EndsWith(".\"", StringComparison.Ordinal)) ? null
            // "~ deals 3 damage to target creature and you gain 2 life.": two instructions in printed order, the gain read as its
            // own sentence (a spell whose every target became illegal does not resolve at all, CR 608.2b, so nothing is lost).
            : FrontedDuration().Replace(DamageThenGain().Replace(TokenDefinitionReader.WithQuotedAbilities(string.Join(" ", lines)),
                ". You gain ${n} life."), match => char.ToUpperInvariant(match.Groups["who"].Value[0]) + match.Groups["who"].Value[1..]
                + " " + match.Groups["what"].Value + " until end of turn.");
    }

    // "Until end of turn, target creature gets +1/+0 and gains first strike and lifelink.": the duration fronted (current
    // wording) is the same instruction as the duration at the end; only plain stat and keyword changes are moved.
    [System.Text.RegularExpressions.GeneratedRegex(@"(?<=\A|\. )Until end of turn, (?<who>target [a-z ,'-]+?|creatures you control) (?<what>(?:gets?|get) [+-]\d+/[+-]\d+(?: and gains? [a-z, ]+?)?|gains? [a-z, ]+?)\.", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex FrontedDuration();

    /// <summary>A trigger body with its duration fronted ("until end of turn, creatures you control get +1/+0.") in the
    /// duration-last wording, or null.</summary>
    internal static string? UnfrontDuration(string body) =>
        body.StartsWith("until end of turn, ", StringComparison.Ordinal)
        && FrontedDuration().Match("U" + body[1..]) is { Success: true, Index: 0 } match && match.Length == body.Length
            ? match.Groups["who"].Value + " " + match.Groups["what"].Value + " until end of turn." : null;

    [System.Text.RegularExpressions.GeneratedRegex(@"(?<=\bdeals \d+ damage to [^.]*?) and you gain (?<n>\d+) life\.", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex DamageThenGain();

    // "Choose a creature you control." opening a targeted program: the sentence names the one target.
    [System.Text.RegularExpressions.GeneratedRegex(@"\AChoose (?:a|an) (?<subject>.+)\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ChooseSubjectSentence();

    // "Its controller manifests dread." / "Its controller manifests the top card of their library." (reminder stripped by the caller).
    [System.Text.RegularExpressions.GeneratedRegex(@"\Aits controller manifests (?<dread>dread|the top card of their library)\.?\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ItsControllerManifests();

    /// <summary>
    /// A printed instant or sorcery whose whole text is one single-target instruction the trigger-body reader knows
    /// ("Destroy target creature with flying.", "Exile target attacking creature.", "Put a -1/-1 counter on target
    /// creature."): the same target and effects, chosen as the spell is cast (CR 601.2c).
    /// </summary>
    private static ICardAbility? WithTargetedBody(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own) || own.OracleText.Length < 2) return null;
        var text = programText;
        if (TargetedTriggerBody.Read(AsClause(text, own.Name), own.Name, allowSpellBody: false) is not { } body
            || body.Effects.Count == 0 || body.Effects.Any(effect => effect is OptionalTriggerEffect or TargetedBody)) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [body.Spec], body.Effects, own.OracleText);
    }

    /// <summary>
    /// A trigger body's resolution questions in their spell form: scry and surveil become resolution choices
    /// (ScryChoiceEffect, SurveilChoiceEffect), and "scry N, then draw ..." waits for the answer before drawing.
    /// </summary>
    private static IReadOnlyList<IEffect>? AsSpellQuestions(IReadOnlyList<IEffect> effects)
    {
        var converted = new List<IEffect>();
        foreach (var effect in effects)
        {
            if (effect is EntryScryEffect scry)
            {
                if (scry.ForActivation) return null;
                converted.Add(new ScryChoiceEffect(scry.Count));
            }
            else if (effect is SurveilEffect surveil) converted.Add(new SurveilChoiceEffect(surveil.Count));
            else converted.Add(effect);
        }
        if (converted is [ScryChoiceEffect { Then.Count: 0 } first, .. var following] && following.Count > 0
            && following.All(effect => !ExactTriggerBody.IsQuestion(effect)))
            return [new ScryChoiceEffect(first.Count, following)];
        return converted;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\ADraw a card for each creature you control with a \+1/\+1 counter on it\. [Tt][Hh]ose creatures gain indestructible until end of turn\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex InspiringCallSpell();

    /// <summary>"Each other player discards a card. You draw a card for each card discarded this way." (Syphon Mind).</summary>
    private static ICardAbility? WithSyphonMind(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)) return null;
        if (programText.Trim() != "Each other player discards a card. You draw a card for each card discarded this way.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            Array.Empty<ITargetSpec>(), [new SyphonMindEffect()], own.OracleText);
    }

    /// <summary>"Look at the top three cards of your library, then put them back in any order. You may shuffle [your library]. Draw a card." (Ponder).</summary>
    private static ICardAbility? WithPonder(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)) return null;
        if (programText.Trim() is not ("Look at the top three cards of your library, then put them back in any order. You may shuffle your library. Draw a card."
            or "Look at the top three cards of your library, then put them back in any order. You may shuffle. Draw a card.")) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            Array.Empty<ITargetSpec>(), [new PonderEffect()], own.OracleText);
    }

    /// <summary>"Look at the top three cards of target player's library, then put them back in any order.
    /// You may have that player shuffle their library. Draw a card at the beginning of the next turn's
    /// upkeep." (Portent); the delayed draw is the target player's.</summary>
    private static ICardAbility? WithPortent(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)) return null;
        if (programText.Trim() is not ("Look at the top three cards of target player's library, then put them back in any order. You may have that player shuffle their library. Draw a card at the beginning of the next turn's upkeep."
            or "Look at the top three cards of target player's library, then put them back in any order. You may have that player shuffle. Draw a card at the beginning of the next turn's upkeep.")) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new PlayerTargetSpec()], [new PortentEffect()], own.OracleText);
    }

    /// <summary>"Return up to three target land cards from your graveyard to your hand." (Life from the Loam).</summary>
    private static ICardAbility? WithLifeFromTheLoam(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)) return null;
        if (programText.Trim() != "Return up to three target land cards from your graveyard to your hand.") return null;
        var slot = new TargetSpec("target land card from your graveyard",
            (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard, Owner: var owner }
                && owner == chooser && MagicRules.HasCurrentType(state, id, MagicCardTypes.Land));
        var spec = new UpToTargetsSpec(slot, 3, 0);
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [spec], [new EachTargetEffect(3, [new ReturnToHandEffect { ToController = true }])], own.OracleText);
    }

    /// <summary>"As an additional cost to cast Toxic Deluge, pay X life. All creatures get -X/-X until
    /// end of turn." The life payment and X offers are ToxicDeluge's own (MagicRules).</summary>
    private static ICardAbility? WithToxicDeluge(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own) || !ToxicDeluge.IsAdditionalXLife(own)) return null;
        var trimmed = programText.Trim();
        if (trimmed != $"As an additional cost to cast {own.Name}, pay X life. All creatures get -X/-X until end of turn."
            && trimmed != "As an additional cost to cast this spell, pay X life. All creatures get -X/-X until end of turn.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            Array.Empty<ITargetSpec>(), [new AllCreaturesMinusAnnouncedXEffect()], own.OracleText);
    }

    /// <summary>"Counter target spell. Its controller may draw up to two cards at the beginning of the
    /// next turn's upkeep. You draw a card at the beginning of the next turn's upkeep." (Arcane Denial).</summary>
    private static ICardAbility? WithArcaneDenial(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)) return null;
        if (programText.Trim() != "Counter target spell. Its controller may draw up to two cards at the beginning of the next turn's upkeep. You draw a card at the beginning of the next turn's upkeep.")
            return null;
        var spec = new StackTargetSpec("target spell", (state, entry) => entry.Kind == StackItemKind.Spell);
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [spec], [new CounterTargetSpellEffect(), new ArcaneDenialDelayedEffect()], own.OracleText);
    }

    /// <summary>"Target player draws three cards. Then that player discards two cards unless they
    /// discard a land card." (Compulsive Research).</summary>
    private static ICardAbility? WithCompulsiveResearch(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        var t = programText.Trim();
        if (t != "Target player draws three cards. Then that player discards two cards unless they discard a land card."
            && t != "Target draws three cards. Then that player discard two cards unless they discard a land card.")
            return null;
        if (t == "Target player draws three cards. Then that player discards two cards unless they discard a land card."
            && (!IsPrintedProgram(own) || !IsPrintedRowOrMode(own))) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new PlayerTargetSpec()], [new DrawTargetPlayerEffect(3), new TargetPlayerDiscardUnlessKindEffect(2, "a land card")], own.OracleText);
    }

    // "Put a token onto the battlefield that's a copy of target creature. If ~ was kicked, put five of
    // those tokens onto the battlefield instead." (Rite of Replication, in its three printed wordings).
    [System.Text.RegularExpressions.GeneratedRegex(@"\A(?:Put a token onto the battlefield that's a copy of target creature|Put a token that's a copy of target creature onto the battlefield|Create a token that's a copy of target creature)\. If (?<who>[^,]+) was kicked, (?:put|create) five of those tokens (?:onto the battlefield )?instead\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex RiteOfReplicationBody();

    private static ICardAbility? WithRiteOfReplication(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)) return null;
        if (RiteOfReplicationBody().Match(programText.Trim()) is not { Success: true } rite
            || (rite.Groups["who"].Value != own.Name && rite.Groups["who"].Value != "this spell")) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new EntryPermanentTargetSpec("creature")],
            [new CreateTokenCopyEffect(target: true, amountValue: new KickedCopyCountValue(5, 1))], own.OracleText);
    }

    /// <summary>"Draw two cards, then discard two cards. Untap up to three lands." (Frantic Search): the
    /// mid-program discard resumes into the untap choice (MagicRules.ExecuteDiscardInstruction).</summary>
    private static ICardAbility? WithFranticSearch(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)) return null;
        if (programText.Trim() != "Draw two cards, then discard two cards. Untap up to three lands.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            Array.Empty<ITargetSpec>(),
            [new DrawCardsEffect(2), new DiscardEffect(2), new UntapUpToLandsEffect(3)], own.OracleText);
    }

    /// <summary>"Untap target attacking creature and remove it from combat. Gain control of that creature until end of turn." (Disharmony).</summary>
    private static ICardAbility? WithDisharmony(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)) return null;
        if (programText.Trim() != "Untap target attacking creature and remove it from combat. Gain control of that creature until end of turn.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [TargetFor("attacking creature")],
            [new UntapAndRemoveTargetFromCombatEffect(), new GainControlUntilEndOfTurnEffect(untapAndHaste: false)], own.OracleText);
    }

    // "You may tap or untap target <subject>. Draw a card [at the beginning of the next turn's upkeep]." (Twitch, Jolt):
    // the tap/untap choice is asked on resolution, and the closing draw rides its follow-up.
    [System.Text.RegularExpressions.GeneratedRegex(@"\AYou may tap or untap target (?<subj>artifact, creature, or land|permanent|creature|artifact|land)\. (?<tail>Draw a card\.|Draw a card at the beginning of the next turn's upkeep\.)\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex TapOrUntapTailText();

    private static ICardAbility? WithTapOrUntapTail(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)) return null;
        if (TapOrUntapTailText().Match(programText.Trim()) is not { Success: true } match) return null;
        var subject = match.Groups["subj"].Value;
        ITargetSpec spec = subject == "artifact, creature, or land" ? new ArtifactCreatureOrLandTargetSpec() : TargetFor(subject);
        IEffect[] tail = match.Groups["tail"].Value == "Draw a card."
            ? [new DrawCardsEffect(1)] : [new DelayedDrawEffect()];
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [spec], [new TapOrUntapTargetEffect(optional: true) { Tail = tail }], own.OracleText);
    }

    // "~ deals N damage to any target. That creature can't be regenerated this turn." (Disintegrate for N = X,
    // Carbonize for N = 3; the exile-if-it-would-die rider is WithExileRider's, stripped before this reads).
    [System.Text.RegularExpressions.GeneratedRegex(@"\A(?<who>.+?) deals (?<n>\d+) damage to any target\. That creature can't be regenerated this turn\.(?<rider> If the creature would die this turn, exile it instead\.)?\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex DamagePreventRegenText();

    private static ICardAbility? WithDamagePreventRegen(CardDefinition own, MagicMana.ManaCost? cost)
    {
        // No printed-row gates: this arm is reached through the exile-rider fallback on the rider-stripped
        // base definition, whose text is by construction not the printed row, and on AnnouncedXSpell's
        // numbered programs, which carry the rider themselves.
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (DamagePreventRegenText().Match(programText.Trim()) is not { Success: true } match
            || match.Groups["who"].Value != own.Name
            || !int.TryParse(match.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var amount)) return null;
        IEffect[] effects = match.Groups["rider"].Success
            ? [new DamageAndPreventRegenerationEffect(amount), new ExileIfDiesThisTurnEffect()]
            : [new DamageAndPreventRegenerationEffect(amount)];
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [MagicTargets.DamageTarget], effects, own.OracleText);
    }

    /// <summary>The Teamwork spells whose whole program is one base instruction plus its
    /// cast-using-teamwork variant (the tag Teamwork.PutOnTagsAtPayment leaves; see Teamwork.cs).
    /// Texts here are the post-strip programs (the Teamwork line is an other-zone field).</summary>
    private static ICardAbility? WithTeamworkSpells(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)) return null;
        var text = programText.Trim();
        ActivatedAbility Spell(ITargetSpec[] targets, IEffect[] effects) => new($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            targets, effects, own.OracleText);
        return own.Name switch
        {
            "Team Tactics" when text == "Target creature gains double strike until end of turn. If this spell was cast using teamwork, that creature also gains trample until end of turn."
                => Spell([MagicTargets.Creature],
                    [new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.DoubleStrike),
                     new ConditionalClauseEffect(Teamwork.Holds,
                         [new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.Trample)])]),
            "Beast Mode" when text == "Target creature gets +2/+2 and gains trample until end of turn. Also put a +1/+1 counter on that creature if this spell was cast using teamwork."
                => Spell([MagicTargets.Creature],
                    [new ModifyStatsEffect(2, 2, "until end of turn"),
                     new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.Trample),
                     new ConditionalClauseEffect(Teamwork.Holds,
                         [new AddCounterEffect(MagicCounters.PlusOnePlusOne, 1)])]),
            "Helicarrier Strike" when text == $"{own.Name} deals 2 damage to target attacking or blocking creature. If this spell was cast using teamwork, it deals 4 damage to that creature instead."
                => Spell([new TargetSpec("target attacking or blocking creature", (state, id) =>
                        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
                        && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
                        && (card.IsAttacking || card.BlockedBy.Count > 0))],
                    [new DamageTargetEffect(new TeamworkAmountValue(2, 4))]),
            "Repulsor Blast" when text == $"{own.Name} deals 5 damage to target creature. If this spell was cast using teamwork, it also deals 2 damage to that creature's controller."
                => Spell([MagicTargets.Creature],
                    [new DamageTargetEffect(5),
                     new ConditionalClauseEffect(Teamwork.Holds, [new DamageTargetControllerEffect(2)])]),
            "Heroic Teamwork" when text == "One or two target creatures each get +2/+1 until end of turn. If this spell was cast using teamwork, draw a card."
                => Spell([new UpToTargetsSpec(MagicTargets.Creature, 2, 1)],
                    [new EachTargetEffect(2, [new ModifyStatsEffect(2, 1, "until end of turn")]),
                     new ConditionalClauseEffect(Teamwork.Holds, [new DrawCardsEffect(1)])]),
            "Timeline Inquiry" when text == "Draw three cards. Then discard a card unless this spell was cast using teamwork."
                => Spell([], [new DrawCardsEffect(3),
                     new ConditionalClauseEffect(Teamwork.HoldsNot, [new DiscardEffect(1)])]),
            "We Say Thee Nay!" when text == "Counter target spell unless its controller pays {2}. Counter that spell unless its controller pays {4} instead if this spell was cast using teamwork."
                => Spell([new StackTargetSpec("target spell", (state, entry) => entry.Kind == StackItemKind.Spell)],
                    [new UnlessPaymentEffect(
                        new UnlessPaymentCondition(PaymentPayer.TargetController, new TeamworkAmountValue(2, 4)),
                        new CounterTargetSpellEffect(0))]),
            "Cruel Alliance" when text == "Exile target creature with mana value 3 or less. If this spell was cast using teamwork, instead exile target creature and you gain 3 life."
                => Spell([MagicTargets.Creature], [new TeamworkExileEffect()]),
            "Too Evil to Stay Dead" when text == "Choose target creature card in your graveyard with mana value 4 or less. If this spell was cast using teamwork, instead choose target creature card in your graveyard. Return the chosen card to the battlefield."
                => Spell([new TargetSpec("target creature card in your graveyard", (state, chooser, id) =>
                        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard, Owner: var owner } card
                        && owner == chooser && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature))],
                    [new TeamworkReturnGraveyardEffect()]),
            _ => null,
        };
    }

    // Drain Life / Soul Burn ("deals X damage to any target. You gain life equal to the damage
    // dealt, but not more ...") and Consume Spirit ("... and you gain X life"), read per announced
    // X through AnnouncedXSpell's numbered programs - hence no printed-row gates here.
    [System.Text.RegularExpressions.GeneratedRegex(@"\A(?<who>.+?) deals (?<n>\d+) damage to any target\. You gain life equal to the damage dealt, but not more (?:life )?than (?:the amount of \{[WUBRG]\} spent on (?:X|\d+), )?the player's life total before .+? dealt damage,? or the creature's toughness\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex DrainLifeText();

    [System.Text.RegularExpressions.GeneratedRegex(@"\A(?<who>.+?) deals (?<n>\d+) damage to any target(?: and you gain|\. You gain) (?<m>\d+) life\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ConsumeSpiritText();

    private static ICardAbility? WithDrainLife(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        var text = programText.Trim();
        IEffect[]? effects = null;
        if (DrainLifeText().Match(text) is { Success: true } drain && drain.Groups["who"].Value == own.Name
            && int.TryParse(drain.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var drained))
            effects = [new DrainLifeGainEffect(drained)];
        else if (ConsumeSpiritText().Match(text) is { Success: true } consume && consume.Groups["who"].Value == own.Name
            && int.TryParse(consume.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var dealt)
            && int.TryParse(consume.Groups["m"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var gained)
            && dealt == gained)
            effects = [new DamageTargetEffect(dealt), new ChangeLifeEffect(gained)];
        if (effects is null) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [MagicTargets.DamageTarget], effects, own.OracleText);
    }

    // "Fireball deals X damage divided evenly, rounded down, among any number of target creatures
    // and/or players. [Fireball] costs {1} more to cast for each target beyond the first." The
    // per-target surcharge is PerTargetExtraCost's; the even split is EvenDivideEffect's (it reads
    // the announced X from the cast's modes, so every numbered sample program is the same).
    [System.Text.RegularExpressions.GeneratedRegex(@"\A(?:(?<costwho>.+?) costs \{\d\} more to cast for each target beyond the first\. )?(?<who>.+?) deals (?<n>X|\d+) damage divided evenly, rounded down, among any number of (?:target creatures and/or players|targets)\.(?: (?<costwho2>.+?) costs \{\d\} more to cast for each target beyond the first\.)?\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex FireballText();

    private static ICardAbility? WithFireball(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (FireballText().Match(programText.Trim()) is not { Success: true } match
            || match.Groups["who"].Value != own.Name
            || (match.Groups["costwho"].Success && match.Groups["costwho"].Value != own.Name && match.Groups["costwho"].Value != "This spell")
            || (match.Groups["costwho2"].Success && match.Groups["costwho2"].Value != own.Name && match.Groups["costwho2"].Value != "This spell")) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new EvenDivideTargetsSpec()], [new EvenDivideEffect()], own.OracleText);
    }

    /// <summary>The delayed-draw cantrips whose first sentence has no standing reader (Gravebind,
    /// Soul Rend, Burnout, Telim'Tor's Edict): each closes with the next-upkeep draw.</summary>
    private static ICardAbility? WithDelayedCantrips(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)) return null;
        var draw = new DelayedDrawEffect();
        ActivatedAbility Spell(ITargetSpec[] targets, IEffect[] effects) => new($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            targets, effects, own.OracleText);
        return own.Name switch
        {
            "Gravebind" when programText.Trim() == "Target creature can't be regenerated this turn. Draw a card at the beginning of the next turn's upkeep."
                => Spell([MagicTargets.Creature], [new CantRegenerateTargetEffect(), draw]),
            "Soul Rend" when programText.Trim() == "Destroy target creature if it's white. A creature destroyed this way can't be regenerated. Draw a card at the beginning of the next turn's upkeep."
                => Spell([MagicTargets.Creature], [new DestroyIfColorEffect("white"), draw]),
            "Burnout" when programText.Trim() == "Counter target instant spell if it's blue. Draw a card at the beginning of the next turn's upkeep."
                => Spell([new StackTargetSpec("target instant spell", (state, entry) =>
                        entry.Kind == StackItemKind.Spell
                        && state.Cards.GetDefinition(entry.SourceCard).HasType(MagicCardTypes.Instant))],
                    [new CounterIfColorEffect("blue", MagicCardTypes.Instant), draw]),
            "Telim'Tor's Edict" when programText.Trim() == "Exile target permanent you own or control. Draw a card at the beginning of the next turn's upkeep."
                => Spell([new TargetSpec("target permanent you own or control", (state, chooser, id) =>
                        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } permanent
                        && (permanent.Owner == chooser || permanent.Controller == chooser))],
                    [new ExileEffect(), draw]),
            _ => null,
        };
    }

    /// <summary>Four more delayed-draw-era cantrips with a first sentence no standing reader takes
    /// whole (Foxfire, Solfatara, Join the Dead, Unholy Hunger).</summary>
    private static ICardAbility? WithCantripLeftovers(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)) return null;
        ActivatedAbility Spell(ITargetSpec[] targets, IEffect[] effects) => new($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            targets, effects, own.OracleText);
        return own.Name switch
        {
            "Foxfire" when programText.Trim() == "Untap target attacking creature. Prevent all combat damage that would be dealt to and dealt by that creature this turn. Draw a card at the beginning of the next turn's upkeep."
                => Spell([TargetFor("attacking creature")],
                    [new UntapTargetEffect(), new PreventCombatDamageToAndByTargetEffect(), new DelayedDrawEffect()]),
            "Solfatara" when programText.Trim() == "Target player can't play lands this turn. Draw a card at the beginning of the next turn's upkeep."
                => Spell([new PlayerTargetSpec()],
                    [new CantPlayLandsThisTurnEffect(), new DelayedDrawEffect()]),
            "Join the Dead" when programText.Trim() is "Target creature gets -5/-5 until end of turn. Descend 4 — That creature gets -10/-10 until end of turn instead if there are four or more permanent cards in your graveyard."
                or "Target creature gets -5/-5 until end of turn. Descend 4 -- That creature gets -10/-10 until end of turn instead if there are four or more permanent cards in your graveyard."
                => Spell([MagicTargets.Creature], [new JoinDeadEffect()]),
            "Unholy Hunger" when programText.Trim() is "Destroy target creature. Spell mastery — If there are two or more instant and/or sorcery cards in your graveyard, you gain 2 life."
                or "Destroy target creature. Spell mastery -- If there are two or more instant and/or sorcery cards in your graveyard, you gain 2 life."
                or "Destroy target creature. Spell mastery &mdash; If there are two or more instant and/or sorcery cards in your graveyard, you gain 2 life."
                => Spell([MagicTargets.Creature],
                    [new DestroyEffect(),
                     new ConditionalClauseEffect(
                         (state, source) => state.Zone(ZoneId.Of(ZoneKind.Graveyard, source.Controller)).Order
                             .Count(id => state.Cards.GetDefinition(id) is var def
                                 && (def.HasType(MagicCardTypes.Instant) || def.HasType(MagicCardTypes.Sorcery))) >= 2,
                         [new ChangeLifeEffect(2)])]),
            _ => null,
        };
    }

    // "Target attacking creature gets +X/+0 until end of turn. Draw a card at the beginning of the
    // next turn's upkeep." (Balduvian Rage): per announced X through AnnouncedXSpell's numbered
    // programs, hence no printed-row gates.
    [System.Text.RegularExpressions.GeneratedRegex(@"\ATarget attacking creature gets \+(?<n>X|\d+)/\+0 until end of turn\. Draw a card at the beginning of the next turn's upkeep\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex BalduvianRageText();

    private static ICardAbility? WithBalduvianRage(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (BalduvianRageText().Match(programText.Trim()) is not { Success: true } match) return null;
        var amount = match.Groups["n"].Value == "X" ? 0
            : int.Parse(match.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture);
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [TargetFor("attacking creature")],
            [new ModifyStatsEffect(amount, 0, "until end of turn"), new DelayedDrawEffect()], own.OracleText);
    }

    // "Counter target spell unless its controller pays {X}. If they don't, that player taps all
    // lands with mana abilities they control and empties their mana pool." (Power Sink): read per
    // announced X through AnnouncedXSpell's numbered programs, hence no printed-row gates.
    [System.Text.RegularExpressions.GeneratedRegex(@"\ACounter target spell unless its controller pays \{(?<n>X|\d+)\}\. If they don't, that player taps all lands with mana abilities they control and empties their mana pool\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex PowerSinkText();

    private static ICardAbility? WithPowerSink(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (PowerSinkText().Match(programText.Trim()) is not { Success: true } match) return null;
        IDynamicValue amount = match.Groups["n"].Value == "X" ? new AnnouncedXValue()
            : new StaticValue(int.Parse(match.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture));
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new StackTargetSpec("target spell", (state, entry) => entry.Kind == StackItemKind.Spell)],
            [new UnlessPaymentEffect(new UnlessPaymentCondition(PaymentPayer.TargetController, amount),
                new CompositeEffect([new TapLandsAndEmptyPoolEffect(), new CounterTargetSpellEffect(0)]))],
            own.OracleText);
    }

    // "Counter target spell unless its controller pays {X}." (Clash of Wills, Logic Knot),
    // its "Scry 2." tail (Condescend) and Syncopate's exile-instead tail: the bare
    // unless-pay counter at the announced X. The
    // generic clause reader refuses a bare {X} (UnlessPaymentOf answers only fixed numbers and
    // where-X-is forms), and AnnouncedXSpell refuses the braced {X} in the text, so this
    // composed reader owns the exact shape like WithPowerSink above.
    [System.Text.RegularExpressions.GeneratedRegex(@"\ACounter target spell unless its controller pays \{(?<n>X|\d+)\}\.(?: Scry (?<s>\d+)\.|(?<exile> If that spell is countered this way, exile it instead of putting it into its owner's graveyard\.))?\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex CounterUnlessPayText();

    // "Breath of Darigaaz deals 1 damage to each creature without flying and each player. If
    // Breath of Darigaaz was kicked, it deals 4 damage to each creature without flying and
    // each player instead." (Breath of Darigaaz): the kicker-instead sweep; the generic
    // kicker reader's base re-read does not reach this sentence shape.
    [System.Text.RegularExpressions.GeneratedRegex(@"\A(?<who>.+?) deals (?<n>\d+) damage to each creature without flying and each player\. If \k<who> was kicked, it deals (?<m>\d+) damage to each creature without flying and each player instead\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex BreathOfDarigaazText();

    private static ICardAbility? WithBreathOfDarigaaz(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (BreathOfDarigaazText().Match(programText.Trim()) is not { Success: true } match
            || match.Groups["who"].Value != own.Name) return null;
        var unkicked = int.Parse(match.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture);
        var kicked = int.Parse(match.Groups["m"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture);
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new UnkickedEffect([new SourceDamageSweepEffect(unkicked, SweepFilter.WithoutFlying, players: true)]),
             new KickedEffect([new SourceDamageSweepEffect(kicked, SweepFilter.WithoutFlying, players: true)])],
            own.OracleText);
    }

    // "Creatures you control become X/X until end of turn." (Biomass Mutation), and its
    // concrete probe form "become 3/3" that AnnouncedXSpell's X probes read.
    [System.Text.RegularExpressions.GeneratedRegex(@"\ACreatures you control become (?<n>\d+)/\k<n> until end of turn\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex BecomeNumericText();

    // Newer wording: "Creatures you control have base power and toughness X/X until end of turn."
    [System.Text.RegularExpressions.GeneratedRegex(@"\ACreatures you control have base power and toughness (?<n>\d+)/\k<n> until end of turn\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex BaseNumericText();

    private static ICardAbility? WithBiomassMutation(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        var trimmed = programText.Trim();
        BecomeCreaturesXXEffect? effect = null;
        if ((trimmed == "Creatures you control become X/X until end of turn."
                || trimmed == "Creatures you control have base power and toughness X/X until end of turn.")
            && own.PrintedManaCost?.Contains("{X}", StringComparison.Ordinal) == true)
            effect = new BecomeCreaturesXXEffect();
        else if (BecomeNumericText().Match(trimmed) is { Success: true } numeric
            && int.TryParse(numeric.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var fixedAmount))
            effect = new BecomeCreaturesXXEffect(fixedAmount);
        else if (BaseNumericText().Match(trimmed) is { Success: true } baseNumeric
            && int.TryParse(baseNumeric.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var baseFixed))
            effect = new BecomeCreaturesXXEffect(baseFixed);
        if (effect is null) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [effect],
            own.OracleText);
    }

    // "The next time a source of your choice would deal damage to you this turn, prevent
    // that damage. You gain life equal to the damage prevented this way." (Reverse Damage).
    private static ICardAbility? WithReverseDamage(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || programText.Trim() != "The next time a source of your choice would deal damage to you this turn, prevent that damage. You gain life equal to the damage prevented this way.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new ReverseDamageChoiceEffect()],
            own.OracleText);
    }

    // "Exile X target creatures. For each creature exiled this way, its controller puts
    // a 2/2 green Boar creature token onto the battlefield." (Curse of the Swine),
    // and its concrete probe form.
    [System.Text.RegularExpressions.GeneratedRegex(@"\AExile (?<n>\d+) target creatures\. For each creature exiled this way, its controller (?:puts a 2/2 green Boar creature token onto the battlefield|creates a 2/2 green Boar creature token)\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex CurseNumericText();

    private static ICardAbility? WithCurseOfTheSwine(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        var trimmed = programText.Trim();
        CurseOfTheSwineEffect? effect = null;
        if ((trimmed == CurseOfTheSwineRecipe.Text || trimmed == CurseOfTheSwineRecipe.CreatesText)
            && own.PrintedManaCost?.Contains("{X}", StringComparison.Ordinal) == true)
            effect = new CurseOfTheSwineEffect();
        else if (CurseNumericText().Match(trimmed) is { Success: true } numeric
            && int.TryParse(numeric.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var fixedAmount))
            effect = new CurseOfTheSwineEffect(fixedAmount);
        if (effect is null) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [effect],
            own.OracleText);
    }

    // "Exile target creature. Its controller creates a 1/1 colorless Shapeshifter
    // creature token with changeling." (Crib Swap; older printings say "puts").
    private static ICardAbility? WithCribSwap(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        var trimmed = programText.Trim();
        if (trimmed != CribSwapRecipe.Text && trimmed != CribSwapRecipe.CreatesText) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [MagicTargets.Creature],
            [new CribSwapEffect()],
            own.OracleText);
    }

    // "Domain - Tribal Flames deals X damage to any target, where X is the number of
    // basic land types among lands you control." (Tribal Flames).
    private static ICardAbility? WithTribalFlames(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        var trimmed = programText.Trim();
        if (trimmed != TribalFlamesRecipe.Text && trimmed != TribalFlamesRecipe.ShortText) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new DamageTargetSpec(creaturesOnly: false)],
            [new DamageTargetEffect(new DomainDamageAmount())],
            own.OracleText);
    }

    // A spell whose whole text is keyword/other-zone lines (Throes of Chaos: "Cascade.
    // Retrace."): there is no resolution instruction to read, so the program is empty
    // and the keywords/triggers do the work. Every field must be a line the engine
    // already owns, so a body the readers missed still refuses.
    private static ICardAbility? WithKeywordOnlySpell(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))) return null;
        var fields = own.OracleText.Split('$')
            .Select(field => ReminderText().Replace(field, string.Empty).Trim())
            .Where(field => field.Length > 0).ToArray();
        if (fields.Length == 0
            || !fields.All(field => Flashback.IsOtherZoneField(field, own.Name) || ProgramNeutralKeyword().IsMatch(field))) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [],
            own.OracleText);
    }

    // "~ deals 1 damage to any target, 2 damage to another any target, and 3 damage to a
    // third any target." (Cone of Flame; Arc Trail is the two-slot form): the fixed
    // portions are the divided-damage entry counts, so the existing divided machinery
    // carries them — a recipient chosen for several portions simply takes the sum.
    [System.Text.RegularExpressions.GeneratedRegex(@"\A(?<who>.+?) deals (?<a>\d+) damage to any target(?:,| and) (?<b>\d+) damage to (?:another any|any other) target(?:, and (?<c>\d+) damage to a third any target)?\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex SlottedDamageText();

    private static ICardAbility? WithSlottedDamage(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (SlottedDamageText().Match(programText.Trim()) is not { Success: true } match
            || match.Groups["who"].Value != own.Name) return null;
        int Parse(string group) => int.Parse(match.Groups[group].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture);
        var portions = match.Groups["c"].Success ? new[] { Parse("a"), Parse("b"), Parse("c") } : new[] { Parse("a"), Parse("b") };
        var total = portions.Sum();
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new DividedDamageAmongSpec(total, portions.Length, players: true, creaturesOnly: false, null, programText.Trim())],
            [new DividedDamageAmongEffect(total)],
            own.OracleText);
    }

    // "Choose any target, then choose another any target for each time Comet Storm was
    // kicked. Comet Storm deals X damage to each of them." (Comet Storm).
    private static ICardAbility? WithCometStorm(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))
            || !CometStormRecipe.Matches(own)) return null;
        // ProgramText is null over the period-less Multikicker line; join the other fields.
        var trimmed = string.Join(" ", own.OracleText.Split('$').Select(field => field.Trim())
            .Where(field => field.Length > 0 && !Multikicker.IsLine(field)));
        if (trimmed != CometStormRecipe.Text) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new CometStormEffect()],
            own.OracleText);
    }

    // "Rolling Thunder deals X damage divided as you choose among any number of
    // target creatures and/or players." (Rolling Thunder): X damage, free division.
    private static ICardAbility? WithDividedXDamage(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))
            || !DividedXRecipe.Matches(own) || DividedXRecipe.Read(own) is not { } read) return null;
        var program = ProgramText(own)?.Trim();
        // Fire Covenant's pay-X-life additional-cost sentence leads the program; it is
        // collected by the ToxicDeluge machinery, not part of the damage instruction.
        if (program is not null && program.StartsWith("As an additional cost to cast ", StringComparison.Ordinal)
            && program.IndexOf(". ", StringComparison.Ordinal) is { } cut && cut > 0)
            program = program[(cut + 2)..];
        if (program != read.Sentence) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new DividedXEffect(read.Subject, read.Amount)],
            own.OracleText);
    }

    // "Look at the top three cards of your library. Put one of those cards into your
    // hand, one on top of your library, and one on the bottom of your library."
    // (Telling Time): the sequential hand/top/bottom process (TellingTimeEffect).
    private static ICardAbility? WithTellingTime(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || programText.Trim() != "Look at the top three cards of your library. Put one of those cards into your hand, one on top of your library, and one on the bottom of your library.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new TellingTimeEffect()],
            own.OracleText);
    }

    // "Put a +1/+1 counter on target creature, two +1/+1 counters on another
    // target creature, and three +1/+1 counters on a third target creature."
    // (Incremental Growth).
    private static ICardAbility? WithIncrementalGrowth(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || programText.Trim() != "Put a +1/+1 counter on target creature, two +1/+1 counters on another target creature, and three +1/+1 counters on a third target creature.") return null;
        // "another target creature" and "a third target creature": one distinct-object group (CR 115.3).
        var slot = MultiTargetGroup.Group(MagicTargets.Creature);
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [slot, slot, slot],
            [new IncrementalGrowthEffect()],
            own.OracleText);
    }

    // "Put a -1/-1 counter on target creature, two -1/-1 counters on another target creature,
    // and three -1/-1 counters on a third target creature." (Incremental Blight).
    private static ICardAbility? WithIncrementalBlight(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || programText.Trim() != "Put a -1/-1 counter on target creature, two -1/-1 counters on another target creature, and three -1/-1 counters on a third target creature.") return null;
        // "another target creature" and "a third target creature": one distinct-object group (CR 115.3).
        var slot = MultiTargetGroup.Group(MagicTargets.Creature);
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [slot, slot, slot],
            [new IncrementalGrowthEffect(MagicCounters.MinusOneMinusOne)],
            own.OracleText);
    }

    // Beseech the Mirror: the search to exile, then the free cast if bargained or the hand (BeseechTheMirror.cs).
    private static ICardAbility? WithBeseechTheMirror(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!own.HasType(MagicCardTypes.Sorcery) || ProgramText(own)?.Trim() != BeseechTheMirror.ProgramText)
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            Array.Empty<ITargetSpec>(), [new BeseechSearchEffect(), new BeseechCastEffect()], own.OracleText);
    }

    // "Search your library for up to four cards with different names and reveal them. Target
    // opponent chooses two of those cards. Put the chosen cards into your graveyard and the
    // rest into your hand. Then shuffle your library." (Gifts Ungiven).
    private static ICardAbility? WithGiftsUngiven(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))
            || ProgramText(own)?.Trim() != "Search your library for up to four cards with different names and reveal them. Target opponent chooses two of those cards. Put the chosen cards into your graveyard and the rest into your hand. Then shuffle your library.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new PlayerTargetSpec(opponentsOnly: true)],
            [new GiftsUngivenEffect()],
            own.OracleText);
    }

    // "Destroy each nonland permanent with converted mana cost X or less."
    // (Gaze of Granite).
    private static ICardAbility? WithGazeOfGranite(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))
            || !GazeOfGraniteRecipe.Matches(own)) return null;
        if (ProgramText(own)?.Trim() is not { } gazeText
            || (gazeText != GazeOfGraniteRecipe.Text && gazeText != GazeOfGraniteRecipe.ManaValueText)) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new GazeOfGraniteEffect()],
            own.OracleText);
    }

    // "Destroy target artifact with converted mana cost X. It can't be regenerated.
    // Detonate deals X damage to that artifact's controller." (Detonate).
    private static ICardAbility? WithDetonate(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))
            || !DetonateRecipe.Matches(own)) return null;
        if (ProgramText(own)?.Trim() != DetonateRecipe.Text) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new DetonateChoiceEffect()],
            own.OracleText);
    }

    // "Each player puts a creature card from their graveyard onto the battlefield."
    // (Exhume): the sequential per-player choice process (ExhumeEffect).
    private static ICardAbility? WithExhume(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || programText.Trim() != "Each player puts a creature card from their graveyard onto the battlefield.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new ExhumeEffect()],
            own.OracleText);
    }

    // "Target spell or permanent becomes <color>." (the lace cycle).
    [System.Text.RegularExpressions.GeneratedRegex(@"\ATarget spell or permanent becomes (?<color>black|Blue|blue|white|red|green)\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex BecomeColorText();

    private static ICardAbility? WithBecomeColor(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || BecomeColorText().Match(programText.Trim()) is not { Success: true } match) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new SpellOrPermanentTargetSpec()],
            [new BecomeColorEffect(match.Groups["color"].Value.ToLowerInvariant())],
            own.OracleText);
    }

    // "Destroy target artifact or enchantment. If Orim's Thunder was kicked, it deals
    // damage equal to that permanent's converted mana cost to target creature."
    // (Orim's Thunder): one cast target; the kicked creature is chosen on resolution.
    private static ICardAbility? WithOrimsThunder(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))
            || !OrimsThunderRecipe.Matches(own)) return null;
        // ProgramText is null over the period-less Kicker line; join the other fields.
        var trimmed = string.Join(" ", own.OracleText.Split('$').Select(field => field.Trim())
            .Where(field => field.Length > 0 && !Kicker.IsLine(field)));
        if (trimmed != OrimsThunderRecipe.TextFor(own.Name)) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new TargetSpec("target artifact or enchantment", (state, id) =>
                state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
                && (MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact)
                    || MagicRules.HasCurrentType(state, id, MagicCardTypes.Enchantment)))],
            [new DestroyEffect(), new OrimKickedChoiceEffect()],
            own.OracleText);
    }

    // "Each opponent draws a card, then you draw a card for each opponent who drew
    // a card this way." (Cut a Deal).
    private static ICardAbility? WithCutADeal(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || programText.Trim() != "Each opponent draws a card, then you draw a card for each opponent who drew a card this way.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new CutADealEffect()],
            own.OracleText);
    }

    // "Discard X cards, then return a card from your graveyard to your hand for each card
    // discarded this way. Exile Recall." (Recall at {X}{X}{U}): the discard-and-return
    // process (RecallDiscardEffect, then its return follow-up, which exiles the spell).
    private static ICardAbility? WithRecall(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || !RecallRecipe.Matches(own)
            || ProgramText(own) is not { } programText || programText.Trim() != RecallRecipe.Text) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new RecallEffect()],
            own.OracleText);
    }

    // "Untap all creatures you control and all creatures target opponent controls. You and that
    // opponent each gain control of all creatures the other controls until end of turn. Those
    // creatures gain haste until end of turn." (Reins of Power): the army swap (ReinsOfPowerEffect).
    private static ICardAbility? WithReinsOfPower(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || programText.Trim() != "Untap all creatures you control and all creatures target opponent controls. You and that opponent each gain control of all creatures the other controls until end of turn. Those creatures gain haste until end of turn.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new PlayerTargetSpec(opponentsOnly: true)],
            [new ReinsOfPowerEffect()],
            own.OracleText);
    }

    // "Untap all creatures and gain control of them until end of turn. They gain haste until end
    // of turn." (Insurrection): the mass theft (InsurrectionEffect).
    private static ICardAbility? WithInsurrection(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || programText.Trim() != "Untap all creatures and gain control of them until end of turn. They gain haste until end of turn.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new InsurrectionEffect()],
            own.OracleText);
    }

    // "Each player sacrifices four lands. Wildfire deals 4 damage to each
    // creature." (Wildfire): the sequential sacrifice process (WildfireEffect).
    private static ICardAbility? WithWildfire(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || programText.Trim() != "Each player sacrifices four lands. Wildfire deals 4 damage to each creature.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new WildfireEffect()],
            own.OracleText);
    }

    // "Each player chooses any number of creatures they control with total power 4 or
    // less, then sacrifices all other creatures they control." (Slaughter the Strong,
    // Destined Confrontation): the sequential keep-or-sacrifice process.
    private static ICardAbility? WithSlaughterTheStrong(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || programText.Trim() != "Each player chooses any number of creatures they control with total power 4 or less, then sacrifices all other creatures they control.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new SlaughterTheStrongEffect()],
            own.OracleText);
    }

    // "Put X -1/-1 counters on each creature. Shuffle Black Sun's Zenith into its
    // owner's library." (Black Sun's Zenith).
    private static ICardAbility? WithBlackSunsZenith(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))
            || !BlackSunsZenithRecipe.Matches(own)) return null;
        if (ProgramText(own)?.Trim() != BlackSunsZenithRecipe.TextFor(own.Name)) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new BlackSunsZenithEffect(), new ShuffleSelfIntoOwnersLibraryEffect()],
            own.OracleText);
    }

    // "The next time a source of your choice would deal damage to you this turn,
    // instead that source deals that much damage to you and Eye for an Eye deals
    // that much damage to that source's controller." (Eye for an Eye).
    private static ICardAbility? WithEyeForAnEye(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || programText.Trim() != "The next time a source of your choice would deal damage to you this turn, instead that source deals that much damage to you and Eye for an Eye deals that much damage to that source's controller.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new EyeChoiceEffect()],
            own.OracleText);
    }

    // "Draw four cards, then discard three cards at random." (Goblin Lore,
    // Control of the Court).
    private static ICardAbility? WithGoblinLore(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || programText.Trim() != "Draw four cards, then discard three cards at random.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new DrawCardsEffect(4), new DiscardAtRandomEffect(3, null)],
            own.OracleText);
    }

    // "Up to two target creatures you control each deal damage equal to their
    // power to another target creature." (Band Together).
    private static ICardAbility? WithBandTogether(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || programText.Trim() != "Up to two target creatures you control each deal damage equal to their power to another target creature.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new BandTogetherEffect()],
            own.OracleText);
    }

    // "Conflagrate deals X damage divided as you choose among any number of target
    // creatures and/or players. Flashback {R}{R}, Discard X cards." (Conflagrate):
    // the DividedX process; the discard-X cost rides the chosen cost cards.
    private static ICardAbility? WithConflagrate(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))
            || !ConflagrateRecipe.Matches(own)) return null;
        var trimmed = string.Join(" ", own.OracleText.Split('$').Select(field => field.Trim())
            .Where(field => field.Length > 0 && !Flashback.IsLine(field)));
        if (trimmed != ConflagrateRecipe.Text) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new DividedXEffect(DividedXSubject.AnyCreatureOrPlayer)],
            own.OracleText);
    }

    // "Change the text of target spell or permanent by replacing all instances of one color
    // word with another." (Sleight of Mind) / "... one basic land type with another." (Magical Hack).
    private static ICardAbility? WithTextChange(CardDefinition own, MagicMana.ManaCost? cost, string program, string[] words)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))
            || ProgramText(own)?.Trim() != program) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new SpellOrPermanentTargetSpec()],
            [new TextChangeWordEffect(words)],
            own.OracleText);
    }

    private static ICardAbility? WithSleightOfMind(CardDefinition own, MagicMana.ManaCost? cost) =>
        WithTextChange(own, cost,
            "Change the text of target spell or permanent by replacing all instances of one color word with another.",
            ["white", "blue", "black", "red", "green"]);

    private static ICardAbility? WithMagicalHack(CardDefinition own, MagicMana.ManaCost? cost) =>
        WithTextChange(own, cost,
            "Change the text of target spell or permanent by replacing all instances of one basic land type with another.",
            ["plains", "island", "swamp", "mountain", "forest"]);

    // "Change the text of target permanent by replacing all instances of one color word with
    // another or one basic land type with another." (Mind Bend, indefinite) and "... until end
    // of turn." (Whim of Volrath, with buyback): permanent-only text changes.
    private static readonly string[] PermanentTextWords =
        ["white", "blue", "black", "red", "green", "plains", "island", "swamp", "mountain", "forest"];

    private static ICardAbility? WithPermanentTextChange(CardDefinition own, MagicMana.ManaCost? cost, string program, bool untilEndOfTurn)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))
            || ProgramText(own)?.Trim() != program) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new EntryPermanentTargetSpec("permanent")],
            [new TextChangeWordEffect(PermanentTextWords, untilEndOfTurn)],
            own.OracleText);
    }

    private static ICardAbility? WithMindBend(CardDefinition own, MagicMana.ManaCost? cost) =>
        WithPermanentTextChange(own, cost,
            "Change the text of target permanent by replacing all instances of one color word with another or one basic land type with another.",
            untilEndOfTurn: false);

    private static ICardAbility? WithWhimOfVolrath(CardDefinition own, MagicMana.ManaCost? cost) =>
        WithPermanentTextChange(own, cost,
            "Change the text of target permanent by replacing all instances of one color word with another or one basic land type with another until end of turn.",
            untilEndOfTurn: true);

    // "Crackling Doom deals 2 damage to each opponent. Each opponent sacrifices a creature with
    // the greatest power among creatures they control."
    private static ICardAbility? WithCracklingDoom(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))) return null;
        var match = System.Text.RegularExpressions.Regex.Match(ProgramText(own)?.Trim() ?? "",
            @"\ACrackling Doom deals (?<n>\d+) damage to each opponent\. Each opponent sacrifices a creature with the greatest power among creatures (?:they|that player) control\.\z",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        if (!match.Success
            || !int.TryParse(match.Groups["n"].Value, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var damage)) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            Array.Empty<ITargetSpec>(),
            [new DamageEachOpponentEffect(damage), new CracklingDoomEffect()],
            own.OracleText);
    }

    // "Search target opponent's library for a creature card and put that card onto the
    // battlefield under your control. Then that player shuffles their library." (Bribery).
    private static ICardAbility? WithBribery(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))
            || ProgramText(own)?.Trim() != "Search target opponent's library for a creature card and put that card onto the battlefield under your control. Then that player shuffles their library.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new PlayerTargetSpec(opponentsOnly: true)],
            [new BriberySearchEffect()],
            own.OracleText);
    }

    // "Any number of target nonland permanents you control phase out." (Clever Concealment).
    private static ICardAbility? WithCleverConcealment(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))
            || ProgramText(own)?.Trim() != "Any number of target nonland permanents you control phase out.") return null;
        var single = new TargetSpec("target nonland permanent you control",
            (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
                && card.Controller == chooser && !card.PhasedOut
                && !MagicRules.HasCurrentType(state, id, MagicCardTypes.Land));
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new UpToTargetsSpec(single, int.MaxValue, 0)],
            [new PhaseOutTargetsEffect()],
            own.OracleText);
    }

    // "Each player secretly chooses a number 0 or greater, then all players reveal those
    // numbers simultaneously and determine the highest and lowest numbers revealed this way.
    // Wheel of Misfortune deals damage equal to the highest number to each player who chose
    // that number. Each player who didn't choose the lowest number discards their hand, then
    // draws seven cards." (Wheel of Misfortune).
    private static ICardAbility? WithWheelOfMisfortune(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))
            || ProgramText(own)?.Trim() != WheelOfMisfortune.Text) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new WheelOfMisfortuneEffect()],
            own.OracleText);
    }

    // "You may choose new targets for target instant or sorcery spell. Then copy that spell.
    // You may choose new targets for the copy." (Wild Ricochet).
    private static ICardAbility? WithWildRicochet(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))
            || ProgramText(own)?.Trim() != WildRicochet.Text) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new StackTargetSpec("target instant or sorcery spell", (state, stackEntry) =>
                stackEntry is { Kind: StackItemKind.Spell, Countered: false }
                && (MagicRules.IsCopiedChannel(stackEntry) || MagicRules.IsSpellCopy(stackEntry)
                    || state.Cards.TryGet(stackEntry.SourceCard) is { Zone.Kind: ZoneKind.Stack } card
                        && (MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Instant)
                            || MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Sorcery))))],
            [new WildRicochetEffect()],
            own.OracleText);
    }

    // "You and target player exchange control of the creature you each control with the highest
    // converted mana cost. Then exchange control of artifacts the same way." (Juxtapose).
    private static ICardAbility? WithJuxtapose(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))
            || own.OracleText.Split('$').Select(field => field.Trim()).FirstOrDefault(field =>
                field.StartsWith("You and target player exchange control of the creature you each control", StringComparison.Ordinal)) is null
            || ProgramText(own)?.Trim() != "You and target player exchange control of the creature you each control with the highest converted mana cost. Then exchange control of artifacts the same way. If two or more permanents a player controls are tied for highest cost, their controller chooses one of them.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new PlayerTargetSpec()],
            [new JuxtaposeEffect()],
            own.OracleText);
    }

    // "Destroy X target Mountains. Volcanic Eruption deals damage to each creature and each
    // player equal to the number of Mountains put into a graveyard this way." (Volcanic
    // Eruption): the target count is the announced X (AnnouncedXTargetsSpec).
    private static ICardAbility? WithVolcanicEruption(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))
            || !VolcanicEruptionRecipe.Matches(own)) return null;
        if (ProgramText(own)?.Trim() != VolcanicEruptionRecipe.Text) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new AnnouncedXTargetsSpec(VolcanicEruptionRecipe.MountainTarget)],
            [new VolcanicEruptionEffect()],
            own.OracleText);
    }

    // "Destroy target permanent an opponent controls. Its controller may search their
    // library for a basic land card, put it onto the battlefield, then shuffle."
    // (Assassin's Trophy).
    private static ICardAbility? WithAssassinsTrophy(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || (programText.Trim() != "Destroy target permanent an opponent controls. Its controller may search their library for a basic land card, put it onto the battlefield, then shuffle their library."
                && programText.Trim() != "Destroy target permanent an opponent controls. Its controller may search their library for a basic land card, put it onto the battlefield, then shuffle.")) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new TargetSpec("target permanent an opponent controls",
                (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
                    && card.Controller != chooser
                    && MagicCardTypes.IsPermanent(MagicRules.CurrentTypeSymbols(state, id)))],
            [new DestroyEffect(), new TrophySearchChoiceEffect()],
            own.OracleText);
    }

    // "Target player activates a mana ability of each land they control. Then put all
    // mana from that player's mana pool into yours." (Drain Power).
    private static ICardAbility? WithDrainPower(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || programText.Trim() != "Target player activates a mana ability of each land they control. Then put all mana from that player's mana pool into yours.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new PlayerTargetSpec()],
            [new DrainPowerEffect()],
            own.OracleText);
    }

    private static ICardAbility? WithCounterUnlessPay(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (CounterUnlessPayText().Match(programText.Trim()) is not { Success: true } match) return null;
        // An {X} in the sentence is the announced X of the cost; without {X} in the printed cost nothing announces it.
        if (match.Groups["n"].Value == "X" && own.PrintedManaCost?.Contains("{X}", StringComparison.Ordinal) != true) return null;
        IDynamicValue amount = match.Groups["n"].Value == "X" ? new AnnouncedXValue()
            : new StaticValue(int.Parse(match.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture));
        var effects = new List<IEffect>
        {
            new UnlessPaymentEffect(new UnlessPaymentCondition(PaymentPayer.TargetController, amount),
                new CounterTargetSpellEffect(0, retireImmediately: false, exileInstead: match.Groups["exile"].Success)),
        };
        if (match.Groups["s"].Success)
            effects.Add(new ScryChoiceEffect(int.Parse(match.Groups["s"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture)));
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new StackTargetSpec("target spell", (state, entry) => entry.Kind == StackItemKind.Spell)],
            effects,
            own.OracleText);
    }

    // "Until end of turn, target creature gets +2/+0 and gains \"When this creature dies,
    // return it to the battlefield tapped under its owner's control.\"" (Abnormal
    // Endurance, Supernatural Stamina): the fronted-duration pump plus the quoted
    // dies-return grant, marked on the target until end of turn.
    [System.Text.RegularExpressions.GeneratedRegex(@"\AUntil end of turn, target creature gets (?<p>[+-]\d{1,3})/(?<t>[+-]\d{1,3}) and gains ""When this creature dies, return it to the battlefield tapped under its owner's control\.""\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex DeathReturnPumpText();

    private static ICardAbility? WithDeathReturnPump(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!own.HasType(MagicCardTypes.Instant) || ProgramText(own) is not { } programText) return null;
        if (DeathReturnPumpText().Match(programText.Trim()) is not { Success: true } match) return null;
        var power = int.Parse(match.Groups["p"].Value, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture);
        var toughness = int.Parse(match.Groups["t"].Value, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture);
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [MagicTargets.Creature],
            [new ModifyStatsEffect(power, toughness, "until end of turn"), new MarkReturnToBattlefieldTappedOnDeathEffect()],
            own.OracleText);
    }

    // The untapped twin (Demonic Gifts), the tapped-plus-Treasure twin (Fake Your Own
    // Death) and the untapped-plus-suspect twin (Presumed Dead) of WithDeathReturnPump.
    [System.Text.RegularExpressions.GeneratedRegex(@"\AUntil end of turn, target creature gets (?<p>[+-]\d{1,3})/(?<t>[+-]\d{1,3}) and gains ""When this creature dies, return it to the battlefield under its owner's control\.""\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex DeathReturnUntappedText();

    [System.Text.RegularExpressions.GeneratedRegex(@"\AUntil end of turn, target creature gets (?<p>[+-]\d{1,3})/(?<t>[+-]\d{1,3}) and gains ""When this creature dies, return it to the battlefield tapped under its owner's control and you create a Treasure token\.""\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex DeathReturnTreasureText();

    [System.Text.RegularExpressions.GeneratedRegex(@"\AUntil end of turn, target creature gets (?<p>[+-]\d{1,3})/(?<t>[+-]\d{1,3}) and gains ""When this creature dies, return it to the battlefield under its owner's control and suspect it\.""\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex DeathReturnSuspectedText();

    private static ICardAbility? WithDeathReturnVariants(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!own.HasType(MagicCardTypes.Instant) || ProgramText(own) is not { } programText) return null;
        var trimmed = programText.Trim();
        EffectComponent? mark;
        System.Text.RegularExpressions.Match match;
        if (DeathReturnUntappedText().Match(trimmed) is { Success: true } untapped)
        {
            match = untapped;
            mark = new MarkReturnToBattlefieldOnDeathEffect();
        }
        else if (DeathReturnTreasureText().Match(trimmed) is { Success: true } treasure)
        {
            match = treasure;
            mark = new MarkReturnTappedTreasureOnDeathEffect();
        }
        else if (DeathReturnSuspectedText().Match(trimmed) is { Success: true } suspected)
        {
            match = suspected;
            mark = new MarkReturnSuspectedOnDeathEffect();
        }
        else return null;
        var power = int.Parse(match.Groups["p"].Value, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture);
        var toughness = int.Parse(match.Groups["t"].Value, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture);
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [MagicTargets.Creature],
            [new ModifyStatsEffect(power, toughness, "until end of turn"), mark],
            own.OracleText);
    }

    // "Return target creature card from your graveyard to the battlefield. Suspect it."
    // (It Doesn't Add Up): the returned creature comes back suspected.
    private static ICardAbility? WithReturnSuspected(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))
            || ProgramText(own)?.Trim() != "Return target creature card from your graveyard to the battlefield. Suspect it.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [MagicTargets.CreatureInGraveyard],
            [new ReturnGraveyardCreatureToBattlefieldEffect(), new SuspectTargetEffect()],
            own.OracleText);
    }

    // "Gain control of target creature. Untap that creature. It gains haste until end of turn.
    // Sacrifice it at the beginning of the next end step." (Slave of Bolas): the Threaten
    // program plus the delayed sacrifice stamp.
    private static ICardAbility? WithSlaveOfBolas(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))
            || ProgramText(own)?.Trim() != "Gain control of target creature. Untap that creature. It gains haste until end of turn. Sacrifice it at the beginning of the next end step.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [MagicTargets.Creature],
            [new GainControlUntilEndOfTurnEffect(), new ScheduleSacrificeAtEndStepEffect()],
            own.OracleText);
    }

    // "You gain life equal to the damage dealt to you this turn. Simulacrum deals damage to
    // target creature you control equal to the damage dealt to you this turn." (Simulacrum).
    private static ICardAbility? WithSimulacrum(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))
            || ProgramText(own)?.Trim() != "You gain life equal to the damage dealt to you this turn. Simulacrum deals damage to target creature you control equal to the damage dealt to you this turn.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [MagicTargets.CreatureYouControl],
            [new SimulacrumEffect()],
            own.OracleText);
    }

    // "Sulfurous Blast deals 2 damage to each creature and each player. If you cast this spell
    // during your main phase, Sulfurous Blast deals 3 damage to each creature and each player
    // instead." (the Conspiracy printing slips "instant" for "instead"): the copy clause is
    // read by the rules-module dispatcher (SulfurousCopyEffect).
    [System.Text.RegularExpressions.GeneratedRegex(@"\ASulfurous Blast deals 2 damage to each creature and each player\. If you cast this spell during your main phase, Sulfurous Blast deals 3 damage to each creature and each player (?:instead|instant)\.\z",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex SulfurousBlastText();

    private static ICardAbility? WithSulfurousBlast(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))
            || SulfurousBlastText().Match(ProgramText(own)?.Trim() ?? "") is not { Success: true }) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            Array.Empty<ITargetSpec>(),
            [new FixedDamageSweepInstruction(2, new VariableDamageSweepInstruction(VariableDamageCreatureFilter.All)),
                new SulfurousCopyEffect()],
            own.OracleText);
    }

    // "Shuffle your library. Then exile the top card of your library. Until end of turn, you
    // may play that card without paying its mana cost." (Mind's Desire; Storm is a separate
    // keyword line): shuffle, then the free impulse exile.
    private static ICardAbility? WithMindsDesire(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))
            || ProgramText(own)?.Trim() is not ("Shuffle your library. Then exile the top card of your library. Until end of turn, you may play that card without paying its mana cost."
                or "Shuffle your library. Then exile the top card of your library. Until end of turn, you may play that card without playing its mana cost."))
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            Array.Empty<ITargetSpec>(),
            [new ShuffleLibraryEffect(), new ImpulseExileEffect(1, lands: true, ImpulseDuration.ThisTurn, free: true)],
            own.OracleText);
    }

    // "Each player shuffles their hand and graveyard into their library. You exile the top ten
    // cards of your library. Then each player draws up to seven cards." (Diminishing Returns).
    private static ICardAbility? WithDiminishingReturns(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))
            || ProgramText(own)?.Trim() != "Each player shuffles their hand and graveyard into their library. You exile the top ten cards of your library. Then each player draws up to seven cards.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            Array.Empty<ITargetSpec>(),
            [new DiminishingReturnsEffect()],
            own.OracleText);
    }

    // "Return up to one target creature card from your graveyard to the battlefield if {B} was
    // spent to cast Torrent of Souls. Creatures target player controls get +2/+0 and gain haste
    // until end of turn if {R} was spent to cast Torrent of Souls." (Torrent of Souls; the
    // Modern Masters 2017 printing slips "gets +2/+/0".)
    private static ICardAbility? WithTorrentOfSouls(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))) return null;
        var text = ProgramText(own)?.Trim() ?? "";
        const string head = "Return up to one target creature card from your graveyard to the battlefield if {B} was spent to cast Torrent of Souls. ";
        if (!text.StartsWith(head, StringComparison.Ordinal)) return null;
        var tail = text[head.Length..];
        if (tail is not ("Creatures target player controls get +2/+0 and gain haste until end of turn if {R} was spent to cast Torrent of Souls."
            or "Creatures target player controls gets +2/+/0 and gain haste until end of turn if {R} was spent to cast Torrent of Souls."))
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new UpToTargetsSpec(MagicTargets.CreatureInGraveyard, 1, 0), new PlayerTargetSpec()],
            [
                new ConditionalClauseEffect((_, source) => SpentManaEntry.RecordedColors(source).Contains('B'),
                    [new ReturnGraveyardCreatureToBattlefieldEffect()]),
                new ConditionalClauseEffect((_, source) => SpentManaEntry.RecordedColors(source).Contains('R'),
                    [new TargetPlayerTeamPumpEffect(2, 0, [MagicKeywords.Haste])]),
            ],
            own.OracleText);
    }

    // "Choose target creature you control. Whenever that creature deals combat damage to a
    // player or planeswalker this turn, draw that many cards." (Hunter's Insight): the mark
    // is read by the combat-damage hooks (HuntersInsightCombatDraw).
    private static ICardAbility? WithHuntersInsight(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Choose target creature you control. Whenever that creature deals combat damage to a player or planeswalker this turn, draw that many cards.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [MagicTargets.CreatureYouControl],
            [new MarkCombatDamageDrawEffect()],
            own.OracleText);
    }

    // "Look at the top three cards of your library. Put one of them into your hand, put one
    // of them on the bottom of your library, and exile one. You may play the exiled card
    // this turn." (Expressive Iteration): the sequential three-way sort plus the
    // play-this-turn permission on the exiled card.
    private static ICardAbility? WithExpressiveIteration(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Look at the top three cards of your library. Put one of them into your hand, put one of them on the bottom of your library, and exile one of them. You may play the exiled card this turn.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new ExpressiveIterationEffect()],
            own.OracleText);
    }

    // "Destroy each nonland permanent with mana value X or less. Add {B} or {G} for each
    // permanent destroyed this way." (Culling Ritual): the sweep at X (the catalogue prints
    // the limit as a literal 2 on this row) plus the black/green split question.
    [System.Text.RegularExpressions.GeneratedRegex(@"\ADestroy each nonland permanent with mana value (?<n>X|\d+) or less\. Add \{B\} or \{G\} for each permanent destroyed this way\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex CullingRitualText();

    private static ICardAbility? WithCullingRitual(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (CullingRitualText().Match(programText.Trim()) is not { Success: true } match) return null;
        IDynamicValue limit = match.Groups["n"].Value == "X" ? new AnnouncedXValue()
            : new StaticValue(int.Parse(match.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture));
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new CullingRitualEffect(limit)],
            own.OracleText);
    }

    // "Destroy all creatures. They can't be regenerated. Threshold - If seven or more
    // cards are in your graveyard, instead destroy all creatures, then put two 1/1 white
    // Spirit creature tokens with flying onto the battlefield. Creatures destroyed this
    // way can't be regenerated." (Kirtar's Wrath): the no-regeneration sweep either way,
    // the Spirit tokens only past threshold.
    [System.Text.RegularExpressions.GeneratedRegex(@"\ADestroy all creatures\. They can't be regenerated\. Threshold - If seven or more cards are in your graveyard, instead destroy all creatures, then put two 1/1 white Spirit creature tokens with flying onto the battlefield\. Creatures destroyed this way can't be regenerated\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex KirtarsWrathText();

    private static ICardAbility? WithKirtarsWrath(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (!KirtarsWrathText().IsMatch(programText.Trim())) return null;
        var spirit = TokenDefinitionReader.Read("Create two 1/1 white Spirit creature tokens with flying.")
            ?? TokenDefinitionReader.Read("Create a 1/1 white Spirit creature token with flying.");
        if (spirit is null) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new SweepCreaturesEffect(BoardSweepMode.Destroy) { NoRegeneration = true },
                new ConditionalClauseEffect(
                    (state, source) => state.Zone(ZoneId.Of(ZoneKind.Graveyard, source.Owner)).Order.Count >= 7,
                    [new CreateTokenEffect(spirit.DefinitionId, new StaticValue(2))])],
            own.OracleText);
    }

    // "Choose up to one creature. Destroy the rest." (Duneblast): the spare-one sweep.
    private static ICardAbility? WithDuneblast(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Choose up to one creature. Destroy the rest.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new DuneblastEffect()],
            own.OracleText);
    }

    // "Choose a creature type. Return all creatures that aren't of the chosen type to
    // their owners' hands." (Raise the Palisade): the named type is chosen while the
    // spell resolves (ChooseTypeBounceEffect). The draw sibling reads through
    // TryReadCreatureCountDraw's ChooseCreatureTypeDrawEffect instead.
    private static ICardAbility? WithChooseTypeBounce(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Choose a creature type. Return all creatures that aren't of the chosen type to their owners' hands.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new ChooseTypeBounceEffect()],
            own.OracleText);
    }

    // "You and target opponent each flip a coin. Mana Clash deals 1 damage to each player
    // whose coin comes up tails. Repeat this process until both players' coins come up
    // heads on the same flip." (Mana Clash): the repeating coin process.
    [System.Text.RegularExpressions.GeneratedRegex(@"\AYou and target opponent each flip a coin\. (?<who>.+?) deals (?<n>\d+) damage to each player whose coin comes up tails\. Repeat this process until both players' coins come up heads on the same flip\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ManaClashText();

    private static ICardAbility? WithManaClash(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (ManaClashText().Match(programText.Trim()) is not { Success: true } match
            || match.Groups["who"].Value != own.Name) return null;
        var damage = int.Parse(match.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture);
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new PlayerTargetSpec(opponentsOnly: true)],
            [new ManaClashEffect(damage)],
            own.OracleText);
    }

    // "Any player may have Browbeat deal 3 damage to them. If no one does, target player
    // draws three cards." (Browbeat): the sequential any-player may-process.
    [System.Text.RegularExpressions.GeneratedRegex(@"\AAny player may have (?<who>.+?) deal (?<n>\d+) damage to them\. If no one does, target player draws three cards\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex BrowbeatText();

    private static ICardAbility? WithBrowbeat(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (BrowbeatText().Match(programText.Trim()) is not { Success: true } match
            || match.Groups["who"].Value != own.Name) return null;
        var damage = int.Parse(match.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture);
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new PlayerTargetSpec()],
            [new BrowbeatEffect(damage)],
            own.OracleText);
    }

    // "Chain Lightning deals 3 damage to any target. Then that player or that creature's
    // controller may pay {R}{R}. If the player does, they may copy this spell and may
    // choose new targets for the copy. This process may repeat as often as its
    // controller wishes." (Chain Lightning): damage, then the recursive may-pay process.
    [System.Text.RegularExpressions.GeneratedRegex(@"\A(?<who>.+?) deals (?<n>\d+) damage to any target\. Then that player or that creature's controller may pay \{R\}\{R\}\. If the player does, they may copy this spell and may choose a new target for that copy\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ChainLightningText();

    private static ICardAbility? WithChainLightning(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (ChainLightningText().Match(programText.Trim()) is not { Success: true } match
            || match.Groups["who"].Value != own.Name) return null;
        var damage = int.Parse(match.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture);
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new DamageTargetSpec(creaturesOnly: false)],
            [new DamageTargetEffect(damage), new ChainLightningContinueEffect()],
            own.OracleText);
    }

    // "Choose two target creature cards in your graveyard. Sacrifice a creature. If you do, return
    // the chosen cards to the battlefield tapped." (Victimize): the sacrifice is a resolution
    // choice (SacrificeOwnPermanentEffect), not an additional cost, and its follow-up returns the
    // chosen cards that are still in the graveyard, tapped.
    private static ICardAbility? WithVictimize(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!own.HasType(MagicCardTypes.Sorcery) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Choose two target creature cards in your graveyard. Sacrifice a creature. If you do, return the chosen cards to the battlefield tapped.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new GraveyardHandReturnTargets(CreaturesOnly: true, MinimumTargets: 2)],
            [new SacrificeOwnPermanentEffect("creature", false, 0, false,
                [new ReturnChosenGraveyardCreaturesTappedEffect()])],
            own.OracleText);
    }

    // "Reveal the top card of target opponent's library. If it's a land, you gain 1 life. Then
    // that player shuffles their library. Draw a card at the beginning of the next turn's upkeep."
    // (Prophecy): the reveal/conditional-life/shuffle is ProphecyRevealEffect, closing with the
    // delayed draw.
    private static ICardAbility? WithProphecy(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Reveal the top card of target opponent's library. If it's a land, you gain 1 life. Then that player shuffles their library. Draw a card at the beginning of the next turn's upkeep.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new PlayerTargetSpec(opponentsOnly: true)],
            [new ProphecyRevealEffect(), new DelayedDrawEffect()],
            own.OracleText);
    }

    // "Awaken N—{cost}" spells (Ruinous Path, Planar Outburst, ...): the base program read with the
    // awaken line taken off (Derived marks it as a rewritten printed program), closed by the awaken
    // rider over the appended land target. The alternative cost itself is SpellCostFor's (Awaken).
    private static ICardAbility? WithAwakenSpells(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))) return null;
        if (Awaken.Read(own) is not { } awaken) return null;
        var stripped = string.Join("$", own.OracleText.Split('$').Where(line => !Awaken.IsLine(line)));
        if (stripped.Trim() == own.OracleText.Trim()) return null;
        var baseDef = Derived(own, stripped);
        var baseAbility = ComposedAny(baseDef, cost) as ActivatedAbility;
        // Earthen Arms' base sentence has no reader of its own yet: read it here, exactly.
        if (baseAbility is null && ProgramText(baseDef)?.Trim() == "Put two +1/+1 counters on target permanent.")
            baseAbility = new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
                [new TargetSpec("target permanent", (state, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield })],
                [new AddCounterEffect(MagicCounters.PlusOnePlusOne, 2)], own.OracleText);
        if (baseAbility is null || baseAbility.IsManaAbility
            || baseAbility.Effects.Any(effect => effect is ResolutionChoiceEffect)) return null;
        var effects = baseAbility.Effects.Cast<EffectComponent>().Append(new AwakenLandEffect(awaken.Counters)).ToArray();
        return new ActivatedAbility(baseAbility.Id, baseAbility.Name, baseAbility.Costs, baseAbility.Targets, effects, own.OracleText);
    }

    // "Each player chooses a number of lands they control equal to the number of lands controlled
    // by the player who controls the fewest, then sacrifices the rest. Players discard cards and
    // sacrifice creatures the same way." (Balance).
    private static ICardAbility? WithBalance(CardDefinition own, MagicMana.ManaCost? cost)
    {
        // Printed-row gates: the Alpha printing keeps its own recipe dispatch (BalanceRecipe), and a
        // body-text reading must not turn the sentence into a registered ability for it.
        if (!own.HasType(MagicCardTypes.Sorcery) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)) return null;
        if (programText.Trim() != "Each player chooses a number of lands they control equal to the number of lands controlled by the player who controls the fewest, then sacrifices the rest. Players discard cards and sacrifice creatures the same way.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            Array.Empty<ITargetSpec>(),
            [new BalanceEffect()],
            own.OracleText);
    }

    // "... At the beginning of your next upkeep, pay {cost}. If you don't, you lose the game." (the
    // Pact cycle): the base program read with the pact sentence taken off, closed by the delayed
    // payment record (PactDelayedEffect). Intervention Pact's different sentence stays unread.
    [System.Text.RegularExpressions.GeneratedRegex(@"\A(?<base>.+)\. At the beginning of your next upkeep, pay (?<cost>(?:\{[^}]+\})+)\. If you don't, you lose the game\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex PactText();

    private static ICardAbility? WithPact(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (PactText().Match(programText.Trim()) is not { Success: true } match) return null;
        var generic = 0;
        var colors = new List<MagicColors>();
        foreach (System.Text.RegularExpressions.Match symbol in System.Text.RegularExpressions.Regex.Matches(match.Groups["cost"].Value, @"\{(\d{1,2}|[WUBRG])\}"))
        {
            var part = symbol.Groups[1].Value;
            if (char.IsDigit(part[0])) generic += int.Parse(part, System.Globalization.CultureInfo.InvariantCulture);
            else colors.Add(part[0] switch
            {
                'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black, 'R' => MagicColors.Red, _ => MagicColors.Green,
            });
        }
        var baseDef = Derived(own, match.Groups["base"].Value + ".");
        if (ComposedAny(baseDef, cost) is not ActivatedAbility baseAbility || baseAbility.IsManaAbility) return null;
        var effects = baseAbility.Effects.Cast<EffectComponent>()
            .Append(new PactDelayedEffect(new MagicMana.ManaCost(generic, colors))).ToArray();
        return new ActivatedAbility(baseAbility.Id, baseAbility.Name, baseAbility.Costs, baseAbility.Targets, effects, own.OracleText);
    }

    // "Counter target spell if its converted mana cost is X." after the Shoal pitch line (Disrupting
    // Shoal): the pitch cast announces X = the exiled card's mana value (AnnouncedXValue). Any spell
    // can be the target; whether its mana value is X is checked on resolution (CR 608.2c).
    private static ICardAbility? WithDisruptingShoal(CardDefinition own, MagicMana.ManaCost? cost)
    {
        // `own` already has the pitch line taken off (SpellFieldsOnly), so the name carries the check.
        if (own.Name != "Disrupting Shoal" || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Counter target spell if its converted mana cost is X.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            // Unlike Spell Blast ("target spell with mana value X"), the X is no targeting restriction.
            [new StackTargetSpec("target spell", (state, entry) => entry.Kind == StackItemKind.Spell)],
            [new CounterTargetSpellEffect(0) { OnlyIfManaValueIsX = true }],
            own.OracleText);
    }

    // "Counter target spell. Fateful hour — If you have 5 or less life, draw a card." (Spell Snuff).
    private static ICardAbility? WithSpellSnuff(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (own.Name != "Spell Snuff" || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Counter target spell. Fateful hour — If you have 5 or less life, draw a card.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new StackTargetSpec("target spell", (state, entry) => entry.Kind == StackItemKind.Spell)],
            [new CounterTargetSpellEffect(0),
                new ConditionalClauseEffect(
                    (state, source) => state.Player(source.Controller).Life <= 5,
                    [new DrawCardsEffect(1)])],
            own.OracleText);
    }

    // "As an additional cost to cast this spell, discard a card." in front of a spell program the
    // interpreter reads: the program with a DiscardCost paid at casting (CastDiscardCost).
    private static ICardAbility? WithDiscardCostSpells(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (CastDiscardCost.Read(own) is not { } read || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)) return null;
        if (Composed(Derived(own, read.Program), cost) is not ActivatedAbility { Effects.Count: > 0, Costs: [MagicManaCost mana] } program
            || program.Activation.Count != 0) return null;
        return new ActivatedAbility(program.Id, program.Name, [mana, new DiscardCost(read.Count)], program.Targets,
            program.Effects, own.OracleText);
    }

    // "Target land becomes the basic land type of your choice until end of turn." (Jinx with the
    // delayed draw, Shimmering Mirage with the immediate draw).
    private static ICardAbility? WithLandTypeChange(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        var delayedDraw = programText.Trim() switch
        {
            "Target land becomes the basic land type of your choice until end of turn. Draw a card at the beginning of the next turn's upkeep." => true,
            "Target land becomes the basic land type of your choice until end of turn. Draw a card." => false,
            _ => (bool?)null,
        };
        if (delayedDraw is not { } delayed) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new TargetSpec("target land", (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
                && MagicRules.HasCurrentType(state, id, MagicCardTypes.Land))],
            [new LandTypeChoiceEffect(delayed)],
            own.OracleText);
    }

    // "The next creature card you play this turn can be played as though it had flash. Draw a card."
    // (Scout's Warning; Quicken for sorceries): the one-shot flash permission plus the draw.
    private static ICardAbility? WithNextFlashSpells(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        var kind = programText.Trim() switch
        {
            "The next creature card you play this turn can be played as though it had flash. Draw a card." => "creature",
            "The next sorcery card you cast this turn can be cast as though it had flash. Draw a card." => "sorcery",
            _ => null,
        };
        if (kind is null) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            Array.Empty<ITargetSpec>(),
            [new NextFlashEffect(kind), new DrawCardsEffect(1)],
            own.OracleText);
    }

    // "Target creature gets +P/+T until end of turn. Another target creature gets +P/+T until end
    // of turn." (Consume Strength, Steal Strength, ...) and Armed's single-target pump-plus-grant.
    [System.Text.RegularExpressions.GeneratedRegex(@"\ATarget creature gets (?<p1>[+-]\d{1,3})/(?<t1>[+-]\d{1,3}) until end of turn\. Another target creature gets (?<p2>[+-]\d{1,3})/(?<t2>[+-]\d{1,3}) until end of turn\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex TwoPumpText();

    [System.Text.RegularExpressions.GeneratedRegex(@"\ATarget creature gets (?<p>[+-]\d{1,3})/(?<t>[+-]\d{1,3}) and gains (?<kw>[a-z ]+) until end of turn\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex PumpAndGainText();

    // The patterns above take at most three digits, so a printed amount never overflows (a huge invented amount stays unread).
    private static int PumpAmount(System.Text.RegularExpressions.Match match, string group) =>
        int.Parse(match.Groups[group].Value, System.Globalization.CultureInfo.InvariantCulture);

    private static ICardAbility? WithTwoTargetPump(CardDefinition own, MagicMana.ManaCost? cost)
    {
        // SpellRestrictionRecipe owns its exact pump printings (Vines of the Recluse).
        if (SpellRestrictionRecipe.Knows(own.Name)) return null;
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        var text = programText.Trim();
        if (TwoPumpText().Match(text) is { Success: true } two)
            return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
                [MagicTargets.Creature, MagicTargets.Creature],
                [new PumpTwoTargetsEffect(PumpAmount(two, "p1"), PumpAmount(two, "t1"), PumpAmount(two, "p2"), PumpAmount(two, "t2"))],
                own.OracleText);
        if (PumpAndGainText().Match(text) is { Success: true } gain
            && KeywordGrants.Parse(gain.Groups["kw"].Value) is { Count: > 0 } keywords)
            return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
                [MagicTargets.Creature],
                [new ModifyStatsEffect(PumpAmount(gain, "p"), PumpAmount(gain, "t"), "until end of turn"),
                    new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, [.. keywords])],
                own.OracleText);
        return null;
    }

    // "As an additional cost to cast Hatred, pay X life. Target creature gets +X/+0 until end of
    // turn.": the X-life announcement machinery is ToxicDeluge's; the pump reads it at resolution.
    private static ICardAbility? WithHatred(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!ToxicDeluge.IsAdditionalXLife(own) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != $"As an additional cost to cast {own.Name}, pay X life. Target creature gets +X/+0 until end of turn."
            && programText.Trim() != "As an additional cost to cast this spell, pay X life. Target creature gets +X/+0 until end of turn.") return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [MagicTargets.Creature],
            [new AnnouncedXPumpEffect(1, 0)],
            own.OracleText);
    }

    // "Target creature gets -X/-X until end of turn, where X is the sacrificed creature's power"
    // after a sacrifice additional cost (Call for Blood), and the revealed-card twin (Induce Despair).
    private static ICardAbility? WithSacrificedOrRevealedPump(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery))) return null;
        var fields = own.OracleText.Split('$').Select(field => field.Trim()).Where(field => field.Length > 0).ToArray();
        var mana = new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()));
        if (CastingSacrificeCost.Read(own) is { Requirement.Count: 1 } sacrifice
            && sacrifice.Program == "Target creature gets -X/-X until end of turn, where X is the sacrificed creature's power.")
            return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}", [mana, new SacrificeCost(1)],
                [MagicTargets.Creature], [new SacrificedPumpEffect(-1, -1, "power")], own.OracleText);
        // "Target creature gets -5/-5 until end of turn. Fodder Launch deals 5 damage to that creature's controller."
        if (CastingSacrificeCost.Read(own) is { Requirement.Count: 1 } fodderSacrifice
            && fodderSacrifice.Program == $"Target creature gets -5/-5 until end of turn. {own.Name} deals 5 damage to that creature's controller.")
            return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}", [mana, new SacrificeCost(1)],
                [MagicTargets.Creature],
                [new ModifyStatsEffect(-5, -5, "until end of turn"), new DamageTargetControllerEffect(5)],
                own.OracleText);
        // "You draw cards equal to the sacrificed creature's power, then you gain life equal to its toughness." (Momentous Fall)
        if (CastingSacrificeCost.Read(own) is { Requirement.Count: 1 } fallSacrifice
            && fallSacrifice.Program == "You draw cards equal to the sacrificed creature's power, then you gain life equal to its toughness.")
            return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}", [mana, new SacrificeCost(1)],
                [], [new SacrificedValueEffect("draw", "power"), new SacrificedValueEffect("gain", "toughness")], own.OracleText);
        // "You gain life equal to the sacrificed creature's toughness. Destroy target creature an opponent controls." (Severed Strands)
        if (CastingSacrificeCost.Read(own) is { Requirement.Count: 1 } strandsSacrifice
            && strandsSacrifice.Program == "You gain life equal to the sacrificed creature's toughness. Destroy target creature an opponent controls.")
            return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}", [mana, new SacrificeCost(1)],
                [new TargetSpec("target creature an opponent controls", (state, chooser, id) =>
                    state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card && card.Controller != chooser
                    && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature))],
                [new SacrificedValueEffect("gain", "toughness"), new DestroyEffect()], own.OracleText);
        // "Draw two cards. If the sacrificed creature was legendary, draw three cards instead." (Nasty End)
        if (CastingSacrificeCost.Read(own) is { Requirement.Count: 1 } nastySacrifice
            && nastySacrifice.Program == "Draw two cards. If the sacrificed creature was legendary, draw three cards instead.")
            return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}", [mana, new SacrificeCost(1)],
                [], [new SacrificedLegendaryDrawEffect()], own.OracleText);
        // The reveal line is taken off by SpellFieldsOnly before this arm, so the stripped form is the pump alone.
        if ((fields.Length == 1 && own.Name == "Induce Despair"
                && fields[0] == "Target creature gets -X/-X until end of turn, where X is the revealed card's converted mana cost.")
            || (fields.Length == 2 && RevealCastCost.IsLine(fields[0], own.Name)
                && fields[1] == "Target creature gets -X/-X until end of turn, where X is the revealed card's converted mana cost."))
            return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}", [mana],
                [MagicTargets.Creature], [new RevealedPumpEffect(-1, -1)], own.OracleText);
        return null;
    }

    // "Target creature gets -X/-X until end of turn. You gain X life." (Battle at the Bridge):
    // the announced mana X scales both halves; improvise part-payment is the ordinary path.
    private static ICardAbility? WithBattleAtTheBridge(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!BattleAtTheBridgeRecipe.Matches(own)) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [MagicTargets.Creature],
            [new AnnouncedXPumpEffect(-1, -1), new ChangeLifeEffect(new XValue())],
            own.OracleText);
    }

    // "Kicker—Sacrifice a creature. Target creature gets -2/-2 until end of turn. If this spell was
    // kicked, that creature gets -5/-5 until end of turn instead." (Vicious Offering and the Final
    // Flourish family, whose kicker sacrifices an artifact or creature for a larger instead amount).
    private static ICardAbility? WithViciousOffering(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!ViciousOffering.Of(own) || ProgramText(own) is not { } programText) return null;
        if (ViciousOffering.ReadPump(programText.Trim()) is not { } pump) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [MagicTargets.Creature],
            [new KickedInsteadPumpEffect(pump.PlainP, pump.PlainT, pump.KickedP, pump.KickedT)],
            own.OracleText);
    }

    // "You and permanents you control gain hexproof until end of turn. If the gift was promised,
    // permanents you control also gain indestructible until end of turn." (Dawn's Truce; the gift
    // line itself is stripped before the chain and runs through the magic.gift choice).
    private static ICardAbility? WithDawnsTruce(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "You and permanents you control gain hexproof until end of turn. If the gift was promised, permanents you control also gain indestructible until end of turn.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new GainPlayerHexproofUntilEndOfTurnEffect(),
             new GrantKeywordUntilEndOfTurnEffect(MagicKeywords.Hexproof),
             new ConditionalClauseEffect((state, source) => source.Tags.Contains(GiftCost.Tag),
                 [new GrantKeywordUntilEndOfTurnEffect(MagicKeywords.Indestructible)])],
            own.OracleText);
    }

    // "Destroy target artifact or enchantment. If the gift was promised, instead destroy two target
    // artifacts and/or enchantments." (Wear Down): the promised cast destroys two instead of one.
    private static ICardAbility? WithWearDown(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Destroy target artifact or enchantment. If the gift was promised, instead destroy two target artifacts and/or enchantments.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new UpToTargetsSpec(MagicTargets.ArtifactOrEnchantment, 2, 1) { GiftPromisedCount = 2, GiftPromisedExact = true }],
            [new EachTargetEffect(2, [new DestroyEffect()])],
            own.OracleText);
    }

    // "Return up to two target creature cards each with mana value 2 or less from your graveyard to
    // the battlefield. If the gift was promised, instead return up to three ..." (Dewdrop Cure).
    private static ICardAbility? WithDewdropCure(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Return up to two target creature cards each with mana value 2 or less from your graveyard to the battlefield. If the gift was promised, instead return up to three target creature cards each with mana value 2 or less from your graveyard to the battlefield.")
            return null;
        var single = new TargetSpec("target creature card with mana value 2 or less from your graveyard", (state, chooser, id) =>
            state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard } card && card.Owner == chooser && !card.IsToken
            && state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature)
            && MagicPermanentManaValue.OfDefinition(state.Cards.GetDefinition(id)) <= 2);
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new UpToTargetsSpec(single, 3, 0) { GiftPromisedCount = 3 }],
            [new EachTargetEffect(3, [new ReturnGraveyardCreatureToBattlefieldEffect()])],
            own.OracleText);
    }

    // "Return target permanent card from your graveyard to your hand. If the gift was promised,
    // instead return two target permanent cards from your graveyard to your hand." (Peerless Recycling).
    private static ICardAbility? WithPeerlessRecycling(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Return target permanent card from your graveyard to your hand. If the gift was promised, instead return two target permanent cards from your graveyard to your hand.")
            return null;
        var single = new TargetSpec("target permanent card from your graveyard", (state, chooser, id) =>
            state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard } card && card.Owner == chooser && !card.IsToken
            && MagicCardTypes.IsPermanent(state.Cards.GetDefinition(id).Types));
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new UpToTargetsSpec(single, 2, 1) { GiftPromisedCount = 2, GiftPromisedExact = true }],
            [new EachTargetEffect(2, [new ReturnToHandEffect { ToController = true }])],
            own.OracleText);
    }

    // "Counter target creature spell. If the gift was promised, instead counter target spell."
    // (Long River's Pull): the stack spec admits any spell; the creature-spell narrowing for the
    // unpromised cast lives in ValidatePlayCard's gift gate.
    private static ICardAbility? WithLongRiversPull(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Counter target creature spell. If the gift was promised, instead counter target spell.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new StackTargetSpec("target spell")],
            [new CounterTargetSpellEffect()],
            own.OracleText);
    }

    // "Return target creature card from your graveyard to the battlefield. Then if the gift was
    // promised and that creature isn't legendary, create a token that's a copy of that creature,
    // except it's 1/1." (Coiling Rebirth).
    private static ICardAbility? WithCoilingRebirth(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Return target creature card from your graveyard to the battlefield. Then if the gift was promised and that creature isn't legendary, create a token that's a copy of that creature, except it's 1/1.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [MagicTargets.CreatureInGraveyard],
            [new ReturnGraveyardCreatureToBattlefieldEffect(),
             new ConditionalClauseEffect((state, source) => source.Tags.Contains(GiftCost.Tag),
                 [new CreateOneOneCopyOfTargetEffect()])],
            own.OracleText);
    }

    // "Draw X cards, then discard a card." (Pull from Tomorrow): the announced X scales the draw
    // only (AnnouncedXValue); the discard is the ordinary resolution discard.
    private static ICardAbility? WithPullFromTomorrow(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != PullFromTomorrowRecipe.Text) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new DrawCardsEffect(new AnnouncedXValue()), new DiscardEffect(1)],
            own.OracleText);
    }

    // "Until end of turn, creatures you control gain trample and get +X/+X, where X is the
    // greatest power among creatures you control." (Overwhelming Stampede): the pump reads X
    // before it lands (ByValue evaluates first), then the keyword grant.
    private static ICardAbility? WithOverwhelmingStampede(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Until end of turn, creatures you control gain trample and get +X/+X, where X is the greatest power among creatures you control.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new ModifyControlledCreatureStatsByValueEffect(new GreatestPowerAmongControlledCreatures()),
             new ModifyControlledCreatureStatsEffect(0, 0, ControlledCreatureStatFilter.All, MagicKeywords.Trample)],
            own.OracleText);
    }

    // "Target player discards X cards at random." (Mind Twist, Mind Shatter): the announced X
    // is the discard count (AnnouncedXValue over DiscardAtRandomEffect).
    private static ICardAbility? WithMindTwist(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != MindTwistRecipe.Text) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new PlayerTargetSpec()],
            [new DiscardAtRandomEffect(new AnnouncedXValue(), "target player")],
            own.OracleText);
    }

    // "Choose two target creatures controlled by different players. Return those creatures to
    // their owners' hands." (Run Away Together): the grouped double spec; the different-players
    // narrowing lives in ValidatePlayCard's gate (the spec cannot see the other slot).
    private static ICardAbility? WithRunAwayTogether(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Choose two target creatures controlled by different players. Return those creatures to their owners' hands.")
            return null;
        var slot = MultiTargetGroup.Group(MagicTargets.Creature);
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            Enumerable.Repeat<ITargetSpec>(slot, 2).ToArray(),
            [new EachTargetEffect(2, [new ReturnToHandEffect()])],
            own.OracleText);
    }

    // "Create X 1/1 white Soldier creature tokens. If X is 5 or more, destroy all other
    // creatures." (Martial Coup, both printed first sentences).
    private static ICardAbility? WithMartialCoup(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() is not (MartialCoupRecipe.CreateText or MartialCoupRecipe.PutText)) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new MartialCoupEffect()],
            own.OracleText);
    }

    // "Return a creature you control to its owner's hand, then destroy all creatures."
    // (Time Wipe): the return resolves first, so the sweep never sees the returned creature.
    private static ICardAbility? WithTimeWipe(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Return a creature you control to its owner's hand, then destroy all creatures.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [MagicTargets.CreatureYouControl],
            [new ReturnToHandEffect(), new SweepCreaturesEffect(BoardSweepMode.Destroy)],
            own.OracleText);
    }

    // "Choose a creature type. Destroy all creatures that aren't of the chosen type."
    // (Kindred Dominance; older printings: "that are not the chosen type").
    private static ICardAbility? WithKindredDominance(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() is not ("Choose a creature type. Destroy all creatures that aren't of the chosen type."
            or "Choose a creature type. Destroy all creatures that are not the chosen type."))
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new KindredDominanceEffect()],
            own.OracleText);
    }

    // "Take an extra turn after this one. At the beginning of that turn's end step, you lose
    // the game." (Final Fortune, Last Chance).
    private static ICardAbility? WithFinalFortune(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Take an extra turn after this one. At the beginning of that turn's end step, you lose the game.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new SelfExtraTurnRecipe.ExtraTurnInstruction(), new FinalFortuneDelayedEffect()],
            own.OracleText);
    }

    // "Return target creature you control and target creature you don't control to their
    // owners' hands." (Peel from Reality): the two specs carry the control split themselves.
    private static ICardAbility? WithPeelFromReality(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Return target creature you control and target creature you don't control to their owners' hands.")
            return null;
        var other = new TargetSpec("target creature you don't control", (state, chooser, id) =>
            state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card && card.Controller != chooser
            && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature));
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [MagicTargets.CreatureYouControl, other],
            [new EachTargetEffect(2, [new ReturnToHandEffect()])],
            own.OracleText);
    }

    // "Add {R} for each tapped land your opponents control." (Mana Geyser).
    private static ICardAbility? WithManaGeyser(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Add {R} for each tapped land your opponents control.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new ScaledManaEffect(MagicColors.Red, new TappedLandsOpponentsControl())],
            own.OracleText);
    }

    // "Destroy all artifacts, creatures, and enchantments." (Akroma's Vengeance; its Cycling
    // line is ProgramText-stripped and read by the cycling reader as usual).
    private static ICardAbility? WithAkromasVengeance(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Destroy all artifacts, creatures, and enchantments.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new FilteredPermanentSweepEffect(PermanentSweepRestriction.ArtifactOrCreatureOrEnchantment)],
            own.OracleText);
    }

    // "Target player draws X cards and loses X life." (Damnable Pact).
    private static ICardAbility? WithDamnablePact(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != DamnablePactRecipe.Text) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new PlayerTargetSpec()],
            [new DrawTargetPlayerEffect(new AnnouncedXValue()), new LoseLifeTargetPlayerEffect(new AnnouncedXValue())],
            own.OracleText);
    }

    // "Return target nonland permanent and all other permanents with the same name as that
    // permanent to their owners' hands." (Echoing Truth).
    private static ICardAbility? WithEchoingTruth(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Return target nonland permanent and all other permanents with the same name as that permanent to their owners' hands.")
            return null;
        var nonland = new TargetSpec("target nonland permanent", (state, id) =>
            state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } && !MagicRules.HasCurrentType(state, id, MagicCardTypes.Land));
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [nonland],
            [new ReturnSameNameEffect()],
            own.OracleText);
    }

    // "Exile target creature and all other creatures with the same name as that creature."
    // (Sever the Bloodline; its Flashback line is ProgramText-stripped and read by the
    // flashback reader as usual).
    private static ICardAbility? WithSeverTheBloodline(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Exile target creature and all other creatures with the same name as that creature.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [MagicTargets.Creature],
            [new ExileSameNameEffect()],
            own.OracleText);
    }

    // "Return up to two target creature cards from your graveyard to your hand, then discard a
    // card." (Macabre Waltz).
    private static ICardAbility? WithMacabreWaltz(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Return up to two target creature cards from your graveyard to your hand, then discard a card.")
            return null;
        var single = new TargetSpec("target creature card from your graveyard", (state, chooser, id) =>
            state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard } card && card.Owner == chooser && !card.IsToken
            && MagicCardTypes.IsPermanent(state.Cards.GetDefinition(id).Types)
            && state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature));
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new UpToTargetsSpec(single, 2, 0)],
            [new EachTargetEffect(2, [new ReturnToHandEffect { ToController = true }]), new DiscardEffect(1)],
            own.OracleText);
    }

    // "Prophetic Bolt deals 4 damage to any target. Look at the top four cards of your library.
    // Put one of those cards into your hand and the rest on the bottom of your library in any
    // order." (Prophetic Bolt).
    private static ICardAbility? WithPropheticBolt(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Prophetic Bolt deals 4 damage to any target. Look at the top four cards of your library. Put one of those cards into your hand and the rest on the bottom of your library in any order.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new DamageTargetSpec()],
            [new DamageTargetEffect(4), new TopCardsPickEffect(4, null, optional: false, randomRest: false)],
            own.OracleText);
    }

    // "Target opponent sacrifices a creature, discards three cards, then loses 5 life. You
    // return a creature card from your graveyard to your hand, draw three cards, then gain 5
    // life." (Cruel Ultimatum): the sacrifice and discard questions suspend/resume through the
    // standard mid-program discard continuation; the returned card is the cast's card target.
    private static ICardAbility? WithCruelUltimatum(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Target opponent sacrifices a creature, discards three cards, then loses 5 life. You return a creature card from your graveyard to your hand, draw three cards, then gain 5 life.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new PlayerTargetSpec(opponentsOnly: true), MagicTargets.CreatureInGraveyard],
            [new TargetPlayerSacrificeEffect(), new DiscardEffect(3, "target player"), new LoseLifeTargetPlayerEffect(5),
             new ReturnToHandEffect { ToController = true }, new DrawCardsEffect(3), new ChangeLifeEffect(5)],
            own.OracleText);
    }

    // "Each player puts a vow counter on a creature they control and sacrifices the rest.
    // Each of those creatures can't attack you or planeswalkers you control for as long as it
    // has a vow counter on it." (Promise of Loyalty).
    private static ICardAbility? WithPromiseOfLoyalty(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Each player puts a vow counter on a creature they control and sacrifices the rest. Each of those creatures can't attack you or planeswalkers you control for as long as it has a vow counter on it.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new PromiseOfLoyaltyEffect()],
            own.OracleText);
    }

    // "For each player, you choose from among the permanents that player controls an
    // artifact, a creature, an enchantment, and a planeswalker. Then each player sacrifices
    // all other nonland permanents they control." (Tragic Arrogance).
    private static ICardAbility? WithTragicArrogance(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "For each player, you choose from among the permanents that player controls an artifact, a creature, an enchantment, and a planeswalker. Then each player sacrifices all other nonland permanents they control.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new TragicArroganceEffect()],
            own.OracleText);
    }

    // "Each opponent loses X life. You gain life equal to the life lost this way."
    // (Exsanguinate).
    private static ICardAbility? WithExsanguinate(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != ExsanguinateRecipe.Text) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new DrainEachEffect(new AnnouncedXValue(), opponentsOnly: true)],
            own.OracleText);
    }

    // "Each opponent loses two times X life. You gain life equal to the life lost this
    // way." (Debt to the Deathless): DrainEachEffect over twice the announced X.
    private static ICardAbility? WithDebtToTheDeathless(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != DebtToTheDeathlessRecipe.Text) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new DrainEachEffect(new ScaledValue(new AnnouncedXValue(), 2), opponentsOnly: true)],
            own.OracleText);
    }

    // "Repeat the following process X times. Each opponent loses 3 life unless they
    // sacrifice a nonland permanent or discards a card." (Torment of Hailfire).
    private static ICardAbility? WithTormentOfHailfire(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (TormentOfHailfireRecipe.Printed(programText.Trim()) is not { }) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new TormentOfHailfireEffect()],
            own.OracleText);
    }

    // "Search your library and graveyard for five cards and exile the rest. Put the chosen
    // cards on top of your library in any order. You lose half your life, rounded up."
    // (Doomsday).
    private static ICardAbility? WithDoomsday(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != DoomsdayRecipe.Text) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new DoomsdayEffect()],
            own.OracleText);
    }

    // "Creatures and lands target opponent controls don't untap during their next untap
    // step." (Exhaustion).
    private static ICardAbility? WithExhaustion(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Creatures and lands target opponent controls don't untap during their next untap step.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new PlayerTargetSpec(opponentsOnly: true)],
            [new ExhaustionEffect()],
            own.OracleText);
    }

    // "Create X 2/2 white Cat creature tokens. Shuffle White Sun's Zenith into its owner's
    // library." (White Sun's Zenith; older printings spell the first sentence with "Put ...
    // onto the battlefield").
    private static ICardAbility? WithWhiteSunsZenith(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() is not (WhiteSunsZenithRecipe.CreateText or WhiteSunsZenithRecipe.PutText)) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new CreateTokenEffect(WhiteSunsZenithRecipe.CatToken.DefinitionId, new AnnouncedXValue()),
             new ShuffleSelfIntoOwnersLibraryEffect()],
            own.OracleText);
    }

    // "Exile any number of target creatures you control. Return those cards to the
    // battlefield under their owner's control at the beginning of the next end step."
    // (Eerie Interlude).
    private static ICardAbility? WithEerieInterlude(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Exile any number of target creatures you control. Return those cards to the battlefield under their owner's control at the beginning of the next end step.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new UpToTargetsSpec(MagicTargets.CreatureYouControl, int.MaxValue, 0)],
            [new EachTargetEffect(int.MaxValue, [new FlickerEffect(yourControl: false, delayed: true)])],
            own.OracleText);
    }

    // "Draw a card. Until end of turn, target creature gains trample and gets +1/+0 for each
    // card you've drawn this turn." (Fists of Flame).
    private static ICardAbility? WithFistsOfFlame(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Draw a card. Until end of turn, target creature gains trample and gets +1/+0 for each card you've drawn this turn.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [MagicTargets.Creature],
            [new DrawCardsEffect(1), new DrawnCountPumpEffect()],
            own.OracleText);
    }

    // "This spell costs {1} less to cast for each card you've drawn this turn." (stripped by
    // SpellFieldsOnly) "The owner of target nonland permanent puts it into their library
    // second from the top or on the bottom." (Deem Inferior).
    private static ICardAbility? WithDeemInferior(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "The owner of target nonland permanent puts it into their library second from the top or on the bottom.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new TargetSpec("target nonland permanent", (state, _, id) =>
                state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
                && MagicCardTypes.IsPermanent(MagicRules.CurrentTypeSymbols(state, id))
                && !MagicRules.HasCurrentType(state, id, MagicCardTypes.Land))],
            [new DeemInferiorEffect()],
            own.OracleText);
    }

    // "Target player draws two cards, then Cerebral Vortex deals damage to that player equal
    // to the number of cards they have drawn this turn." (Cerebral Vortex).
    private static ICardAbility? WithCerebralVortex(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Target player draws two cards, then Cerebral Vortex deals damage to that player equal to the number of cards they have drawn this turn.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new PlayerTargetSpec()],
            [new DrawTargetPlayerEffect(2), new DamageByDrawnCountEffect()],
            own.OracleText);
    }

    // "Create a 0/0 green and blue Fractal creature token and put X +1/+1 counters on it,
    // where X is the number of cards you've drawn this turn." (Fractal Anomaly).
    private static ICardAbility? WithFractalAnomaly(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != FractalAnomalyRecipe.Text) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new CreateTokenEffect(FractalAnomalyRecipe.FractalToken.DefinitionId, new StaticValue(1),
                tapped: false, MagicCounters.PlusOnePlusOne, new CardsDrawnThisTurnValue())],
            own.OracleText);
    }

    // "Create X 4/4 white Angel creature tokens with flying." (Decree of Justice, older
    // printings "Put X ... onto the battlefield."; the cycling line and its pay-{X} trigger
    // are stripped by SpellFieldsOnly and read by their own machinery).
    private static ICardAbility? WithDecreeOfJustice(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText) return null;
        if (programText.Trim() is not (DecreeOfJusticeRecipe.CreateText or DecreeOfJusticeRecipe.PutText)) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new CreateTokenEffect(DecreeOfJusticeRecipe.AngelToken.DefinitionId, new AnnouncedXValue())],
            own.OracleText);
    }

    // "Destroy all creatures. If the gift was promised, return a creature card put into your
    // graveyard this way to the battlefield under your control." (Starfall Invocation).
    private static ICardAbility? WithStarfallInvocation(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (ProgramText(own) is not { } programText) return null;
        if (programText.Trim() != "Destroy all creatures. If the gift was promised, return a creature card put into your graveyard this way to the battlefield under your control.")
            return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [new SweepCreaturesEffect(BoardSweepMode.Destroy), new ReturnOneSweptCreatureEffect()],
            own.OracleText);
    }

    // "<Name> deals damage equal to the exiled card's power to target creature." (Corpse Lunge) and its
    // sweep sibling (Corpse Explosion): the exile additional cost line is stripped before the chain
    // (SpellFieldsOnly) and runs through the magic.exile-cost choice; the damage is the exiled card's
    // captured power.
    private static ICardAbility? WithExiledPowerDamage(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (ProgramText(own) is not { } programText) return null;
        var text = programText.Trim();
        var mana = new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()));
        if (text == $"{own.Name} deals damage equal to the exiled card's power to target creature.")
            return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}", [mana],
                [MagicTargets.Creature], [new DamageTargetEffect(new ExiledPowerAmount())], own.OracleText);
        if (text == $"{own.Name} deals damage equal to the exiled card's power to each creature and each planeswalker.")
            return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}", [mana],
                [], [new DamageEachCreatureAndPlaneswalkerEffect(new ExiledPowerAmount())], own.OracleText);
        return null;
    }

    /// <summary>"Destroy all creatures. They can't be regenerated. Draw a card for each creature destroyed this way." (Decree of Pain).</summary>
    private static ICardAbility? WithDecreeOfPain(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)) return null;
        if (programText.Trim() is not ("Destroy all creatures. They can't be regenerated. Draw a card for each creature destroyed this way."
            or "Destroy all creatures. Draw a card for each creature destroyed this way.")) return null;
        var noRegen = programText.Contains("can't be regenerated", StringComparison.Ordinal);
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            Array.Empty<ITargetSpec>(),
            [new SweepCreaturesEffect(BoardSweepMode.Destroy) { NoRegeneration = noRegen }, new DrawCardsEffect(new DestroyedThisWayValue())],
            own.OracleText);
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\AExile target (?<kind>.+)\. If you cast this spell during your main phase, you may exile up to one other target (?<kind2>.+)\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ReturnToDustText();

    /// <summary>"Exile target artifact or enchantment. If you cast this spell during your main phase, you may exile up to one other target artifact or enchantment." (Return to Dust).</summary>
    private static ICardAbility? WithReturnToDust(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)) return null;
        if (ReturnToDustText().Match(programText.Trim()) is not { Success: true } match
            || match.Groups["kind"].Value != match.Groups["kind2"].Value
            || PermanentSubject.Read(match.Groups["kind"].Value) is null) return null;
        var permanent = new EntryPermanentTargetSpec(match.Groups["kind"].Value);
        var slot = new TargetSpec(permanent.Describe(), (state, chooser, id) => permanent.IsLegalTarget(state, id, chooser));
        var spec = new UpToTargetsSpec(slot, 2, 1)
        {
            AdditionalChoicesAllowed = (state, chooser) =>
                state.Phase is nameof(MagicPhase.PrecombatMain) or nameof(MagicPhase.PostcombatMain) && state.IsActivePlayer(chooser),
        };
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [spec], [new EachTargetEffect(2, [new ExileEffect()])], own.OracleText);
    }

    /// <summary>"Move any number of +1/+1 counters from target creature onto another target creature with the same controller." (Bioshift).</summary>
    private static ICardAbility? WithMoveCountersBetweenTargets(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)) return null;
        if (programText.Trim() != "Move any number of +1/+1 counters from target creature onto another target creature with the same controller.")
            return null;
        // The second target is another creature controlled by the first target's controller (checked in ValidateTargets).
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new EntryPermanentTargetSpec("creature"), new EntryPermanentTargetSpec("creature").AsAnother().AsSameController()],
            [new MoveCountersToTargetEffect(fromFirstTarget: true)], own.OracleText);
    }

    /// <summary>"Draw a card for each creature you control with a +1/+1 counter on it. Those creatures gain indestructible until end of turn." (Inspiring Call).</summary>
    private static ICardAbility? WithInspiringCall(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)) return null;
        if (!InspiringCallSpell().IsMatch(ExactActivationBody.WithoutReminder(programText.Trim()))) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            Array.Empty<ITargetSpec>(), [new InspiringCallEffect()], own.OracleText);
    }

    /// <summary>
    /// A printed instant or sorcery whose every sentence the strict clause reader reads ("Destroy all tapped creatures.",
    /// "Creatures your opponents control get -1/-1 until end of turn. Draw a card."): an untargeted program.
    /// </summary>
    private static ICardAbility? WithUntargetedClauses(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)) return null;
        // "They can't be regenerated." belongs to the destruction before it.
        var sentences = System.Text.RegularExpressions.Regex.Split(
            programText.Replace(". They can't be regenerated.", "\u0001", StringComparison.Ordinal), @"(?<=\.)\s+(?=[A-Za-z])")
            .Select(sentence => sentence.Replace("\u0001", ". They can't be regenerated.", StringComparison.Ordinal)).ToArray();
        if (sentences.Length is 0 or > 3) return null;
        // "If {W} was spent to cast ~, ...": the mana spent on the spell is not a condition the clause reader models.
        if (sentences.Any(sentence => sentence.Contains(" was spent to cast ", StringComparison.Ordinal))) return null;
        var effects = new List<IEffect>();
        foreach (var sentence in sentences)
        {
            if (sentence.Length < 2) return null;
            if (ExactTriggerBody.Read(AsClause(sentence, own.Name), own.Name) is not { Count: > 0 } raw) return null;
            static bool Refused(IEnumerable<IEffect> effects, bool questions) => effects.Any(effect => effect is OptionalTriggerEffect
                or OptionalPaymentEffect or IEventPlayerEffect or GainEventAmountLifeEffect or DrawEventAmountEffect or SourceEventAmountCountersEffect
                or EntryScryEffect
                || effect is ResolutionChoiceEffect and not (PopulateEffect or AmassEffect or ManifestDreadEffect or ManifestMayEffect or ManifestFromHandEffect or DiscardUnlessKindEffect)
                    && !(questions && effect is BolsterEffect or ScryChoiceEffect or SurveilChoiceEffect));
            // The sentence as the trigger reader gives it, else with its questions in their spell form (AsSpellQuestions).
            var read = !Refused(raw, questions: false) ? raw
                : AsSpellQuestions(raw) is { } asked && !Refused(asked, questions: true) ? asked : null;
            if (read is null) return null;
            effects.AddRange(read);
        }
        // "Scry 2, then draw two cards. You get {E}{E}.": the later sentences are the follow-up of the trailing scry
        // question (ScryChoiceEffect.Then), not instructions after a resolution question.
        for (var i = 0; i < effects.Count - 1; i++)
        {
            if (effects[i] is not ScryChoiceEffect scry
                || !effects.Skip(i + 1).All(effect => !ExactTriggerBody.IsQuestion(effect))) continue;
            var following = effects.GetRange(i + 1, effects.Count - i - 1);
            var then = scry.Then.Concat(following).ToArray();
            effects.RemoveRange(i, effects.Count - i);
            effects.Add(new ScryChoiceEffect(scry.Count, then));
            break;
        }
        // Populate and amass ask on resolution; only as the program's last instruction (ResolutionChoice.Trailing).
        if (effects.Take(effects.Count - 1).Any(effect => effect is ResolutionChoiceEffect)) return null;
        // Instructions about the permanent that carries the text ("put a +1/+1 counter on ~") have no spell meaning.
        if (effects.Any(effect => effect is PlusOneCounterOnSourceEffect or SacrificeSourceEffect or ReturnSourceToHandEffect
                or UntapSourceEffect or NamedCounterOnSourceEffect or GrantSourceKeywordEffect or SourceToLibraryTopEffect
                or CountedSelfPumpEffect or SwitchSourcePowerToughnessEffect or RemoveSourceFromCombatEffect)) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            Array.Empty<ITargetSpec>(), effects, own.OracleText);
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\A(?:Target (?<a>[a-z ,'-]+?) gets (?<p>[+-]\d+)/(?<t>[+-]\d+) until end of turn\. It|Put a \+1/\+1 counter on target (?<a3>[a-z ,'-]+?)\. Then that creature|Target (?<a2>[a-z ,'-]+?)) (?<verb>fights|deals damage equal to its power to) target (?<b>[a-z ,'-]+?)\.(?: \(Each deals damage equal to its power to the other\.\))?\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex FightOrBite();

    /// <summary>
    /// "Target creature you control fights target creature you don't control." and the one-sided "... deals damage equal to
    /// its power to target creature ..." (CR 701.14), optionally after "Target creature you control gets +N/+N until end of
    /// turn. It ...": two creature targets chosen on cast, the powers read on resolution.
    /// </summary>
    private static ICardAbility? WithFightOrBite(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)) return null;
        if (FightOrBite().Match(programText) is not { Success: true } match) return null;
        var first = match.Groups["a"].Success ? match.Groups["a"].Value : match.Groups["a3"].Success ? match.Groups["a3"].Value : match.Groups["a2"].Value;
        var second = match.Groups["b"].Value;
        if (!PermanentSubject.IsCreatureSubject(first) || !PermanentSubject.IsCreatureSubject(second)) return null;
        var effects = new List<IEffect>();
        if (match.Groups["p"].Success)
            effects.Add(new ModifyStatsEffect(int.Parse(match.Groups["p"].Value, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture),
                int.Parse(match.Groups["t"].Value, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture), "until end of turn"));
        if (match.Groups["a3"].Success) effects.Add(new AddCounterEffect(MagicCounters.PlusOnePlusOne));
        effects.Add(match.Groups["verb"].Value == "fights" ? new CreatureFightEffect() : new CreatureBiteEffect());
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new EntryPermanentTargetSpec(first), new EntryPermanentTargetSpec(second)], effects, own.OracleText);
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\AGain control of target (?<subject>[a-z ,'-]+?) until end of turn\. Untap (?:that creature|it)\. It gains haste until end of turn\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ThreatenSentences();

    [System.Text.RegularExpressions.GeneratedRegex(@"\A(?:(?<untap>untap)|(?<tap>tap)|(?<regen>regenerate)|put a \+1/\+1 counter on) (?:it|that creature)\z|\A(?:it|that creature) (?:gains (?<kw>[a-z ,]+?) until end of turn|gets (?<p>[+-]\d+)/(?<t>[+-]\d+) until end of turn|(?<noblock>can't block this turn))\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ThatTarget();

    // "Then that player discards two cards unless they discard a land card." (Compulsive Research).
    [System.Text.RegularExpressions.GeneratedRegex(@"\Athen that player discards? (?<n>a|an|one|two|three|\d+) cards? unless they discard (?<kind>an? .+?)(?: card)?\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant | System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex ThatPlayerDiscardUnless();

    /// <summary>
    /// A printed instant or sorcery of several sentences: one single-target instruction (or the whole Threaten sequence), then
    /// sentences about that same target ("Untap it.", "It gains haste until end of turn.", "Put a +1/+1 counter on it.") and
    /// untargeted closing clauses the strict clause reader reads ("Draw a card.", "You gain 2 life.").
    /// </summary>
    /// <summary>The bounded search a printed instant or sorcery is as a whole ("Search your library for a Goblin card, reveal it, put it
    /// into your hand, then shuffle."), or null.</summary>
    internal static EntryLibrarySearchEffect? LibrarySearchOf(CardDefinition definition)
    {
        var own = SpellFieldsOnly(definition);
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { Length: > 2 } text
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own) || !text.EndsWith('.')) return null;
        var lower = char.ToLowerInvariant(text[0]) + text[1..^1];
        return NamedLibrarySearch.Read(lower + ".", own.Name, forSpell: true)
            ?? LibrarySearchClause.Read(lower, forSpell: true);
    }

    private static ICardAbility? WithLibrarySearch(CardDefinition own, MagicMana.ManaCost? cost) =>
        LibrarySearchOf(own) is { } search
            ? new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
                Array.Empty<ITargetSpec>(), [search], own.OracleText)
            : null;

    private static ICardAbility? WithTargetedProgram(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)) return null;
        var sentences = System.Text.RegularExpressions.Regex.Split(programText, @"(?<=\.)\s+(?=[A-Z])").ToList();
        if (sentences.Count < 2 || sentences.Count > 5) return null;
        ITargetSpec spec;
        var effects = new List<IEffect>();
        var used = 1;
        if (sentences.Count >= 3 && ThreatenSentences().Match(string.Join(" ", sentences.Take(3))) is { Success: true } threaten
            && PermanentSubject.IsCreatureSubject(threaten.Groups["subject"].Value))
        {
            spec = new EntryPermanentTargetSpec(threaten.Groups["subject"].Value);
            effects.Add(new GainControlUntilEndOfTurnEffect());
            used = 3;
        }
        // "Choose a creature you control. It gains indestructible until end of turn." (Final Showdown's mode):
        // the opening sentence names the one target; the following sentences act on it.
        else if (ChooseSubjectSentence().Match(sentences[0]) is { Success: true } choose
                 && PermanentSubject.Read(choose.Groups["subject"].Value) is not null)
        {
            spec = new EntryPermanentTargetSpec(choose.Groups["subject"].Value);
        }
        else if (TargetedTriggerBody.Read(AsClause(sentences[0], own.Name), own.Name, allowSpellBody: false) is { Effects.Count: > 0 } first
                 && first.Effects.All(effect => effect is not (OptionalTriggerEffect or OptionalPaymentEffect or TargetedBody)))
        {
            spec = first.Spec;
            effects.AddRange(first.Effects);
        }
        else return null;
        if (used == sentences.Count) return used > 1 ? Program() : null;
        foreach (var sentence in sentences.Skip(used))
        {
            var clause = AsClause(sentence, own.Name).TrimEnd('.');
            if (ThatTarget().Match(clause) is { Success: true } that)
            {
                if (that.Groups["untap"].Success) effects.Add(new UntapTargetEffect());
                else if (that.Groups["tap"].Success) effects.Add(new TapTargetEffect());
                else if (that.Groups["regen"].Success) effects.Add(new RegenerateTargetEffect());
                else if (that.Groups["noblock"].Success) effects.Add(new CannotBlockUntilEndOfTurnEffect());
                else if (that.Groups["kw"].Success)
                {
                    if (SubjectGroup.Keywords(that.Groups["kw"].Value) is not { } keywords) return null;
                    effects.AddRange(keywords.Select(keyword => new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, keyword)));
                }
                else if (that.Groups["p"].Success)
                    effects.Add(new ModifyStatsEffect(int.Parse(that.Groups["p"].Value, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture),
                        int.Parse(that.Groups["t"].Value, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture), "until end of turn"));
                else effects.Add(new AddCounterEffect(MagicCounters.PlusOnePlusOne));
                continue;
            }
            // "Then that player discards two cards unless they discard a land card." (Compulsive Research).
            if (ThatPlayerDiscardUnless().Match(clause) is { Success: true } unless
                && (unless.Groups["n"].Value is "a" or "an" or "one" ? 1 : int.TryParse(unless.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var unlessCount) ? unlessCount : 0) is > 0 and var discardCount
                && DiscardUnlessKindEffect.MatcherOf(unless.Groups["kind"].Value + " card") is not null)
            {
                effects.Add(new TargetPlayerDiscardUnlessKindEffect(discardCount, unless.Groups["kind"].Value + " card"));
                continue;
            }
            // Any other sentence about the one target ("It gets +2/+0 and gains haste until end of turn."): the same targeted clause.
            if (TargetedTriggerBody.SameTargetTail(sentence.Trim().TrimEnd('.'), spec, own.Name) is { Count: > 0 } same)
            {
                effects.AddRange(same);
                continue;
            }
            // "Its controller manifests dread / the top card of their library.": that player (the target's controller) manifests.
            var itsManifestText = ExactActivationBody.WithoutReminder(clause);
            if (ItsControllerManifests().Match(itsManifestText) is { Success: true } itsManifest)
            {
                effects.Add(itsManifest.Groups["dread"].Success
                    ? new ManifestDreadEffect(ManifestWho.TargetController)
                    : new ManifestTopEffect(1, ManifestWho.TargetController));
                continue;
            }
            // Quoted token text ("... as though its power were 2 greater") names the token, not the target.
            var guardText = System.Text.RegularExpressions.Regex.Replace(clause, "\"[^\"]*\"", "\"\"", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            if (System.Text.RegularExpressions.Regex.IsMatch(guardText, @"\b(?:it|its|that|they|them|their|those|target|this way|instead|if|unless|may)\b",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                || ExactTriggerBody.Read(clause + ".", own.Name) is not { Count: > 0 } closing
                || closing.Any(effect => effect is OptionalTriggerEffect or OptionalPaymentEffect or IEventPlayerEffect
                    or SurveilEffect or ProliferateEffect or GainEventAmountLifeEffect or DrawEventAmountEffect
                    or SourceEventAmountCountersEffect or ResolutionChoiceEffect && effect is not (ScryChoiceEffect or ManifestDreadEffect or ManifestMayEffect)))
                return null;
            effects.AddRange(closing);
        }
        ExactTriggerBody.WithTrailingScry(effects);
        if (effects.Any(effect => effect is EntryScryEffect) || effects.Count(effect => effect is ScryChoiceEffect) > 1
            || ResolutionChoice.Trailing(effects) is null && effects.Any(effect => effect is ScryChoiceEffect)) return null;
        return Program();

        ICardAbility Program() => new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [spec], effects, own.OracleText);
    }

    // A sentence as a clause reader sees it: lower-case first word, except the card's own name ("Gale Force deals ...").
    private static string AsClause(string sentence, string name) =>
        sentence.StartsWith(name, StringComparison.Ordinal) ? sentence : char.ToLowerInvariant(sentence[0]) + sentence[1..];

    /// <summary>A printed instant or sorcery whose whole text is one look-at-the-top pick ("Look at the top five cards of your
    /// library. You may reveal a creature card from among them and put it into your hand. Put the rest on the bottom ...").</summary>
    private static ICardAbility? WithTopCardsPick(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)) return null;
        var text = programText;
        if (!text.EndsWith('.') || text.Length < 2) return null;
        IEffect? ReadPick(string candidate) =>
            (IEffect?)(TopCardsPickEffect.Read(char.ToLowerInvariant(candidate[0]) + candidate[1..^1]) as ResolutionChoiceEffect
                ?? RevealTakeAllEffect.Read(char.ToLowerInvariant(candidate[0]) + candidate[1..^1])
                ?? (ResolutionChoiceEffect?)TopCardsReorderEffect.Read(char.ToLowerInvariant(candidate[0]) + candidate[1..^1])
                ?? PileSplitEffect.Read(char.ToLowerInvariant(candidate[0]) + candidate[1..^1]))
            ?? ImpulseExileEffect.Read(candidate) ?? TopCardSort.Read(char.ToLowerInvariant(candidate[0]) + candidate[1..]);
        ActivatedAbility Program(IEffect pick) => new($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            Array.Empty<ITargetSpec>(), [pick], own.OracleText);
        if (ReadPick(text) is { } whole) return Program(whole);
        // A trailing sentence after the pick: Adventure Awaits' conditional draw and Warm
        // Welcome's Citizen token ride the pick's FollowUp (choice effects must be trailing).
        var sentences = System.Text.RegularExpressions.Regex.Split(text, @"(?<=\.)\s+(?=[A-Z])");
        if (sentences.Length < 2) return null;
        var head = string.Join(" ", sentences[..^1]);
        if (!head.EndsWith('.')) head += ".";
        var tail = sentences[^1].Trim();
        if (ReadPick(head) is not TopCardsPickEffect pickEffect || pickEffect.Phased) return null;
        TopCardsPickEffect Copy(bool drawWhenNoneTaken, IReadOnlyList<IEffect>? afterPick = null) =>
            new(pickEffect.Count, pickEffect.CardKind, pickEffect.Optional, pickEffect.RandomRest, pickEffect.RestGraveyard,
                pickEffect.Picks, pickEffect.RestOnTop, pickEffect.To, pickEffect.Phased, drawWhenNoneTaken, afterPick,
                anyNumber: pickEffect.AnyNumber);
        if (System.Text.RegularExpressions.Regex.IsMatch(tail,
                @"\AIf you didn.t put a card into your hand this way, draw a card\.\z",
                System.Text.RegularExpressions.RegexOptions.CultureInvariant))
            return Program(Copy(drawWhenNoneTaken: true));
        if (TokenDefinitionReader.Read(tail) is { } spec
            && System.Text.RegularExpressions.Regex.Match(tail, @"\ACreate (?<n>a|an|one|two|three|four) \d",
                System.Text.RegularExpressions.RegexOptions.CultureInvariant) is { Success: true } countMatch
            && int.TryParse(countMatch.Groups["n"].Value switch { "two" => "2", "three" => "3", "four" => "4", _ => "1" },
                System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var amount))
            return Program(Copy(drawWhenNoneTaken: false,
                [new CreateTokenEffect(spec.DefinitionId, new StaticValue(amount))]));
        return null;
    }

    // "If you control a Faerie, draw a card." closing a spell (Peppersmoke, Stream of Unconsciousness).
    [System.Text.RegularExpressions.GeneratedRegex(@"\AIf you control an? (?<kind>[A-Z][A-Za-z]+), draw a card\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ControlTypeDraw();

    private static ICardAbility? WithUntargetedTail(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)) return null;
        var sentences = System.Text.RegularExpressions.Regex.Split(programText, @"(?<=\.)\s+(?=[A-Z])");
        for (var tail = 1; tail <= Math.Min(2, sentences.Length - 1); tail++)
        {
            var closing = sentences[^tail..];
            if (closing.Any(sentence => !ControlTypeDraw().IsMatch(sentence)
                    && System.Text.RegularExpressions.Regex.IsMatch(sentence,
                    @"\b(?:it|its|that|they|them|their|those|target|this way|instead|If|if|unless|may|Otherwise)\b"))) continue;
            var effects = new List<IEffect>();
            foreach (var sentence in closing)
            {
                if (ControlTypeDraw().Match(sentence) is { Success: true } conditionalDraw)
                {
                    var kind = conditionalDraw.Groups["kind"].Value;
                    effects.Add(new ConditionalClauseEffect(
                        (state, source) => state.Battlefields.Any(card => card.Controller == source.Controller
                            && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
                            && MagicRules.HasCurrentType(state, card.Id, kind)),
                        [new DrawCardsEffect(1)]));
                    continue;
                }
                if (ExactTriggerBody.Read(char.ToLowerInvariant(sentence[0]) + sentence[1..], own.Name) is not { Count: > 0 } read
                    || read.Any(effect => effect is OptionalTriggerEffect or OptionalPaymentEffect
                        or IEventPlayerEffect || effect is ResolutionChoiceEffect && effect is not (ScryChoiceEffect or AmassEffect))) { effects.Clear(); break; }
                effects.AddRange(read);
            }
            if (effects.Count == 0) continue;
            // "Scry 2." closing the spell: the last instruction, asked after everything before it is done.
            if (effects.Any(effect => effect is EntryScryEffect or ScryChoiceEffect))
            {
                if (effects.Count != 1 || effects[0] is not EntryScryEffect { ForActivation: false } and not ScryChoiceEffect) { continue; }
                effects[0] = new ScryChoiceEffect(effects[0] is EntryScryEffect entryScry ? entryScry.Count : ((ScryChoiceEffect)effects[0]).Count);
            }
            // "Surveil 1." closing the spell asks on resolution like scry (Sinister Sabotage).
            if (effects.Any(effect => effect is SurveilEffect))
            {
                if (effects.Count != 1 || effects[0] is not SurveilEffect surveil) { continue; }
                effects[0] = new SurveilChoiceEffect(surveil.Count);
            }
            var baseText = string.Join(" ", sentences[..^tail]);
            // Every base sentence must have produced at least one effect; a reader that dropped one is not completed here.
            if (ReadInternal(WithOracleText(own, baseText), partial: false, cost) is not ActivatedAbility { Effects.Count: > 0 } program
                || program.Effects.Count < sentences.Length - tail || !program.Costs.All(item => item is MagicManaCost)
                || effects[^1] is ResolutionChoiceEffect && ResolutionChoice.Trailing([.. program.Effects, .. effects]) is null) continue;
            return new ActivatedAbility(program.Id, program.Name, program.Costs, program.Targets, [.. program.Effects, .. effects],
                own.OracleText, program.CanActivateOnSelf, program.Activation, program.IsManaAbility);
        }
        return null;
    }

    // The rider applies to the spell's single permanent target, after the base program.
    private static ICardAbility? WithExileRider(ICardAbility? read, CardDefinition own) =>
        read is ActivatedAbility { Targets.Count: 1, Effects.Count: > 0 } program && program.Costs.All(cost => cost is MagicManaCost)
            ? new ActivatedAbility(program.Id, program.Name, program.Costs, program.Targets, [.. program.Effects, new ExileIfDiesThisTurnEffect()],
                own.OracleText, program.CanActivateOnSelf, program.Activation, program.IsManaAbility)
            : null;

    /// <summary>
    /// "&lt;base spell&gt;. If {G} was spent to cast ~, &lt;instruction&gt;." (Vigor Mortis, Dryad's Caress,
    /// Rolling Spoil, Seed Spark, Ribbons of Night, Adamant spells): the base program, then the extra
    /// instruction gated on the mana recorded for this cast. Only plain instructions are accepted beside
    /// the condition; an "instead" replacement or a pronoun back-reference stays refused.
    /// </summary>
    private static ICardAbility? WithCastSpentRiders(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || ProgramText(own) is not { } programText
            || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)
            || !programText.Contains(" spent to cast ", StringComparison.OrdinalIgnoreCase)) return null;
        var sentences = System.Text.RegularExpressions.Regex.Split(programText, @"(?<=\.)\s+(?=[A-Z])")
            .Select(sentence => AbilityWords.Strip(sentence.Trim())).Where(sentence => sentence.Length > 0).ToList();
        if (sentences.Count < 2) return null;
        var baseParts = new List<(int Index, string Text)>();
        var riders = new List<(int Index, Func<CardInstance, bool> Holds, IReadOnlyList<IEffect>? Inner, bool BackrefCounter)>();
        for (var index = 0; index < sentences.Count; index++)
        {
            var sentence = sentences[index];
            if (SplitCastSpentSentence(sentence, own.Name) is { } rider)
            {
                if (rider.Holds is not { } holds) return null;
                if (rider.Remainder.StartsWith("instead ", StringComparison.OrdinalIgnoreCase)) return null;
                var backrefCounter = rider.Remainder is "that creature enters the battlefield with an additional +1/+1 counter on it"
                    or "that creature enters with an additional +1/+1 counter on it";
                if (backrefCounter)
                {
                    riders.Add((index, holds, null, true));
                    continue;
                }
                if (ReadBackrefRider(rider.Remainder, own.Name) is { } backrefEffects)
                {
                    riders.Add((index, holds, backrefEffects, false));
                    continue;
                }
                var rest = AsClause(rider.Remainder + ".", own.Name);
                if (ExactTriggerBody.Read(rest, own.Name) is not { Count: > 0 } inner
                    || inner.Any(effect => ExactTriggerBody.IsQuestion(effect) || effect is OptionalTriggerEffect or OptionalPaymentEffect
                        or IEventPlayerEffect or GainEventAmountLifeEffect or DrawEventAmountEffect or SourceEventAmountCountersEffect
                        or InterveningIfGate or PlusOneCounterOnSourceEffect or SacrificeSourceEffect or ReturnSourceToHandEffect
                        or GrantSourceKeywordEffect or SourceTurnRestrictionEffect)) return null;
                riders.Add((index, holds, inner, false));
                continue;
            }
            if (sentence.Contains(" spent to cast ", StringComparison.OrdinalIgnoreCase)) return null;
            baseParts.Add((index, sentence));
        }
        if (riders.Count == 0 || baseParts.Count == 0) return null;
        var firstBase = baseParts[0].Index;
        var lastBase = baseParts[^1].Index;
        // A condition embedded in the middle of the base program is not this reader's shape.
        if (riders.Any(rider => rider.Index > firstBase && rider.Index < lastBase)) return null;
        var baseText = string.Join(" ", baseParts.Select(part => part.Text)).Trim();
        if (baseText.Length < 2 || baseText.Contains(" spent to cast ", StringComparison.OrdinalIgnoreCase)) return null;
        if (Composed(Derived(own, baseText), cost) is not ActivatedAbility program || program.Effects.Count == 0
            || program.Costs.Any(item => item is not MagicManaCost) || program.IsManaAbility
            || program.Effects.Any(effect => effect is ResolutionChoiceEffect)) return null;
        if (riders.Any(rider => rider.BackrefCounter))
        {
            if (riders.Count != 1 || !riders[0].BackrefCounter || riders[0].Index < lastBase
                || program.Effects is not [ReturnGraveyardCreatureToBattlefieldEffect]) return null;
            return new ActivatedAbility(program.Id, program.Name, program.Costs, program.Targets,
                [new ReturnGraveyardCreatureWithConditionalCounterEffect(riders[0].Holds)], own.OracleText,
                program.CanActivateOnSelf, program.Activation, program.IsManaAbility);
        }
        var effects = new List<IEffect>();
        foreach (var rider in riders.Where(rider => rider.Index < firstBase))
            effects.Add(new ConditionalClauseEffect((_, source) => rider.Holds(source), rider.Inner!));
        effects.AddRange(program.Effects);
        foreach (var rider in riders.Where(rider => rider.Index > lastBase))
            effects.Add(new ConditionalClauseEffect((_, source) => rider.Holds(source), rider.Inner!));
        return new ActivatedAbility(program.Id, program.Name, program.Costs, program.Targets,
            effects, own.OracleText, program.CanActivateOnSelf, program.Activation, program.IsManaAbility);
    }

    // Conditional riders that name the spell's one target with "that creature" (Price of Loyalty,
    // Searing Barrage): the rider acts on target slot 0 after the base program.
    private static IReadOnlyList<IEffect>? ReadBackrefRider(string remainder, string cardName)
    {
        if (System.Text.RegularExpressions.Regex.Match(remainder, @"\Athat creature gets (?<p>[+-]\d+)/(?<t>[+-]\d+) until end of turn\z",
                System.Text.RegularExpressions.RegexOptions.CultureInvariant) is { Success: true } pump
            && int.TryParse(pump.Groups["p"].Value, System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.InvariantCulture, out var power)
            && int.TryParse(pump.Groups["t"].Value, System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.InvariantCulture, out var toughness))
            return [new ModifyStatsEffect(power, toughness, "until end of turn")];
        if (remainder.StartsWith(cardName + " deals ", StringComparison.Ordinal) && remainder.EndsWith(" damage to that creature's controller", StringComparison.Ordinal)
            && int.TryParse(remainder[(cardName.Length + " deals ".Length)..^" damage to that creature's controller".Length],
                System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var damage))
            return [new DamageTargetControllerEffect(damage)];
        return null;
    }

    private static (Func<CardInstance, bool>? Holds, string Remainder)? SplitCastSpentSentence(string sentence, string cardName)
    {
        if (!sentence.StartsWith("If ", StringComparison.Ordinal) || !sentence.EndsWith('.')) return null;
        var inner = sentence[3..^1];
        for (var at = inner.IndexOf(", ", StringComparison.Ordinal); at > 3; at = inner.IndexOf(", ", at + 2, StringComparison.Ordinal))
        {
            var condition = inner[..at];
            if (SpentManaEntry.ReadCastCondition(condition, arrival: false, cardName) is { } holds)
                return (holds, inner[(at + 2)..]);
        }
        return null;
    }

    [GeneratedRegex(@"(?<=\A|\. |\$)Investigate(?<n> twice| three times)?\.(?: ?(?:<i>)?\((?:To investigate, )?[Pp]ut a colorless Clue artifact token[^()]*\)(?:</i>)?)?",
        RegexOptions.CultureInvariant)]
    private static partial Regex InvestigateSentence();

    private static CardDefinition WithOracleText(CardDefinition definition, string text) => new()
    {
        Id = definition.Id, Name = definition.Name, OracleText = text, RulesText = text, Types = definition.Types,
        Keywords = definition.Keywords, Tags = definition.Tags, Stats = definition.Stats, Costs = definition.Costs,
        Abilities = definition.Abilities, ManaValue = definition.ManaValue, ManaColors = definition.ManaColors,
        PrintedManaCost = definition.PrintedManaCost, SetCode = definition.SetCode, CollectorNumber = definition.CollectorNumber,
        Rarity = definition.Rarity, RulesVersion = definition.RulesVersion, LocalizedNames = definition.LocalizedNames,
        Extra = definition.Extra,
    };

    // Flashback and cycling fields work from other zones; the spell's own program is read from its remaining fields.
    private static CardDefinition SpellFieldsOnly(CardDefinition definition) =>
        // Overload on a one-permanent-target spell: the spell's own program is the targeted text (Overload.Program builds the rest).
        Overload.PrintsReadableOverload(definition.OracleText, definition.Types)
            ? SpellFieldsOnlyCore(WithOracleText(definition, string.Join("$", definition.OracleText.Split('$').Where(field => !Overload.IsLine(field)))))
            : SpellFieldsOnlyCore(definition);

    // A triggered ability of an instant or sorcery that returns the card itself from the graveyard (Rekindled Flame, Spit Flame): it
    // works while the card is in the graveyard (CR 113.6k), so it is no part of the spell's own program. It is read as an ability
    // of its own; a line that reader does not take is reported unread.
    private static bool GraveyardReturnTrigger(string field, CardDefinition definition) =>
        field.Trim() is { } text && (text.StartsWith("At the beginning of ", StringComparison.Ordinal) || text.StartsWith("Whenever ", StringComparison.Ordinal))
        && (text.EndsWith("return " + definition.Name + " from your graveyard to your hand.", StringComparison.Ordinal)
            || text.EndsWith("return this card from your graveyard to your hand.", StringComparison.Ordinal))
        // Only a line the ability reader takes whole: a line with one clause it does not know stays in the spell's text and keeps the card refused.
        && !_readingGraveyardTrigger
        && ReadsAsTrigger(definition, text);

    [ThreadStatic] private static bool _readingGraveyardTrigger;

    // The ability reader reads the line on its own; the flag keeps that read from asking this question again for the same line.
    private static bool ReadsAsTrigger(CardDefinition definition, string text)
    {
        _readingGraveyardTrigger = true;
        try
        {
            return OracleInterpreter.Read(new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = text, Rules = [text] })
                is { Unreadable.Count: 0, Abilities.Count: > 0 };
        }
        finally { _readingGraveyardTrigger = false; }
    }

    private static CardDefinition SpellFieldsOnlyCore(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && (Flashback.HasOtherZoneFields(definition.OracleText, definition.Name) || definition.OracleText.Split('$').Any(field => GraveyardReturnTrigger(field, definition)))
        && string.Join("$", Flashback.SpellText(definition.OracleText, definition.Name).Split('$').Where(field => !GraveyardReturnTrigger(field, definition))) is { Length: > 0 } own
            ? new CardDefinition
            {
                Id = definition.Id, Name = definition.Name, OracleText = own, RulesText = own, Types = definition.Types,
                Keywords = definition.Keywords, Tags = definition.Tags, Stats = definition.Stats, Costs = definition.Costs,
                Abilities = definition.Abilities, ManaValue = definition.ManaValue, ManaColors = definition.ManaColors,
                PrintedManaCost = definition.PrintedManaCost, SetCode = definition.SetCode, CollectorNumber = definition.CollectorNumber,
                Rarity = definition.Rarity, RulesVersion = definition.RulesVersion, LocalizedNames = definition.LocalizedNames,
                Extra = definition.Extra,
            }
            : definition;

    /// <summary>
    /// Reads one printed instruction, without a card around it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// For the parts of a card whose text is split into numbered instructions: a Saga's chapters, and
    /// by the same argument anything else that is one rule per clause. Each of those is an ordinary
    /// instruction that happens to be preceded by a numeral, and the numeral is not part of the
    /// instruction - it is the condition, and the caller keeps it.
    /// </para>
    /// <para>
    /// Returns the ability so the caller can take its targets and effects, and refuses the whole
    /// instruction when any of its text is unread - the same rule as for a card, because a chapter
    /// that runs in part is a chapter that looks whole.
    /// </para>
    /// </remarks>

    /// <summary>
    /// "Exile this Saga" - CR 702.141a, the commonest thing a Saga does to itself.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Matches nothing in the catalogue today, and that is measured rather than assumed.</b> All
    /// 33 chapter instructions that begin this way read "Exile this Saga, then return it to the
    /// battlefield transformed under your control" - a Saga that flips to its back face, which is a
    /// different rule and not yet modelled. So this branch currently buys zero readable cards.
    /// </para>
    /// <para>
    /// It stays because the first half of that sentence is real and the second half is missing, and
    /// a branch that will be correct the moment the transformation is modelled is worth more than a
    /// branch removed and re-added later. What would not be worth keeping is a branch nobody
    /// measured - this one was, and the number is in the commit message.
    /// </para>
    /// <para>
    /// Checked before the general steps because it has no target and the general steps all expect
    /// one.
    /// </para>
    /// </remarks>
    /// <summary>
    /// The "where X is ..." clause that names a printed {X}, or null when the card prints none.
    /// </summary>
    /// <remarks>
    /// After the first field, because xmage writes the clause in the field that follows the
    /// instruction: "create X Treasure tokens.$where X is the number of artifacts you control". The
    /// "$" is the field separator, so the clause is not part of the instruction - and an instruction
    /// that read it as one would leave "where X is ..." as unread text and refuse the whole card.
    /// </remarks>
    private static string? WhereClauseOf(string rest)
    {
        var feld = rest.Split('$');
        var idx = Array.FindIndex(feld, f => f.Contains("where X is", StringComparison.OrdinalIgnoreCase));

        if (idx < 0)
            return null;

        var wo = feld[idx];
        var bei = wo.IndexOf("where X is", StringComparison.OrdinalIgnoreCase);

        return wo[(bei + "where X is".Length)..].Trim();
    }

    /// <summary>"create a 2/2 white Cat creature token" and "put a ... token onto the battlefield".</summary>
    /// <remarks>
    /// Both verbs, because the catalogue prints both. The whole sentence is matched rather than a
    /// prefix, because the count and the arrival state belong to the same instruction - a pattern
    /// that stopped at "token" would make one tapless Cat for a card that makes thirteen tapped
    /// ones. <see cref="TokenSentence"/> reads it; this only says where the instruction starts.
    /// </remarks>
    /// <remarks>
    /// The clause is inside the match on purpose. xmage puts it in the field after the instruction,
    /// and the instruction is what the reader is given - so a reader that could not see the clause
    /// would see "create X Treasure tokens" and nothing that says what X is.
    /// </remarks>
    // One sentence: up to its full stop (a quoted ability's own full stops are inside the quotes), never the next sentence.
    [GeneratedRegex(@"^(?:create|put)\s+(?:[^.$""]|""[^""]*"")*?\btokens?\b(?:[^.$""]|""[^""]*"")*\.?", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex TokenSentenceHead();


    [GeneratedRegex(@"^Exile this Saga\b", RegexOptions.IgnoreCase)]
    private static partial Regex ExileThisSaga();

    private static ICardAbility? ReadMoltenRainNonbasic(CardDefinition definition, MagicMana.ManaCost? cost)
    {
        if (!(definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery)) || ProgramText(definition) is not { } text) return null;
        var m = System.Text.RegularExpressions.Regex.Match(text,
            @"\ADestroy target land\. If that land was nonbasic, (?<name>.+?) deals (?<n>\d+) damage to the land's controller\.\z",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        if (!m.Success) return null;
        if (!string.Equals(m.Groups["name"].Value, definition.Name, StringComparison.Ordinal)) return null;
        if (!int.TryParse(m.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n)) return null;
        return new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
            [new TargetSpec("target land", (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } && MagicRules.HasCurrentType(state, id, MagicCardTypes.Land))],
            [new DestroyTargetLandIfNonbasicDamageControllerEffect(n)],
            definition.OracleText);
    }

    public static ICardAbility? ReadBody(string text) =>
        ReadInternal(
            new CardDefinition
            {
                Id = "saga:chapter",
                Name = "Chapter",
                OracleText = text,
            },
            partial: false);

    /// <param name="partial">
    /// When true, returns what could be read instead of refusing a card with unread text. Only for
    /// a permanent's statistics - see <see cref="ReadPartial"/>.
    /// </param>
    private static ICardAbility? ReadInternal(
        CardDefinition definition,
        bool partial,
        MagicMana.ManaCost? cost = null)
    {
        ArgumentNullException.ThrowIfNull(definition);

        if (definition.OracleText.Length == 0)
            return null;
        if (ReadMoltenRainNonbasic(definition, cost) is { } moltenRain) return moltenRain;
        // CR 701.36a: "Investigate." is "Create a Clue token." (with its reminder text dropped).
        if (definition.OracleText.Contains("nvestigate", StringComparison.Ordinal)
            && InvestigateSentence().Replace(definition.OracleText, match => match.Groups["n"].Value switch
            {
                " twice" => "Create two Clue tokens.", " three times" => "Create three Clue tokens.", _ => "Create a Clue token.",
            }) is var investigated && investigated != definition.OracleText)
            definition = WithOracleText(definition, investigated);
        // The legacy spell parser otherwise reads the activation's damage as a cast effect.
        if (XmageLegacyOracleCorrections.IsActivationOnlyFirebrand(definition))
            return null;
        // "Choose one —": every mode must read as a complete spell; the card's program only announces the choice.
        if (ModalSpells.IsModalSpell(definition))
            return partial ? null : ModalSpells.ReadAnnouncement(definition, cost);
        // A die roll closing the spell with its results table (CR 706.3), for the cards that run it.
        if (MagicDieRolls.IsImplemented(definition.Name) && MagicDieRolls.DieFields(definition.OracleText).Any())
            return partial ? null : ReadDieRollSpell(definition, cost);

        if (LowPowerBlockerCreatureRecipe.Knows(definition.Name))
            return LowPowerBlockerCreatureRecipe.ReadSpell(definition, cost);
        if (MinimumPowerBlockerRecipe.KnowsEdition(definition.Name, definition.SetCode))
            return MinimumPowerBlockerRecipe.ReadSpell(definition, cost);
        if (AlphaAnthemRecipe.IsCandidate(definition.Name, definition.SetCode))
            return AlphaAnthemRecipe.ReadSpell(definition, cost);
        if (AlphaSubtypeLandwalkRecipe.IsCandidate(definition.Name, definition.SetCode))
            return AlphaSubtypeLandwalkRecipe.ReadSpell(definition, cost);
        if (MeekstoneRecipe.IsCandidate(definition.Name, definition.SetCode))
            return MeekstoneRecipe.ReadSpell(definition);
        if (ControllerAnthemRecipe.Knows(definition.Name))
            return ControllerAnthemRecipe.ReadSpell(definition, cost);
        if (DoorOfDestiniesRecipe.Knows(definition.Name))
            return partial ? null : DoorOfDestiniesRecipe.ReadSpell(definition, cost);
        if (definition.Name == BrackishBlunderRecipe.Name)
            return partial ? null : BrackishBlunderRecipe.ReadSpell(definition);
        if (definition.Name == DivertDisasterRecipe.Name)
            return partial ? null : DivertDisasterRecipe.ReadSpell(definition);
        if (TreasureSpellRecipe.Knows(definition.Name))
            return partial ? null : TreasureSpellRecipe.ReadSpell(definition, cost);
        if (NoRegenerationDestructionRecipe.Knows(definition.Name))
            return partial ? null : NoRegenerationDestructionRecipe.ReadSpell(definition);
        if (GraveyardExileSpellRecipe.Knows(definition.Name))
            return partial ? null : GraveyardExileSpellRecipe.ReadSpell(definition);
        if (TwiddleRecipe.IsCandidate(definition.Name, definition.SetCode))
            return partial ? null : TwiddleRecipe.ReadSpell(definition);
        if (ManaShortRecipe.IsCandidate(definition.Name, definition.SetCode))
            return partial ? null : ManaShortRecipe.ReadSpell(definition);
        if (UpToTwoGraveyardReturnRecipe.Knows(definition.Name))
            return partial ? null : UpToTwoGraveyardReturnRecipe.ReadSpell(definition);
        if (ArtifactReanimationRecipe.Knows(definition.Name))
            return partial ? null : ArtifactReanimationRecipe.ReadSpell(definition);
        if (OwnGraveyardLibraryTopRecipe.Knows(definition.Name))
            return partial ? null : OwnGraveyardLibraryTopRecipe.ReadSpell(definition);
        if (ElementalBlastRecipe.Candidate(definition) is { } blast)
            return partial ? null : blast.ReadSpell(definition);
        if (AlphaColorCounterRecipe.IsCandidate(definition.Name, definition.SetCode))
            return partial ? null : AlphaColorCounterRecipe.ReadSpell(definition);
        if (RestrictedCounterspellRecipe.Knows(definition.Name))
            return partial ? null : RestrictedCounterspellRecipe.ReadSpell(definition);
        if (GroundBlockSpellRecipe.Knows(definition.Name))
            return partial ? null : GroundBlockSpellRecipe.ReadSpell(definition);
        if (FilteredCreatureSweepRecipe.Knows(definition.Name))
            return partial ? null : FilteredCreatureSweepRecipe.ReadSpell(definition);
        if (FilteredPermanentSweepRecipe.Knows(definition.Name))
            return partial ? null : FilteredPermanentSweepRecipe.ReadSpell(definition);
        if (ExileSweepRecipe.Knows(definition.Name))
            return partial ? null : ExileSweepRecipe.ReadSpell(definition);
        if (ModalExileSweepRecipe.Knows(definition.Name))
            return partial ? null : ModalExileSweepRecipe.ReadSpell(definition);
        if (SpellRestrictionRecipe.Knows(definition.Name))
            return partial ? null : SpellRestrictionRecipe.ReadSpell(definition);
        if (BraingeyserRecipe.IsCandidate(definition))
            return partial ? null : BraingeyserRecipe.ReadSpell(definition);
        if (SpellBlastRecipe.IsCandidate(definition.Name, definition.SetCode))
            return partial ? null : SpellBlastRecipe.ReadSpell(definition);
        if (StreamOfLifeRecipe.IsCandidate(definition))
            return partial ? null : StreamOfLifeRecipe.ReadSpell(definition);
        if (HowlFromBeyondRecipe.IsCandidate(definition))
            return partial ? null : HowlFromBeyondRecipe.ReadSpell(definition);
        if (VariableDamageSpellRecipe.Knows(definition.Name))
            return partial ? null : VariableDamageSpellRecipe.ReadSpell(definition);
        if (FixedDamageSweepRecipe.Knows(definition.Name))
            return partial ? null : FixedDamageSweepRecipe.ReadSpell(definition);
        if (definition.Name == GoblinGatheringRecipe.Name)
            return partial ? null : GoblinGatheringRecipe.ReadSpell(definition);
        if (definition.Name == ConfrontTheAssaultRecipe.Name)
            return partial ? null : ConfrontTheAssaultRecipe.ReadSpell(definition);
        if (definition.Name == FlurryOfWingsRecipe.Name)
            return partial ? null : FlurryOfWingsRecipe.ReadSpell(definition);
        if (ControlledLandCountDamageRecipe.Knows(definition.Name))
            return partial ? null : ControlledLandCountDamageRecipe.ReadSpell(definition);
        if (LavaDamageRecipe.Knows(definition.Name))
            return partial ? null : LavaDamageRecipe.ReadSpell(definition);
        if (AttackingCreatureBoostRecipe.Knows(definition.Name))
            return partial ? null : AttackingCreatureBoostRecipe.ReadSpell(definition);
        if (SelfExtraTurnRecipe.Knows(definition.Name))
            return partial ? null : SelfExtraTurnRecipe.ReadSpell(definition);
        if (definition.Name == SummerBloomRecipe.Name)
            return partial ? null : SummerBloomRecipe.ReadSpell(definition);
        if (definition.Name == ExploreSpellRecipe.Name)
            return partial ? null : ExploreSpellRecipe.ReadSpell(definition);
        if (VariableEntryCreatureRecipe.Knows(definition.Name))
            return partial ? null : VariableEntryCreatureRecipe.ReadSpell(definition);
        if (FlailingCreatureRecipe.Knows(definition.Name))
            return partial ? null : FlailingCreatureRecipe.ReadSpell(definition);
        if (PublicKeywordLossRecipe.Knows(definition.Name))
            return partial ? null : PublicKeywordLossRecipe.ReadSpell(definition);
        if (GlitteringCatRecipe.Knows(definition.Name))
            return partial ? null : GlitteringCatRecipe.ReadSpell(definition);
        if (definition.Name == InfiniteHourglassRecipe.Name)
            return InfiniteHourglassRecipe.ReadSpell(definition);
        if (definition.Name == ArmageddonClockRecipe.Name)
            return partial ? null : ArmageddonClockRecipe.ReadSpell(definition);
        if (definition.Name == OneRingRecipe.Name)
            return partial ? null : OneRingRecipe.ReadSpell(definition);
        if (CopperTabletRecipe.IsCandidate(definition.Name, definition.SetCode))
            return partial ? null : CopperTabletRecipe.ReadSpell(definition);
        if (HowlingMineRecipe.IsCandidate(definition.Name, definition.SetCode))
            return partial ? null : HowlingMineRecipe.ReadSpell(definition);
        if (KarmaRecipe.IsCandidate(definition.Name, definition.SetCode))
            return partial ? null : KarmaRecipe.ReadSpell(definition);
        if (VerduranEnchantressRecipe.IsCandidate(definition.Name, definition.SetCode))
            return partial ? null : VerduranEnchantressRecipe.ReadSpell(definition);
        if (definition.Name == SolemnSimulacrumRecipe.Name)
            return partial ? null : SolemnSimulacrumRecipe.ReadSpell(definition);
        if (AlphaLuckyCharmRecipe.IsCandidate(definition.Name, definition.SetCode))
            return partial ? null : AlphaLuckyCharmRecipe.ReadSpell(definition);
        if (definition.Name == SoulNetRecipe.Name)
            return partial ? null : SoulNetRecipe.ReadSpell(definition);
        if (ForceOfNatureRecipe.IsCandidate(definition.Name, definition.SetCode))
            return partial ? null : ForceOfNatureRecipe.ReadSpell(definition);
        if (PhantasmalForcesRecipe.IsCandidate(definition.Name, definition.SetCode))
            return partial ? null : PhantasmalForcesRecipe.ReadSpell(definition);
        if (MongerDamageRecipe.Knows(definition.Name))
            return partial ? null : MongerDamageRecipe.ReadSpell(definition);
        if (definition.Name == SailmongerRecipe.Name)
            return partial ? null : SailmongerRecipe.ReadSpell(definition);
        if (PublicDefensiveActivationRecipe.Knows(definition.Name))
            return partial ? null : PublicDefensiveActivationRecipe.ReadSpell(definition);
        if (PublicDiscardActivationRecipe.Knows(definition.Name))
            return partial ? null : PublicDiscardActivationRecipe.ReadSpell(definition);
        if (PublicTimedActivationRecipe.Knows(definition.Name, definition.SetCode))
            return partial ? null : PublicTimedActivationRecipe.ReadSpell(definition);
        if (PublicLandAndGraveyardActivationRecipe.Knows(definition.Name))
            return partial ? null : PublicLandAndGraveyardActivationRecipe.ReadSpell(definition);
        if (RemovalTokenSpellRecipe.Knows(definition.Name))
            return partial ? null : RemovalTokenSpellRecipe.ReadSpell(definition);
        if (definition.Name is GraveyardSweepRecipe.Crypt or SentinelTotemRecipe.Name or SoulGuideLanternRecipe.Name
             or NihilSpellbombRecipe.Name or AetherSpellbombRecipe.Name or RelicOfProgenitusRecipe.Name or LanternOfTheLostRecipe.Name or ScrabblingClawsRecipe.Name
             or CrookOfCondemnationRecipe.Name or PhyrexianFurnaceRecipe.Name) return null;
        if (GraveyardSweepRecipe.KnowsSpell(definition.Name))
            return partial ? null : GraveyardSweepRecipe.ReadSpell(definition);
        if (definition.Name == RiverguardReflexesRecipe.Name)
            return partial ? null : RiverguardReflexesRecipe.ReadSpell(definition);
        if (AdditionalDiscardTreasureRecipe.Knows(definition.Name))
            return partial ? null : AdditionalDiscardTreasureRecipe.ReadSpell(definition, cost);
        if (AdditionalDiscardDrawRecipe.Knows(definition.Name))
            return partial ? null : AdditionalDiscardDrawRecipe.ReadSpell(definition, cost);
        if (AdditionalSacrificeDrawRecipe.Knows(definition.Name))
            return partial ? null : AdditionalSacrificeDrawRecipe.ReadSpell(definition, cost);
        if (AdditionalSacrificeDamageRecipe.Knows(definition.Name))
            return partial ? null : AdditionalSacrificeDamageRecipe.ReadSpell(definition);
        if (SacrificeManaValueDrawRecipe.Knows(definition.Name))
            return partial ? null : SacrificeManaValueDrawRecipe.ReadSpell(definition, cost);
        if (AscendRecipe.Knows(definition.Name))
            return partial ? null : AscendRecipe.ReadSpell(definition);

        if (CreatureSelfPowerDamageRecipe.Knows(definition.Name))
            return partial ? null : CreatureSelfPowerDamageRecipe.ReadSpell(definition, cost);
        if (FightSpellRecipe.Knows(definition.Name))
            return partial ? null : FightSpellRecipe.ReadSpell(definition, cost);
        if (CreaturePowerDamageSpellRecipe.Knows(definition.Name))
            return partial ? null : CreaturePowerDamageSpellRecipe.ReadSpell(definition, cost);
        if (ControlledCreatureCounterSpellRecipe.Knows(definition.Name))
            return partial ? null : ControlledCreatureCounterSpellRecipe.ReadSpell(definition, cost);
        if (SwampCreatureStatsRecipe.Knows(definition.Name))
            return partial ? null : SwampCreatureStatsRecipe.ReadSpell(definition);
        if (PlagueRatsRecipe.IsCandidate(definition.Name, definition.SetCode))
            return partial ? null : PlagueRatsRecipe.ReadSpell(definition);
        if (KeldonWarlordRecipe.IsCandidate(definition.Name, definition.SetCode))
            return partial ? null : KeldonWarlordRecipe.ReadSpell(definition);
        if (InstillEnergyRecipe.IsCandidate(definition.Name, definition.SetCode))
            return InstillEnergyRecipe.ReadSpell(definition, staticMetadata: partial);
        if (CountedAuraRecipe.Knows(definition.Name))
            return partial ? null : CountedAuraRecipe.ReadSpell(definition);
        if (definition.Name == AnimateWallRecipe.Name)
            return partial ? null : AnimateWallRecipe.ReadSpell(definition);
        if (AnimateArtifactRecipe.IsCandidate(definition))
            return partial ? null : AnimateArtifactRecipe.ReadSpell(definition);
        if (WardRecipe.Candidate(definition) is { } ward)
            return partial ? null : ward.ReadSpell(definition);
        if (BlessingRecipe.IsAlphaCandidate(definition))
            return partial ? null : BlessingRecipe.ReadSpell(definition);
        if (AnimateDeadRecipe.IsCandidate(definition))
            return partial ? null : AnimateDeadRecipe.ReadSpell(definition);
        if (BurrowingRecipe.IsCandidate(definition))
            return partial ? null : BurrowingRecipe.ReadSpell(definition);
        if (FearAuraRecipe.IsCandidate(definition))
            return partial ? null : FearAuraRecipe.ReadSpell(definition);
        if (definition.Id == BalanceRecipe.Printing)
            return partial ? null : BalanceRecipe.ReadSpell(definition);
        if (CreatureEntryCountDrawRecipe.Knows(definition.Name))
            return partial ? null : CreatureEntryCountDrawRecipe.ReadSpell(definition);
        if (DeathCounterDrawRecipe.Knows(definition.Name))
            return partial ? null : DeathCounterDrawRecipe.ReadSpell(definition);
        if (CorpseAugurRecipe.Knows(definition.Name))
            return partial ? null : CorpseAugurRecipe.ReadSpell(definition);
        if (definition.Name == PrismaticOmenRecipe.Name)
            return partial ? null : PrismaticOmenRecipe.ReadSpell(definition, cost);
        if (BloodMoonStatics.IsSource(definition))
            return partial ? null : BloodMoonStatics.ReadSpell(definition, cost);
        if (EntryTriggerDoubling.IsWholeText(definition))
            return partial ? null : EntryTriggerDoubling.ReadSpell(definition, cost);
        if (ArtifactActivationBan.IsSource(definition))
            return partial ? null : ArtifactActivationBan.ReadSpell(definition, cost);
        if (ConversionStatics.IsSource(definition))
            return partial ? null : ConversionStatics.ReadSpell(definition, cost);
        if (WinterOrbStatics.IsSource(definition))
            return partial ? null : WinterOrbStatics.ReadSpell(definition, cost);
        if (TorporOrbStatics.IsSource(definition))
            return partial ? null : TorporOrbStatics.ReadSpell(definition, cost);
        if (ActivatedAbilityTax.IsSource(definition))
            return partial ? null : ActivatedAbilityTax.ReadSpell(definition, cost);
        if (EnsnaringBridgeStatics.IsSource(definition))
            return partial ? null : EnsnaringBridgeStatics.ReadSpell(definition, cost);
        if (AvacynStatics.IsSource(definition))
            return partial ? null : AvacynStatics.ReadSpell(definition, cost);
        if (TelepathyStatics.IsSource(definition))
            return partial ? null : TelepathyStatics.ReadSpell(definition, cost);
        if (IslandSanctuaryStatics.IsSource(definition))
            return partial ? null : IslandSanctuaryStatics.ReadSpell(definition, cost);
        if (HeliodStatics.IsSource(definition))
            return partial ? null : HeliodStatics.ReadSpell(definition, cost);
        if (Abundance.IsSource(definition))
            return partial ? null : Abundance.ReadSpell(definition, cost);
        if (LibraryOfLengStatics.IsSource(definition))
            return partial ? null : LibraryOfLengStatics.ReadSpell(definition, cost);
        if (SmokeStatics.IsSource(definition))
            return partial ? null : SmokeStatics.ReadSpell(definition, cost);
        if (LivingLandsStatics.IsSource(definition))
            return partial ? null : LivingLandsStatics.ReadSpell(definition, cost);
        if (TitaniaSongStatics.IsSource(definition))
            return partial ? null : TitaniaSongStatics.ReadSpell(definition, cost);
        if (definition.Name == DryadAdditionalLandRecipe.Name)
            return partial ? null : DryadAdditionalLandRecipe.ReadSpell(definition, cost);
        if (StaticLandPlayRecipe.Knows(definition.Name))
            return partial ? null : StaticLandPlayRecipe.ReadSpell(definition, cost);

        if (!partial && EntryGraveyardReturnRecipe.Knows(definition.Name))
            return EntryGraveyardReturnRecipe.ReadSpell(definition, cost);

        if (!partial && EntryDestructionRecipe.Knows(definition.Name))
            return EntryDestructionRecipe.ReadSpell(definition, cost);

        if (!partial && EntryBounceRecipe.Knows(definition.Name))
            return EntryBounceRecipe.ReadSpell(definition, cost);

        if (RoyalEntryRecipe.Knows(definition.Name)) return partial ? null : RoyalEntryRecipe.Spell(definition, cost);
        if (DingusEggRecipe.IsCandidate(definition.Name, definition.SetCode))
            return partial ? null : DingusEggRecipe.ReadSpell(definition);
        if (AnkhOfMishraRecipe.IsCandidate(definition.Name, definition.SetCode))
            return partial ? null : AnkhOfMishraRecipe.ReadSpell(definition);
        if (FastbondRecipe.IsCandidate(definition.Name, definition.SetCode))
            return partial ? null : FastbondRecipe.ReadSpell(definition);
        if (BasiliskCombatRecipe.IsCandidate(definition.Name, definition.SetCode))
            return partial ? null : BasiliskCombatRecipe.ReadSpell(definition);
        if (GaeasLiegeRecipe.IsCandidate(definition.Name, definition.SetCode))
            return partial ? null : GaeasLiegeRecipe.ReadSpell(definition);
        if (FungusaurRecipe.IsCandidate(definition.Name, definition.SetCode))
            return partial ? null : FungusaurRecipe.ReadSpell(definition);
        if (AlphaWallRemovalRecipe.IsCandidate(definition.Name, definition.SetCode))
            return partial ? null : AlphaWallRemovalRecipe.ReadSpell(definition);
        if (RoyalAssassinRecipe.IsCandidate(definition.Name, definition.SetCode))
            return partial ? null : RoyalAssassinRecipe.ReadSpell(definition);
        if (NorthernPaladinRecipe.IsCandidate(definition.Name, definition.SetCode))
            return partial ? null : NorthernPaladinRecipe.ReadSpell(definition);
        if (DwarvenWarriorsRecipe.IsCandidate(definition.Name, definition.SetCode))
            return partial ? null : DwarvenWarriorsRecipe.ReadSpell(definition);
        if (AlphaRegenerationRecipe.IsCandidate(definition.Name, definition.SetCode))
            return partial ? null : AlphaRegenerationRecipe.ReadSpell(definition);
        if (BenalishHeroRecipe.Owns(definition.Name, definition.SetCode)) return partial ? null : BenalishHeroRecipe.ReadSpell(definition, cost);
        if (definition.Name == BerserkRecipe.Name) return partial ? null : BerserkRecipe.ReadSpell(definition, cost);
        if (definition.Name == BlazeOfGloryRecipe.Name) return partial ? null : BlazeOfGloryRecipe.ReadSpell(definition, cost);
        if (CamouflageRecipe.IsAlphaCandidate(definition)) return partial ? null : CamouflageRecipe.ReadSpell(definition, cost);
        if (ChannelRecipe.IsCandidate(definition)) return partial ? null : ChannelRecipe.ReadSpell(definition, cost);
        if (ForkRecipe.IsCandidate(definition)) return partial ? null : ForkRecipe.ReadSpell(definition, cost);
        if (OtherworldlyJourneyRecipe.Knows(definition.Name)) return partial ? null : OtherworldlyJourneyRecipe.Spell(definition);
        if (definition.Name == TawnosEnduresRecipe.Name) return partial ? null : TawnosEnduresRecipe.Spell(definition);

        if (FixedEntryManaRecipe.Knows(definition.Name))
            return partial ? null : FixedEntryManaRecipe.ReadSpell(definition, cost);
        if (EachOpponentDiscardEntryRecipe.Knows(definition.Name))
            return partial ? null : EachOpponentDiscardEntryRecipe.ReadSpell(definition, cost);
        if (DefenderIslandAttackRecipe.Knows(definition.Name))
            return partial ? null : DefenderIslandAttackRecipe.ReadSpell(definition, cost);

        if (BestowRecipe.Knows(definition))
            return partial ? null : BestowRecipe.ReadSpell(definition, cost);
        if (AttackAloneCreatureRecipe.Knows(definition.Name, definition.SetCode, definition.CollectorNumber))
            return partial ? null : AttackAloneCreatureRecipe.ReadSpell(definition, cost);

        if (!partial && FixedEntryLifeGainRecipe.Knows(definition.Name))
            return FixedEntryLifeGainRecipe.ReadSpell(definition, cost);

        if (!partial && EntryScryRecipe.Knows(definition.Name))
            return EntryScryRecipe.ReadSpell(definition, cost);

        if (!partial && AttackSelfPumpRecipe.Knows(definition.Name))
            return AttackSelfPumpRecipe.ReadSpell(definition, cost);

        if (!partial && FixedEntryTokenRecipe.Knows(definition.Name))
            return FixedEntryTokenRecipe.ReadSpell(definition, cost);

        if (InvestigateRecipe.Knows(definition.Name))
            return partial ? null : InvestigateRecipe.ReadSpell(definition, cost);

        if (PrivateTopTutorRecipe.Matches(definition))
            return partial ? null : PrivateTopTutorRecipe.ReadSpell(definition, cost);

        if (!partial && LibrarySearchDestinationRecipe.ReadSpell(definition, cost) is { } exactSearch)
            return exactSearch;

        if (!partial && EntryLibrarySearchRecipe.Knows(definition.Name, definition.SetCode))
            return EntryLibrarySearchRecipe.ReadSpell(definition, cost);

        if (HandTutorSpellRecipe.Knows(definition.Name))
            return partial ? null : HandTutorSpellRecipe.ReadSpell(definition, cost);
        if (TopTutorSpellRecipe.Knows(definition.Name))
            return partial ? null : TopTutorSpellRecipe.ReadSpell(definition, cost);
        if (LifeLossTopTutorRecipe.Knows(definition.Name))
            return partial ? null : LifeLossTopTutorRecipe.ReadSpell(definition, cost);
        if (LongTermPlansRecipe.Knows(definition.Name))
            return partial ? null : LongTermPlansRecipe.ReadSpell(definition, cost);
        if (ForesightRecipe.Knows(definition.Name))
            return partial ? null : ForesightRecipe.ReadSpell(definition, cost);
        if (ManipulateFateRecipe.Knows(definition.Name))
            return partial ? null : ManipulateFateRecipe.ReadSpell(definition, cost);
        if (EntombRecipe.Knows(definition.Name))
            return partial ? null : EntombRecipe.ReadSpell(definition, cost);
        if (PathToExileRecipe.Knows(definition.Name))
            return partial ? null : PathToExileRecipe.ReadSpell(definition, cost);

        if (NextUpkeepCantripRecipe.Knows(definition.Name))
            return partial ? null : NextUpkeepCantripRecipe.ReadSpell(definition, cost);

        if (LandSearchSpellRecipe.Knows(definition.Name))
            return partial ? null : LandSearchSpellRecipe.ReadSpell(definition, cost);

        if (LandSearchActivationRecipe.Knows(definition.Name))
            return partial ? null : LandSearchActivationRecipe.ReadSpell(definition, cost);

        if (SwampCountManaRecipe.Knows(definition.Name))
            return partial ? null : SwampCountManaRecipe.ReadSpell(definition, cost);

        if (!partial && definition.Name == "Icy Manipulator"
            && definition.OracleText is "{1}, {T}: Tap target artifact, creature, or land." or "{1}, {tap}: Tap target artifact, creature, or land."
            && definition.Types.SequenceEqual(new[] { MagicCardTypes.Artifact }) && definition.PrintedManaCost == "{4}")
            return new ActivatedAbility(definition.Id + ":spell", "Cast Icy Manipulator",
                new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(4, Array.Empty<MagicColors>())) },
                Array.Empty<ITargetSpec>(), Array.Empty<IEffect>(), definition.OracleText);

        if (!partial && definition.Name == "Rishadan Dockhand" && definition.OracleText == RishadanDockhandRecipe.Text
            && definition.PrintedManaCost == "{U}" && definition.Types.SequenceEqual(new[] { MagicCardTypes.Creature, "Merfolk" })
            && definition.Stats.Power == 1 && definition.Stats.Toughness == 2)
            return new ActivatedAbility(definition.Id + ":spell", "Cast Rishadan Dockhand",
                new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(0, new[] { MagicColors.Blue })) },
                Array.Empty<ITargetSpec>(), Array.Empty<IEffect>(), definition.OracleText);

        // These lands' instructions belong to their activated abilities, never an ETB/static spell.
        if (PainManaLands.Knows(definition.Name) || definition.Name is "Ancient Tomb" or "City of Brass" or "Rishadan Port" || PrismaticPainlands.Knows(definition.Name)) return null;

        if (ReadNoHandLimitManaArtifact(definition, partial, cost) is { } noHandLimitArtifact)
            return noHandLimitArtifact;

        if (OpponentLandManaSources.ReadSpell(definition, cost) is { } opponentLandManaArtifact)
            return opponentLandManaArtifact;

        if (PrintedCannotBlockCreatures.ReadSpell(definition, cost) is { } printedCannotBlockCreature)
            return printedCannotBlockCreature;

        if (PrintedUnblockableCreatures.ReadSpell(definition, cost) is { } printedUnblockableCreature)
            return printedUnblockableCreature;

        if (PrintedFlyingOnlyBlockers.ReadSpell(definition, cost) is { } flyingOnlyBlocker)
            return flyingOnlyBlocker;

        if (!partial && TryReadBatch22Spell(definition, cost, out var batch22SpellEarly))
            return batch22SpellEarly;

        if (!partial && TryReadBatch37Spell(definition, cost, out var batch37SpellEarly))
            return batch37SpellEarly;

        if (!partial && TryReadBatch38Spell(definition, cost, out var batch38SpellEarly))
            return batch38SpellEarly;

        if (!partial && TryReadBatch39Spell(definition, cost, out var batch39SpellEarly))
            return batch39SpellEarly;

        if (!partial && TryReadBatch40Spell(definition, cost, out var batch40SpellEarly))
            return batch40SpellEarly;

        if (!partial && TryReadBatch41Spell(definition, cost, out var batch41SpellEarly))
            return batch41SpellEarly;

        if (!partial && TryReadBatch42Spell(definition, cost, out var batch42SpellEarly))
            return batch42SpellEarly;

        if (!partial && TryReadBatch43Spell(definition, cost, out var batch43SpellEarly))
            return batch43SpellEarly;

        if (!partial && TryReadBatch44Spell(definition, cost, out var batch44SpellEarly))
            return batch44SpellEarly;

        if (!partial && TryReadBatch45Spell(definition, cost, out var batch45SpellEarly))
            return batch45SpellEarly;

        if (!partial && TryReadBatch46Spell(definition, cost, out var batch46SpellEarly))
            return batch46SpellEarly;

        if (!partial && TryReadBatch47Spell(definition, cost, out var batch47SpellEarly))
            return batch47SpellEarly;

        if (!partial && TryReadBatch48Spell(definition, cost, out var batch48SpellEarly))
            return batch48SpellEarly;

        if (!partial && TryReadBatch49Spell(definition, cost, out var batch49SpellEarly))
            return batch49SpellEarly;

        if (!partial && TryReadBatch50Spell(definition, cost, out var batch50SpellEarly))
            return batch50SpellEarly;

        if (!partial && TryReadBatch51Spell(definition, cost, out var batch51SpellEarly))
            return batch51SpellEarly;

        if (!partial && TryReadBatch52Spell(definition, cost, out var batch52SpellEarly))
            return batch52SpellEarly;

        if (!partial && TryReadBatch53Spell(definition, cost, out var batch53SpellEarly))
            return batch53SpellEarly;

        if (!partial && TryReadBatch54Spell(definition, cost, out var batch54SpellEarly))
            return batch54SpellEarly;

        if (!partial && TryReadBatch55Spell(definition, cost, out var batch55SpellEarly))
            return batch55SpellEarly;

        if (!partial && TryReadBatch56Spell(definition, cost, out var batch56SpellEarly))
            return batch56SpellEarly;

        if (!partial && TryReadBatch57Spell(definition, cost, out var batch57SpellEarly))
            return batch57SpellEarly;

        if (!partial && TryReadBatch58Spell(definition, cost, out var batch58SpellEarly))
            return batch58SpellEarly;

        if (!partial && TryReadBatch23Spell(definition, cost, out var batch23SpellEarly))
            return batch23SpellEarly;

        if (!partial && TryReadRegenerateCreature(definition, cost, out var regenerationRecipe))
            return regenerationRecipe;

        if (!partial && TryReadSingleCreatureGrowthCounter(definition, cost, out var growthCounterRecipe))
            return growthCounterRecipe;

        if (!partial && TryReadGlobalCombatPrevention(definition, cost, out var globalCombatPreventionRecipe))
            return globalCombatPreventionRecipe;

        if (!partial && TryReadBattlefieldTypeCountLife(definition, cost, out var battlefieldTypeCountLifeRecipe))
            return battlefieldTypeCountLifeRecipe;

        if (!partial && TryReadGraveyardCreatureLife(definition, cost, out var graveyardCreatureLifeRecipe))
            return graveyardCreatureLifeRecipe;

        if (!partial && TryReadCountLifeGain(definition, cost, out var countLifeGainRecipe))
            return countLifeGainRecipe;

        if (!partial && TryReadGlobalStatReduction(definition, cost, out var globalStatRecipe))
            return globalStatRecipe;

        if (!partial && TryReadOpponentStatReduction(definition, cost, out var opponentStatRecipe))
            return opponentStatRecipe;

        if (!partial && TryReadControlledCreatureUntap(definition, cost, out var controlledUntapRecipe))
            return controlledUntapRecipe;

        if (!partial && TryReadControlledStatKeyword(definition, cost, out var controlledStatKeywordRecipe))
            return controlledStatKeywordRecipe;

        if (!partial && TryReadControlledCreatureBoost(definition, cost, out var controlledBoostRecipe))
            return controlledBoostRecipe;

        if (!partial && TryReadExileControllerLife(definition, cost, out var exileLifeRecipe))
            return exileLifeRecipe;

        if (!partial && TryReadPowerLimitedExileLife(definition, cost, out var limitedExileLifeRecipe))
            return limitedExileLifeRecipe;

        if (!partial && TryReadArtifactValueDestructionLifeGain(definition, cost, out var artifactValueLifeRecipe))
            return artifactValueLifeRecipe;

        if (!partial && TryReadRestrictedDestructionScry(definition, cost, out var destructionScryRecipe))
            return destructionScryRecipe;

        if (!partial && TryReadPowerLimitedCreatureDestruction(definition, cost, out var powerDestructionRecipe))
            return powerDestructionRecipe;

        if (!partial && TryReadTappedCreatureDestruction(definition, cost, out var tappedDestructionRecipe))
            return tappedDestructionRecipe;

        if (!partial && TryReadAttackingCreatureDestruction(definition, cost, out var attackingDestructionRecipe))
            return attackingDestructionRecipe;

        if (!partial && TryReadDamagedCreatureCantrip(definition, cost, out var damagedCreatureRecipe))
            return damagedCreatureRecipe;

        if (!partial && TryReadCombatCreatureDamage(definition, cost, out var combatCreatureDamageRecipe))
            return combatCreatureDamageRecipe;

        if (!partial && TryReadCreatureDamageFixedLife(definition, cost, out var creatureDamageFixedLifeRecipe))
            return creatureDamageFixedLifeRecipe;

        if (!partial && TryReadDividedDamage(definition, cost, out var dividedDamageRecipe))
            return dividedDamageRecipe;

        if (!partial && TryReadHandPickDiscard(definition, cost, out var handPickRecipe))
            return handPickRecipe;

        if (!partial && TryReadTapCantrip(definition, cost, out var tapCantripRecipe))
            return tapCantripRecipe;

        if (!partial && TryReadDamageCantrip(definition, cost, out var damageCantripRecipe))
            return damageCantripRecipe;

        if (!partial && TryReadTypedPermanentSweep(definition, cost, out var typedSweepRecipe))
            return typedSweepRecipe;

        if (!partial && TryReadFlyingCreatureDestruction(definition, cost, out var flyingDestructionRecipe))
            return flyingDestructionRecipe;

        if (!partial && TryReadCreatureUnionDestruction(definition, cost, out var creatureUnionRecipe))
            return creatureUnionRecipe;

        if (!partial && TryReadTypeRestrictedDestruction(definition, cost, out var typeDestructionRecipe))
            return typeDestructionRecipe;

        if (!partial && TryReadColoredPermanentExile(definition, cost, out var coloredPermanentExileRecipe))
            return coloredPermanentExileRecipe;

        if (!partial && TryReadNonlandPermanentExile(definition, cost, out var nonlandPermanentExileRecipe))
            return nonlandPermanentExileRecipe;

        if (!partial && TryReadCannotBlockCantrip(definition, cost, out var cannotBlockRecipe))
            return cannotBlockRecipe;

        if (!partial && TryReadControlledCreatureKeyword(definition, cost, out var controlledKeywordRecipe))
            return controlledKeywordRecipe;

        if (!partial && TryReadFirstStrikeTrick(definition, cost, out var firstStrikeTrickRecipe))
            return firstStrikeTrickRecipe;

        if (!partial && TryReadProtectionReachTrick(definition, cost, out var protectionReachRecipe))
            return protectionReachRecipe;

        if (!partial && TryReadTargetedTemporarySpell(definition, cost, out var targetedRecipe))
            return targetedRecipe;

        if (!partial && TryReadBounceCantrip(definition, cost, out var bounceRecipe))
            return bounceRecipe;

        if (!partial && TryReadCreatureBounceScry(definition, cost, out var bounceScryRecipe))
            return bounceScryRecipe;

        if (!partial && TryReadCreatureLibraryTop(definition, cost, out var libraryTopRecipe))
            return libraryTopRecipe;

        if (!partial && TryReadPermanentLibraryTop(definition, cost, out var permanentLibraryTopRecipe))
            return permanentLibraryTopRecipe;

        if (!partial && TryReadGraveyardCardReturn(definition, cost, out var graveyardCardReturnRecipe))
            return graveyardCardReturnRecipe;

        if (!partial && TryReadGraveyardCreatureReturn(definition, cost, out var graveyardReturnRecipe))
            return graveyardReturnRecipe;

        if (!partial && TryReadLibraryPickBottom(definition, cost, out var libraryPickBottomRecipe))
            return libraryPickBottomRecipe;

        if (!partial && TryReadTargetPowerToughnessLife(definition, cost, out var targetPowerToughnessLifeRecipe))
            return targetPowerToughnessLifeRecipe;

        if (!partial && TryReadTargetedHexproofLife(definition, cost, out var targetedHexproofLifeRecipe))
            return targetedHexproofLifeRecipe;

        if (!partial && TryReadTargetPowerLife(definition, cost, out var targetPowerLifeRecipe))
            return targetPowerLifeRecipe;

        if (!partial && TryReadCreatureCountDraw(definition, cost, out var creatureCountDrawRecipe))
            return creatureCountDrawRecipe;

        if (!partial && TryReadSelfMillTwoDraw(definition, cost, out var selfMillTwoDrawRecipe))
            return selfMillTwoDrawRecipe;

        if (!partial && TryReadSurveilOneDraw(definition, cost, out var surveilOneDrawRecipe))
            return surveilOneDrawRecipe;

        if (!partial && TryReadScryTwoDrawLife(definition, cost, out var scryTwoDrawLifeRecipe))
            return scryTwoDrawLifeRecipe;

        if (!partial && TryReadScryTwoDraw(definition, cost, out var scryTwoDrawRecipe))
            return scryTwoDrawRecipe;

        if (!partial && TryReadDrawScryTwo(definition, cost, out var drawScryTwoRecipe))
            return drawScryTwoRecipe;

        if (!partial && TryReadScryOneDraw(definition, cost, out var scryOneDrawRecipe))
            return scryOneDrawRecipe;

        if (!partial && TryReadEachPlayerDraw(definition, cost, out var eachPlayerDrawRecipe))
            return eachPlayerDrawRecipe;

        if (!partial && TryReadCounterLifeDrain(definition, cost, out var counterLifeDrainRecipe))
            return counterLifeDrainRecipe;

        if (!partial && TryReadCounterCasterLife(definition, cost, out var counterCasterLifeRecipe))
            return counterCasterLifeRecipe;

        if (!partial && TryReadCounterCantrip(definition, cost, out var counterRecipe))
            return counterRecipe;

        if (!partial && TryReadCounterBothPlayersDraw(definition, cost, out var counterBothDrawRecipe))
            return counterBothDrawRecipe;

        if (!partial && TryReadCounterControllerLifeLoss(definition, cost, out var counterControllerLossRecipe))
            return counterControllerLossRecipe;

        if (!partial && TryReadTargetLifeDraw(definition, cost, out var targetLifeDrawRecipe))
            return targetLifeDrawRecipe;

        if (!partial && TryReadTargetPlayerLife(definition, cost, out var targetPlayerLifeRecipe))
            return targetPlayerLifeRecipe;

        if (!partial && TryReadTargetPlayerDrain(definition, cost, out var targetPlayerDrainRecipe))
            return targetPlayerDrainRecipe;

        if (!partial && TryReadOtherPlayerDamageGain(definition, cost, out var otherPlayerDamageGainRecipe))
            return otherPlayerDamageGainRecipe;

        if (!partial && TryReadPlainCreatureSweep(definition, cost, out var creatureSweepRecipe))
            return creatureSweepRecipe;

        if (!partial && TryReadTargetPlayerDraw(definition, cost, out var targetPlayerDrawRecipe))
            return targetPlayerDrawRecipe;

        if (!partial && TryReadLifeGainCantrip(definition, cost, out var lifeGainRecipe))
            return lifeGainRecipe;

        if (!partial && TryReadDrawHandLife(definition, cost, out var drawHandLifeRecipe))
            return drawHandLifeRecipe;

        if (!partial && TryReadDrawDiscard(definition, cost, out var drawDiscardRecipe))
            return drawDiscardRecipe;

        if (!partial && TryReadDiscardHandWheel(definition, cost, out var discardHandWheelRecipe))
            return discardHandWheelRecipe;

        if (!partial && TryReadDrawHandLibraryTop(definition, cost, out var drawHandLibraryTopRecipe))
            return drawHandLibraryTopRecipe;

        if (!partial && TryReadTargetPlayerDiscard(definition, cost, out var targetPlayerDiscardRecipe))
            return targetPlayerDiscardRecipe;

        if (!partial && TryReadTargetPlayerMill(definition, cost, out var targetPlayerMillRecipe))
            return targetPlayerMillRecipe;

        if (!partial && TryReadOtherPlayersDraw(definition, cost, out var otherPlayersDrawRecipe))
            return otherPlayersDrawRecipe;

        if (!partial && TryReadDrawLifeLoss(definition, cost, out var drawLifeLossRecipe))
            return drawLifeLossRecipe;

        if (!partial && TryReadDrawHalfLife(definition, cost, out var drawHalfLifeRecipe))
            return drawHalfLifeRecipe;

        if (!partial && TryReadDrawEachPlayerLifeLoss(definition, cost, out var eachPlayerLifeLossRecipe))
            return eachPlayerLifeLossRecipe;

        // Equipment enters unattached; its continuous bonus is read here, not applied as a buff.
        // Refuse a partial whole-card registration for unsupported Equipment texts.
        if (EquipmentAttachment.IsEquipment(definition))
            return EquipmentAttachment.ReadSpell(definition, cost);

        // This bounded whole-text grant is also the metadata path for its continuous P/T.
        if (AuraAttachment.ReadFlyingSpell(definition, cost) is { } flyingAura)
            return flyingAura;
        if (AuraAttachment.ReadReachSpell(definition, cost) is { } reachAura)
            return reachAura;
        if (AuraAttachment.ReadVigilanceSpell(definition, cost) is { } vigilanceAura)
            return vigilanceAura;
        if (AuraAttachment.ReadHasteSpell(definition, cost) is { } hasteAura)
            return hasteAura;
        if (AuraAttachment.ReadCombatKeywordSpell(definition, cost, staticMetadata: partial) is { } combatKeywordAura)
            return combatKeywordAura;
        if (AuraAttachment.ReadUnblockableSpell(definition, cost, staticMetadata: partial) is { } unblockableAura)
            return unblockableAura;
        if (AuraAttachment.ReadPacificationSpell(definition, cost, staticMetadata: partial) is { } pacificationAura)
            return pacificationAura;
        if (AuraAttachment.ReadAttackOnlySpell(definition, cost, staticMetadata: partial) is { } attackOnlyAura)
            return attackOnlyAura;
        if (AuraAttachment.ReadControllerRestrictionsSpell(definition, cost, staticMetadata: partial) is { } controllerAura)
            return controllerAura;

        // Removing an unsupported enchant clause would make a wrong, targetless Aura look complete.
        // Partial stat inspection is distinct from registration of a runnable spell.
        if (!partial && AuraAttachment.IsAura(definition)
            && AuraAttachment.CreatureEnchantTarget(definition) is null)
            return null;

        // A permanent's text is not a spell. "Flying" on a creature and "{T}: Add {G}." on a land are
        // handled elsewhere, and running them through the spell patterns would give a creature a
        // spell ability that fires when it is cast - which a creature never is.
        //
        // Full land-spell reads remain restricted to standalone static text. ReadPartial extracts
        // separate whole static fields without turning adjacent tap abilities into entry effects.
        if (definition.HasType(MagicCardTypes.Land) && !IsLandStaticRule(definition.OracleText))
            return null;

        // Dedicated whole-program readers above own supported counts, including draw-then-count.
        // Do not let the legacy sentence walk discard a count following an earlier instruction.
        if (!partial && (UnimplementedCountLifeClause().IsMatch(definition.OracleText)
            || UnimplementedGraveyardCreatureLifeClause().IsMatch(definition.OracleText)
            || UnimplementedBattlefieldTypeCountLifeClause().IsMatch(definition.OracleText)))
            return null;

        var paid = cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>());

        var text = definition.OracleText.Trim();
        var effects = new List<IEffect>();
        var targets = new List<ITargetSpec>();
        var rest = text;

        // Ein Satz, der nicht am Anfang steht. "Enchanted creature gets +2/+2" steht in einem
        // eigenen "$"-Feld, hinter "Enchant creature", und die Muster hier sind alle auf den
        // Satzanfang verankert - am Satzanfang gesucht findet dieser Satz nie etwas, und eine Aura
        // mit Stat-Zeile bliebe eine Karte, die auf dem Battlefield liegt und nichts tut.
        //
        // 123 Auren in 43 Decks, und alle drucken "Enchanted creature gets" irgendwo im Text.
        // "If you control a commander, you may cast this spell without paying its mana cost." ist
        // ein Kostensatz und kein Effektsatz. Steht er vor dem Effekt, ist er ein eigenes "$"-Feld
        // und der Musterlauf sieht ihn zuerst - und der Retargeting-Satz dahinter wird nie versucht.
        //
        // Elf Karten in der Testsammlung (12 Deck-Vorkommen) drucken genau diese Reihenfolge. Ohne
        // dieses Entfernen ist Deflecting Swat eine Karte, die nichts tut.
        //
        // Entfernt und nicht nur erkannt: das Feld bleibt im Text, und ein Muster, das es sieht,
        // konsumiert es und der Rest bleibt unberuehrt. Der Musterlauf arbeitet auf `rest`.
        var freeCast = CommanderFreeCast().Match(text);

        // Only the commander condition is one the rules can decide (CommanderFreeCastCondition.Matches); any other condition ("an opponent
        // controls an Island and you control a Mountain") would be kept as text that nothing answers, so the sentence refuses the card.
        if (freeCast.Success && !freeCast.Groups["condition"].Value.Equals("you control a commander", StringComparison.OrdinalIgnoreCase))
            return null;

        if (freeCast.Success)
        {
            effects.Add(new CommanderFreeCastCondition(freeCast.Groups["condition"].Value));

            var at = freeCast.Index;
            rest = (text[..at] + text[(at + freeCast.Length)..])
                .Replace("$$", " ")
                .TrimStart('.', '$', ' ')
                .Trim();
        }

        // Ein Aura-Satz kann eine Zahl tragen, ein Angriffsverbot, ein Blockverbot, oder alle drei.
        // Drei Regeln, drei Pruefstellen: die Zahl beim Statik-Zeitpunkt, das Angriffsverbot bei
        // DeclareAttackers, das Blockverbot bei DeclareBlockers. Sie werden getrennt gelesen,
        // weil sie getrennt gelten - ein Verbot, das beide Schritte sperrt, macht eine Karte
        // unspielbar, statt sie stark zu machen.
        //
        // Gelesen wird der GANZE Satz, nicht der Treffer: das Muster endet am Verbot, und der Rest
        // ("or a planeswalker you control", "except by creatures with defender") steht ausserhalb
        // jeder Gruppe. Ein Leser, der den Treffer bekommt, sieht eine halbe Karte.
        //
        // ALLE Treffer, nicht der erste. "Spectral Grasp" druckt zwei Saetze in zwei "$"-Feldern:
        // "can't attack you or a planeswalker you control" und "can't block creatures with flying".
        // Ein einzelner Match nimmt den ersten, entfernt ihn aus `rest` - und der zweite bleibt als
        // unlesbarer Text uebrig, woran die Schlusspruefung scheitert und die Karte verwirft. Die
        // Karte war vorher spielbar und ist es jetzt nicht mehr, weil sie eine zweite Regel druckt.
        foreach (Match auraStats in EnchantedCreatureStatsOrProhibition().Matches(text))
        {
            var ganzerSatz = SentenceAt(auraStats.Index, text);
            // A keyword list the Aura reading performs is no longer "a grant with no consumer": the
            // rules ask the attachment about each word through KeywordGrants.Consumed. Anything the
            // Aura reading cannot perform still refuses the whole card here.
            if (!partial && UnimplementedAttachedKeywordGrant().IsMatch(ganzerSatz)
                && AuraAttachment.ReadKeywordGrant(definition) is null)
                return null;
            var auraBonus = EnchantedCreatureReader.Read(ganzerSatz);
            var angriffsVerbot = AttackProhibitionEffect.Read(ganzerSatz);
            var blockVerbot = BlockProhibitionEffect.Read(ganzerSatz);

            var goad = Goad.IsThis(ganzerSatz);
            var gelesen1 = auraBonus is not null || angriffsVerbot is not null || blockVerbot is not null || goad;

            if (gelesen1)
            {
                if (auraBonus is not null)
                    effects.Add(new AuraStatBonus(auraBonus.Power, auraBonus.Toughness));

                if (angriffsVerbot is not null)
                    effects.Add(angriffsVerbot);

                if (blockVerbot is not null)
                    effects.Add(blockVerbot);


                // "is goaded" ist ein ZUSTAND auf dem Gast, kein Verbot: er macht das Wesen zu
                // einem, das angreifen MUSS und nicht blockieren DARF, und die zweite Haelfte wird
                // an der Blockererklaerung geprueft. Als statischer Effekt an der Aura haengt er an
                // deren Leben - faellt die Aura, faellt der Goad, was CR 704.5f verlangt.
                if (goad)
                    effects.Add(new GoadedAuraEffect());
                // Der GANZE Satz wird entfernt, nicht der Treffer: sonst bleibt der unlesbare
                // Schwanz stehen ("or a planeswalker you control") und die Karte wird am Rest
                // scheitern, obwohl jede Regel gelesen wurde.
                var von = auraStats.Index;
                var bis = text.IndexOf('$', von);
                rest = (text[..von] + (bis < 0 ? string.Empty : text[bis..]))
                    .TrimStart('.', '$', ' ')
                    .Trim();
            }
        }

        // "Enchant creature" und "Equip <creature>" sind die Anhang-Regel der Aura, kein Resttext.
        //
        // Ohne sie weigert Read sich am Ende, weil noch etwas uebrig ist - und verwirft damit auch
        // den Stat-Bonus, der gerade gelesen wurde. Das ist das fail-closed-Verhalten an der
        // richtigen Stelle und an der falschen: die Regel ist gelesen, es fehlt nur das Wissen, dass
        // eine Aura etwas anhaengt.
        //
        // Der Anhang selbst ist noch nicht ausgefuehrt - die Zielwahl beim Legen kommt als eigenes
        // Stueck. Bis dahin gilt: die Aura liegt auf dem Feld und traegt ihren Bonus, sobald etwas
        // an ihr haengt, und der Audit zaehlt sie als Supported, weil der Text gelesen ist.
        // Der Bonus und die Anhang-Regel sind zwei verschiedene Saetze und werden auch getrennt
        // behandelt: eine Aura, die nur ihren Bonus traegt, ist eine Karte, die haelt, was sie
        // verspricht, und eine Aura ohne Anhang bleibt liegen und wirkt auf niemanden.
        //
        // Der Bonus allein macht die Karte aber nicht vollstaendig lesbar - "has \"Whenever this
        // creature attacks...\"" und "Totem armor" sind eigene Regeln (CR 702.19b fuer die
        // letzte). Bleiben sie im Rest, verweigert Read die Karte, und das ist richtig: eine Karte,
        // die halb gelesen ist, sieht aus wie eine, die funktioniert.
        // CR 303.4a and 702.5a: an Aura's printed "Enchant creature" is the target its spell
        // requires, and the value that decides where it attaches when it resolves. Read here,
        // before the attach field is stripped from the text, and only for the exact
        // "Enchant creature" form so an Aura this slice cannot enchant correctly gains no target
        // rather than a wrong one. Added only on the full read: the partial read feeds a
        // permanent's statistics and must not carry a resolution instruction.
        if (!partial && AuraAttachment.CreatureEnchantTarget(definition) is { } enchantTarget)
        {
            targets.Add(enchantTarget);
            effects.Add(new AttachAuraEffect());
        }

        rest = RemoveFields(rest, AuraAttachWord());

        // An Aura's keyword list is consulted by the combat, damage and targeting rules through the
        // same attachment queries an Equipment uses. Here it only has to stop counting as unread text,
        // and a grant that prints no numbers still needs the marker effect the attachment consumers
        // follow, exactly as the Equipment spell registers it.
        if (!partial && AuraAttachment.ReadKeywordGrant(definition) is { } keywordGrant)
        {
            if (!effects.OfType<AuraStatBonus>().Any())
                effects.Add(new AuraStatBonus(keywordGrant.Power, keywordGrant.Toughness));

            rest = string.Join(" ", rest.Split('$').Select(field => field.Trim())
                .Where(field => field.Length > 0 && !AuraAttachment.IsKeywordGrantField(field)));
        }

        // "Exile this Saga" hat kein Ziel, und die Schritte weiter unten erwarten alle eines. Vor
        // ihnen, nicht in ihnen: 33 Kapitel-Anweisungen im Katalog sagen genau das, und jede davon
        // hat die Saga ungelesen gelassen, weil ein Satz ohne Ziel kein Ziel hat.
        //
        // Die Quelle ist nicht das Ziel. "This" ist das Permanent, zu dessen Kapitel der Satz
        // gehoert - zwei Sagas auf dem Feld schicken die richtige, nicht die erste.
        if (ExileThisSaga().IsMatch(rest))
        {
            var m = ExileThisSaga().Match(rest);
            effects.Add(new SagaSelfExileEffect());
            rest = rest[m.Length..].TrimStart(' ', '.').Trim();
        }

        // Each pattern is tried in order and its match is cut off; a whole program repeats the walk until nothing more reads,
        // so every sentence is read by the step for it in the printed order (anchored steps read only the first sentence).
        var clauseEffects = new HashSet<IEffect>(ReferenceEqualityComparer.Instance);
        // Which target slots each sentence's instructions act on (TargetSlots.Bind).
        var windows = new List<(int SlotStart, int SlotCount)>();
        var marks = new List<(int EffectStart, int Window)>();
        if (targets.Count > 0) windows.Add((0, targets.Count));
        marks.Add((0, windows.Count - 1));
        void Mark(int effectStart, int targetStart)
        {
            if (targets.Count > targetStart) windows.Add((targetStart, targets.Count - targetStart));
            marks.Add((effectStart, windows.Count - 1));
        }

        var progress = true;
        while (progress && rest.Length > 0)
        {
            progress = false;
            foreach (var step in Steps())
            {
                var match = step.Pattern.Match(rest);

                if (!match.Success)
                    continue;
                var effectStart = effects.Count;
                var targetStart = targets.Count;
                var restAtStep = rest;

                // An unanchored step ("... deals 3 damage to ...") starts after its subject, which must be the spell itself; a
                // whole sentence in front of it is read first (by its own step, on this or the next walk).
                // (Another step, or the clause-sentence reader, may still read the sentence from its start.)
                if (!partial && !IsOwnSubject(rest[..match.Index], definition))
                    continue;

                if (!step.Apply(definition, match, effects, targets))
                {
                    if (partial) return null;
                    // The step refuses this sentence; another step or the clause-sentence reader may still read it whole.
                    effects.RemoveRange(effectStart, effects.Count - effectStart);
                    targets.RemoveRange(targetStart, targets.Count - targetStart);
                    continue;
                }

                if (!partial)
                {
                    // The rest of the matched sentence must have been read by the step itself: a clause the step did not
                    // read ("... and you gain 3 life", "... and target land you don't control", "... with flying") is part of
                    // what the spell does, and running the spell without it would be a card that looks whole and is wrong.
                    var after = rest[(match.Index + match.Length)..];
                    string clause;
                    if (match.Value.TrimEnd().EndsWith('.'))
                    {
                        clause = string.Empty;
                        rest = after.Trim();
                    }
                    else
                    {
                        var end = SentenceEnd(after);
                        clause = (end < 0 ? after : after[..end]).Trim().TrimEnd('.').Trim();
                        rest = end < 0 ? string.Empty : after[end..].Trim().TrimStart('$').Trim();
                    }
                    if (clause.Length > 0 && !ReadsOwnClause(step.Pattern, clause))
                    {
                        // The step read only the head of the sentence ("Draw two cards, then discard two cards."): the whole
                        // sentence may still be one clause sentence; otherwise the program is not read.
                        effects.RemoveRange(effectStart, effects.Count - effectStart);
                        targets.RemoveRange(targetStart, targets.Count - targetStart);
                        if (match.Index != 0 || ReadClauseSentence(definition, restAtStep) is not { } whole) return null;
                        effects.AddRange(whole.Effects);
                        foreach (var effect in whole.Effects) clauseEffects.Add(effect);
                        Mark(effectStart, targetStart);
                        rest = whole.Remaining;
                        progress = true;
                        break;
                    }
                    Mark(effectStart, targetStart);
                    // "... and you gain 3 life", "... and 2 damage to you", "... and 2 damage to that creature's controller": the
                    // second half of the damage sentence (the step itself read the target and its restriction).
                    if (ReferenceEquals(step.Pattern, DamageTargetPattern()) && TargetSlots.DamageTail().Match(clause) is { Success: true } second)
                    {
                        var tailEffects = effects.Count;
                        var tailTargets = targets.Count;
                        var amount = Number(second.Groups[second.Groups["gain"].Success ? "gain" : "n"].Value);
                        if (amount <= 0) return null;
                        if (second.Groups["gain"].Success) effects.Add(new ChangeLifeEffect(amount));
                        else switch (second.Groups["who"].Value)
                        {
                            case "you":
                                effects.Add(new DamagePlayerEffect(amount));
                                break;
                            default:
                                // "that creature's controller": the damaged creature is a permanent, never a player.
                                if (targets.Count == 0 || targets[^1] is DamageTargetSpec { CreaturesOnly: false } or PlayerTargetSpec) return null;
                                effects.Add(new DamageTargetControllerEffect(amount));
                                break;
                        }
                        Mark(tailEffects, tailTargets);
                    }
                    var followUps = effects.Count;
                    // Sentences a step's handler already performed as part of its one effect: "It can't be regenerated." after a
                    // destroy (DestroyEffect without regeneration), Chaos Warp's reveal, a sweep's "They can't be regenerated.",
                    // Swords to Plowshares' life; a self cost reduction reads every field of the card itself.
                    if (ReferenceEquals(step.Pattern, SelfCostReduction())) rest = string.Empty;
                    // "Its controller gains 2 life." / "loses 2 life." after a single-target destroy or exile: the removed
                    // permanent's controller (ChangeLifeEffect for the target's controller).
                    if ((ReferenceEquals(step.Pattern, DestroyTarget()) || ReferenceEquals(step.Pattern, ExileTarget())) && targets.Count == 1
                        && ControllerLifeFollowUp().Match(rest) is { Success: true } life)
                    {
                        var amount = Number(life.Groups["n"].Value);
                        if (amount <= 0) return null;
                        effects.Add(new ChangeLifeEffect(life.Groups["dir"].Value == "gains" ? amount : -amount, "target controller"));
                        rest = rest[life.Length..].Trim();
                    }
                    // "Its controller draws a card.", "You gain life equal to its converted mana cost.": more about the one removed target.
                    while ((ReferenceEquals(step.Pattern, DestroyTarget()) || ReferenceEquals(step.Pattern, ExileTarget())
                            || ReferenceEquals(step.Pattern, ReturnTarget())) && targets.Count == 1
                        && ReadTargetFollowUp(rest, definition.Name) is { } more)
                    {
                        effects.AddRange(more.Effects);
                        rest = rest[more.Length..].Trim().TrimStart('$').Trim();
                    }
                    foreach (var (owner, sentence) in FollowUpSentences())
                        if (ReferenceEquals(step.Pattern, owner) && rest.StartsWith(sentence, StringComparison.OrdinalIgnoreCase)
                            && (!ReferenceEquals(owner, DestroyTarget()) || effects.Count > 0 && effects[^1] is DestroyEffect { NoRegeneration: true }))
                            rest = rest[sentence.Length..].Trim();
                    Mark(followUps, targets.Count);
                    progress = true;
                    if (rest.Length == 0)
                        break;
                    continue;
                }

                // A clause inside the sentence ("It can't be regenerated", "to its owner's hand") is
                // part of this instruction, not the next one (partial reads only: a static ability's first effect).
                var partialAfter = rest[match.Length..];
                var offset = partialAfter.Length - partialAfter.TrimStart('.').TrimStart().Length;
                var tail = partialAfter[offset..].Trim();

                if (tail.Length == 0)
                {
                    rest = string.Empty;
                    break;
                }

                var partialEnd = SentenceEnd(tail);

                if (partialEnd < 0)
                {
                    rest = string.Empty;
                    break;
                }

                rest = tail[partialEnd..].Trim();

                if (rest.Length == 0)
                    break;
            }
            if (partial) break;
            // No step reads the sentence the walk stands at: an untargeted clause sentence ("Learn.", "Untap up to three lands.").
            if (!progress && rest.Length > 0 && ReadClauseSentence(definition, rest) is { } clauseSentence)
            {
                var clauseStart = effects.Count;
                effects.AddRange(clauseSentence.Effects);
                foreach (var effect in clauseSentence.Effects) clauseEffects.Add(effect);
                Mark(clauseStart, targets.Count);
                rest = clauseSentence.Remaining;
                progress = true;
            }
        }

        if (effects.Count == 0)
            return null;

        if (rest.Length > 0 && !partial)
            return null;

        if (!partial && clauseEffects.Count > 0 && !AsksOnlyLast(effects, clauseEffects))
            return null;

        if (!partial && targets.Count > 1)
        {
            if (TargetSlots.Bind(effects, targets, marks, windows) is not { } bound) return null;
            effects = bound;
        }

        return new ActivatedAbility(
            $"{definition.Id}:spell",
            $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(paid) },
            targets,
            effects,
            definition.OracleText);
    }

    /// <summary>
    /// Where the rest of this sentence ends, or -1 when the sentence runs to the end of the text.
    /// </summary>
    /// <remarks>
    /// A full stop that is not inside an abbreviation or a number. "1. Damage 3" and "Mr. Smith" both
    /// contain one, and treating those as sentence ends would split a card's text in the middle of an
    /// instruction and then refuse it - which is the safe direction to fail, but still a card that
    /// could have worked.
    /// </remarks>
    /// <summary>
    /// Takes the "Enchant creature" and "Equip &lt;what&gt;" fields out of a permanent's text.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Whole fields only, never a part of one. These are the Aura's and Equipment's attach rules, and
    /// cutting a sentence in half would leave text that looks unreadable and is not - which is how a
    /// card becomes "unimplemented" for a phrase that was never a rule.
    /// </para>
    /// <para>
    /// A field is only taken when the whole field is that phrase. "Enchant creature" alone goes;
    /// "Enchanted creature gets +2/+2" does not, because it is a rule and not an attachment.
    /// </para>
    /// </remarks>
    private static string RemoveFields(string text, Regex attachWord) =>
        string.Join(
            " ",
            text.Split('$')
                .Select(field => field.Trim())
                .Where(field => field.Length > 0 && !attachWord.IsMatch(field)));

    /// <summary>"Enchant creature", "Enchant artifact or creature", "Equip creature" and kin.</summary>
    [GeneratedRegex(
        @"^(?:Enchant|Attach|Equip)\s+(?:\w+\s+)*(?:creature|permanent|artifact|enchantment|land|planeswalker|aura|equipment)(?:\s+or\s+(?:\w+\s+)*\w+)?$",
        RegexOptions.IgnoreCase)]
    private static partial Regex AuraAttachWord();

    // The subject in front of an unanchored step: none, or the spell's own name (its short name for a legendary spell).
    // Neutral lines in front ("Devoid", "This spell can't be countered."), an activation cost ("{T}: ") and a trigger head
    // ("When ~ enters, ") may stand before the subject.
    private static bool IsOwnSubject(string prefix, CardDefinition definition)
    {
        var subject = prefix.Trim();
        if (subject.Length == 0) return true;
        foreach (var bullet in new[] { "* ", "• ", "- ", "— " })
            if (subject.StartsWith(bullet, StringComparison.Ordinal)) subject = subject[bullet.Length..].Trim();
        if (subject.Length == 0 || subject is "*" or "•") return true;
        foreach (var neutral in new[] { "Devoid (This card has no color.)", "Devoid", "This spell can't be countered.", definition.Name + " is colorless." })
            if (subject.StartsWith(neutral + " ", StringComparison.Ordinal)) subject = subject[neutral.Length..].Trim();
        // A trigger head ("When ..., ~ deals ...") is an ability's condition; on an instant or sorcery it is a triggered ability
        // of the card (Guerrilla Tactics' discard trigger), never part of what the spell does when it resolves.
        var head = OwnSubjectHead().Match(subject);
        if (head.Success && head.Length > 0 && TriggerHead().IsMatch(head.Value)
            && (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))) return false;
        subject = OwnSubjectHead().Replace(subject, string.Empty).Trim();
        return subject.Length == 0 || subject == definition.Name || subject is "This spell" or "this spell" or "it" or "It" or "this creature" or "This creature"
            // A permanent names itself by its type in current wording ("This artifact deals 1 damage to you.").
            or "This artifact" or "This land" or "This enchantment" or "This Equipment" or "This Vehicle" or "This permanent" or "This Aura"
            || definition.Name.Contains(',') && subject == definition.Name[..definition.Name.IndexOf(',')]
            // A body read without its card (ReadBody: Saga chapters, other abilities) names its source by a name of its own.
            || definition.Id == "saga:chapter" && BodySourceName().IsMatch(subject);
    }

    [GeneratedRegex(@"\A(?:[^:""]*\{[^}]+\}[^:""]*:\s*)?(?:(?:When|Whenever|At) [^,""]+,\s*)?", RegexOptions.CultureInvariant)]
    private static partial Regex OwnSubjectHead();

    [GeneratedRegex(@"(?:\A|:\s*)(?:When|Whenever|At) ", RegexOptions.CultureInvariant)]
    private static partial Regex TriggerHead();

    [GeneratedRegex(@"\A[A-Z][\w'\-]*(?:,? [A-Za-z][\w'\-]*)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex BodySourceName();

    [GeneratedRegex(@"\AIts controller (?<dir>gains|loses) (?<n>\d+|a|an|one|two|three|four|five|six) life\.", RegexOptions.CultureInvariant)]
    private static partial Regex ControllerLifeFollowUp();

    [GeneratedRegex(@"\AReturn target spell to its owner's hand\.", RegexOptions.CultureInvariant)]
    private static partial Regex ReturnSpellToHand();

    private static IEnumerable<(Regex Owner, string Sentence)> FollowUpSentences()
    {
        yield return (DestroyTarget(), "It can't be regenerated.");
        yield return (DestroyTarget(), "A creature destroyed this way can't be regenerated.");
        yield return (ChaosWarp(), "If it's a permanent card, they put it onto the battlefield.");
        yield return (SweepCreaturesPattern(), "They can't be regenerated.");
        yield return (ExileTarget(), "Its controller gains life equal to its power.");
    }

    // Steps whose handler reads (or refuses) the rest of their own sentence itself.
    private static bool ReadsOwnClause(Regex pattern, string clause) =>
        ReferenceEquals(pattern, CounterTarget()) || ReferenceEquals(pattern, ReturnTarget()) || ReferenceEquals(pattern, DamageTargetPattern())
        // A prevention shield lasts "this turn" (PreventDamageUntilEndOfTurnEffect).
        || ReferenceEquals(pattern, PreventDamage()) && clause == "this turn";

    // The index just after the last sentence end in the text (0 when there is none).
    private static int LastSentenceEnd(string text)
    {
        var last = 0;
        for (var at = 0; at < text.Length;)
        {
            var end = SentenceEnd(text[at..]);
            if (end < 0) break;
            last = at + end;
            at = last;
        }
        return last;
    }

    private static int SentenceEnd(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != '.')
                continue;

            var before = i > 0 ? text[i - 1] : '\0';
            var after = i + 1 < text.Length ? text[i + 1] : ' ';

            // "3." and "Mr." are not sentence ends: a digit or a lowercase letter before the stop
            // means the dot belongs to the token.
            if (char.IsDigit(before))
                continue;

            if (char.IsWhiteSpace(after) || after == '$')
                return i + 1;
        }

        return -1;
    }

        /// <summary>
    /// Whether a stack item is a spell of the kind a counter's qualifier names.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The stack entry identifies the card, and current rule characteristics select its stack face,
    /// so "noncreature spell" is a lookup rather than a guess. It also checks that the item is a
    /// spell at all: an activated ability on the stack is not a creature spell, and counting a
    /// creature's activated ability as a "creature spell" is a filter that matches the wrong thing
    /// for the wrong reason.
    /// </para>
    /// <para>
    /// A card whose source has left the game - exiled, blinked - is not a legal target, because
    /// "counter target noncreature spell" names something on the stack and the thing on the stack is
    /// no longer identifiable as a spell. Returning false is the honest answer; guessing from the
    /// description text would be a card that counters a spell it never saw.
    /// </para>
    /// </remarks>
    private static Func<MatchState, StackEntry, bool> SpellTypeFilter(string qualifier)
    {
        return (state, entry) =>
        {
            // "Counter target noncreature spell" names a spell, and an activated ability is not one
            // (CR 608.2b against 608.3). Reading a creature's "1" ability as a creature spell would
            // be a filter that matches the wrong thing for the wrong reason.
            if (entry.Kind != StackItemKind.Spell)
                return false;

            if (MagicRules.StackSpellTypes(state, entry) is not { } types)
                return false;

            var isCreature = types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase);
            var isLand = types.Contains(MagicCardTypes.Land, StringComparer.OrdinalIgnoreCase);

            return qualifier switch
            {
                "noncreature" => !isCreature,
                "creature" => isCreature,
                "nonland" => !isLand,
                "land" => isLand,
                "instant" => types.Contains(MagicCardTypes.Instant, StringComparer.OrdinalIgnoreCase),
                "sorcery" => types.Contains(MagicCardTypes.Sorcery, StringComparer.OrdinalIgnoreCase),
                "artifact" => types.Contains(MagicCardTypes.Artifact, StringComparer.OrdinalIgnoreCase),
                "artifact or enchantment" => types.Contains(MagicCardTypes.Artifact, StringComparer.OrdinalIgnoreCase)
                    || types.Contains(MagicCardTypes.Enchantment, StringComparer.OrdinalIgnoreCase),
                "instant or sorcery" => types.Contains(MagicCardTypes.Instant, StringComparer.OrdinalIgnoreCase)
                    || types.Contains(MagicCardTypes.Sorcery, StringComparer.OrdinalIgnoreCase),
                "artifact or creature" => types.Contains(MagicCardTypes.Artifact, StringComparer.OrdinalIgnoreCase) || isCreature,
                "creature or planeswalker" => isCreature || types.Contains(MagicCardTypes.Planeswalker, StringComparer.OrdinalIgnoreCase),
                "creature or sorcery" => isCreature || types.Contains(MagicCardTypes.Sorcery, StringComparer.OrdinalIgnoreCase),
                "enchantment" => types.Contains(MagicCardTypes.Enchantment, StringComparer.OrdinalIgnoreCase),
                _ => true,
            };
        };
    }

    /// <summary>A search filter read out of the printed text, or null when it cannot be read.</summary>
    private sealed record SearchFilter(
        IReadOnlyList<string> Types,
        IReadOnlyList<string> Names,
        IReadOnlyList<string> Colors,
        bool RequireAllTypes = false);

    /// <summary>
    /// Turns one matched search sentence into its effects.
    /// </summary>
    /// <remarks>
    /// Shared by both readers - the spell path in <see cref="Steps"/> and the trigger path in
    /// <see cref="ReadSearch"/> - because a sentence that reads two different ways in two places is a
    /// card that fetches a different thing depending on how it was printed.
    /// </remarks>
    private static bool ApplySearch(Match m, List<IEffect> e)
    {
        var what = m.Groups["what"].Value.Trim();
        var rest = m.Groups["rest"].Value;
        var upTo = m.Groups["count"].Value.StartsWith("up to", StringComparison.OrdinalIgnoreCase);
        // "up to two basic land cards": the number after "up to" (Harrow, Explosive Vegetation find two, not one).
        var count = Number(upTo ? m.Groups["count"].Value["up to".Length..].Trim() : m.Groups["count"].Value);

        if (count == 0)
            count = 1;

        var filter = ReadSearchFilter(what);

        if (filter is null || !SearchTail().IsMatch(rest.Trim()))
            return false;

        // "put one onto the battlefield tapped and the other into your hand" asks for two cards and
        // two different destinations. One search effect carries one destination, so the sentence is
        // read as two searches of one card each. That is not the same as searching for two and
        // splitting them afterwards: a library holding one basic land is allowed to find that one,
        // and the second search then finds nothing and says nothing about it.
        if (rest.Contains("the other into your hand", StringComparison.OrdinalIgnoreCase))
        {
            e.Add(new SearchLibraryEffect(
                1, FetchDestination.Battlefield, tapped: true, optional: true,
                acceptedTypes: filter.Types, acceptedNameSubstrings: filter.Names, requireAllTypes: filter.RequireAllTypes));
            e.Add(new SearchLibraryEffect(
                1, FetchDestination.Hand, optional: true,
                acceptedTypes: filter.Types, acceptedNameSubstrings: filter.Names, requireAllTypes: filter.RequireAllTypes));
            return true;
        }

        // "put that card onto the battlefield tapped" and "put that card into your hand" are two
        // destinations, and they are the difference between a land that can be used twice and one
        // that cannot.
        var toHand = rest.Contains("into your hand", StringComparison.OrdinalIgnoreCase);
        var tapped = rest.Contains("onto the battlefield tapped", StringComparison.OrdinalIgnoreCase);

        e.Add(new SearchLibraryEffect(
            count,
            toHand ? FetchDestination.Hand : FetchDestination.Battlefield,
            tapped,
            optional: upTo,
            acceptedTypes: filter.Types,
            acceptedNameSubstrings: filter.Names,
            acceptedColors: filter.Colors,
            requireAllTypes: filter.RequireAllTypes));
        return true;
    }

    // "sacrifice a permanent": no spell sentence of its own, but a whole instruction with a single word for what is given up.
    private static IEffect? OneSacrifice(CardDefinition owner, string text) =>
        Regex.IsMatch(text.Trim(), @"\Asacrifice (?:a|an|another) [A-Za-z]+\z", RegexOptions.CultureInvariant)
        && ReadPartial(WithOracleText(owner, text.Trim())) is [SacrificeEffect sacrifice] ? sacrifice : null;

    // One instruction inside another ("If you win the flip, ...", "You may ... If you do, ..."): every sentence of it must be read, and
    // it cannot have targets, because the outer instruction announces none.
    private static IEffect? WholeUntargeted(CardDefinition owner, string text)
    {
        var sentence = text.Trim().TrimEnd('.');
        if (sentence.Length == 0 || sentence.Contains('$')) return null;
        return ReadInternal(new CardDefinition
        {
            Id = owner.Id,
            Name = owner.Name,
            OracleText = char.ToUpperInvariant(sentence[0]) + sentence[1..] + ".",
            Types = owner.Types,
        }, partial: false) is { Targets.Count: 0, Effects: { Count: > 0 } read } ? read.Count == 1 ? read[0] : new CompositeEffect(read.ToArray()) : null;
    }

    /// <summary>
    /// Reads a "search your library" sentence wherever it appears, and returns its effects.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Public and shared on purpose. A search can be printed as a spell (Farseek, Demonic Tutor) or as
    /// the body of a trigger (Solemn Simulacrum on entry), and two readers for one sentence is two
    /// chances to disagree about what "a basic land card" means.
    /// </para>
    /// <para>
    /// The sentence does not start at the beginning of the text: "When Solemn Simulacrum enters the
    /// battlefield, you may search your library for a basic land card" prints the search in the
    /// middle. The search is looked for rather than assumed to be at the front, and the text from
    /// there on is what the pattern sees - the same text the spell reader sees.
    /// </para>
    /// </remarks>
    /// <summary>
    /// What could be read from a card whose text is only partly understood.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A separate way in, and the reason it is not simply <see cref="Read"/> relaxed:
    /// <see cref="Read"/> refuses a card with unread text because a spell that runs half its text is
    /// worse than a spell that does nothing - the player cannot tell which they have.
    /// </para>
    /// <para>
    /// A permanent's <em>statistics</em> are not that. Bear Umbra's "+2/+2" is a true statement about
    /// the board whether or not its "has Whenever this creature attacks" is understood, and refusing
    /// the number because of the keyword throws away a rule that is implemented and correct. So the
    /// partial read is offered here, and the caller decides what it is willing to use it for.
    /// </para>
    /// <para>
    /// What it is <em>not</em> good for: making the card playable. The deck audit counts a card as
    /// supported only when everything on it is read, and this does not change that - a Shiny Impetus
    /// whose Treasure trigger is not understood is still a card that does less than its sheet says.
    /// </para>
    /// </remarks>
    public static IReadOnlyList<IEffect> ReadPartial(CardDefinition definition)
    {
        if (AnimateDeadRecipe.Matches(definition)) return AnimateDeadRecipe.ReadStatic(definition);
        if (definition.Name == NevinyrralsDiskRecipe.Name) return [];
        if (FixedDeathTokenRecipe.Knows(definition.Name) || DeathCounterDrawRecipe.Knows(definition.Name)
            || definition.Name is MyrIncubatorRecipe.Name or OriqLoremageRecipe.Name or VileEntomberRecipe.Name or DisciplesOfGixRecipe.Name or VoyagerStaffRecipe.Name
            || SmallCreatureReanimationRecipe.Knows(definition.Name)
            || RaidEntryRecipe.Knows(definition.Name) || OpponentDiscardEntryRecipe.Knows(definition.Name)
            || ArtifactEntryGraveyardDrawRecipe.Knows(definition.Name) || SupplyArtifactRecipe.Knows(definition.Name)
            || ManaConversionArtifactRecipe.Knows(definition.Name) || CreatureControlArtifactRecipe.Knows(definition.Name)
            || DistinctManaArtifactRecipe.Knows(definition.Name)
            || TheHiveRecipe.IsCandidate(definition.Name, definition.SetCode)
            || FoodDrawArtifactRecipe.Knows(definition.Name) || ScrySacrificeArtifactRecipe.Knows(definition.Name)
            || OmenEnchantmentRecipe.Knows(definition.Name)
            || EntryOneDamageRecipe.Knows(definition.Name)
            || EntryCreatureAdjustmentRecipe.Knows(definition.Name)
            || EntryLifeChangeRecipe.Knows(definition.Name)
            || EntryLootRecipe.Knows(definition.Name)
            || EntryRummageRecipe.Knows(definition.Name)
            || EntryExploreRecipe.Knows(definition.Name)
            || EntryOtherCreatureCountersRecipe.Knows(definition.Name)
            || EntryGroupUntapRecipe.Knows(definition.Name)
            || EntryPlayerMillRecipe.Knows(definition.Name)
            || EntrySurveilOneCreatureRecipe.Knows(definition.Name)
            || EntrySeekRecipe.Knows(definition.Name)
            || EntryLifeDrawRecipe.IsCandidate(definition.Name, definition.SetCode)
            || SpellCastGrowthRecipe.Knows(definition.Name) || BattleCryRecipe.Knows(definition.Name) || OptionalCreatureTapRecipe.Knows(definition.Name)
            || definition.Name == AngelicGuardianRecipe.Name)
            return Array.Empty<IEffect>();
        if (FixedEntryTokenRecipe.IsMixedGroup(definition.Name)) return Array.Empty<IEffect>();
        // Mana Crypt has no static effects. Its damage is only the losing branch of its upkeep trigger.
        if (definition.Name == ManaCryptRecipe.Name)
            return Array.Empty<IEffect>();
        if (definition.Name is GoblinBombardmentRecipe.Name or SkirkProspectorRecipe.Name or AttritionRecipe.Name
            or SealOfDoomRecipe.Name or ExecutionersCapsuleRecipe.Name or StrongholdAssassinRecipe.Name or HaywireMiteRecipe.Name
            || GoblinSacrificePumpRecipe.Knows(definition.Name) || CreatureSacrificeCounterRecipe.Knows(definition.Name)
            || GraveyardSacrificeExileRecipe.Knows(definition.Name) || RepeatableGraveyardExileRecipe.Knows(definition.Name))
            return Array.Empty<IEffect>();
        if (definition.Name == PrismaticOmenRecipe.Name)
            return PrismaticOmenRecipe.ReadStatic(definition);
        if (GlobalLandTypeStatics.Read(definition) is { } addedLandTypes) return addedLandTypes;
        if (BloodMoonStatics.IsSource(definition))
            return [new BloodMoonStatics.BloodMoonEffect()];
        if (ConversionStatics.IsSource(definition))
            return [new ConversionStatics.ConversionEffect()];
        if (WinterOrbStatics.IsSource(definition))
            return [new WinterOrbStatics.WinterOrbEffect()];
        if (TorporOrbStatics.IsSource(definition))
            return [new TorporOrbStatics.TorporEffect()];
        if (SmokeStatics.IsSource(definition))
            return [new SmokeStatics.SmokeEffect()];
        if (Soulbond.HasSoulbond(definition))
            return [new Soulbond.SoulbondEffect()];
        if (LivingLandsStatics.IsSource(definition))
            return [new LivingLandsStatics.LivingLandsEffect()];
        if (TitaniaSongStatics.IsSource(definition))
            return [new TitaniaSongStatics.TitaniaSongEffect()];
        if (definition.Name == DryadAdditionalLandRecipe.Name)
            return DryadAdditionalLandRecipe.ReadStatic(definition);
        if (FastbondRecipe.IsCandidate(definition.Name, definition.SetCode))
            return FastbondRecipe.ReadStatic(definition);
        if (StaticLandPlayRecipe.Knows(definition.Name))
            return StaticLandPlayRecipe.ReadStatic(definition);
        if (definition.OracleText.Split('$').Any(line => line.Trim() == "Each creature you control can't be blocked by more than one creature."))
            return [new ControlledCreaturesMaxBlockersEffect(1)];
        if (definition.OracleText.Split('$').Any(line => line.Trim() == "Each creature you control can't be blocked except by two or more creatures."))
            return [new ControlledCreaturesMinBlockersEffect(2)];
        if (definition.HasType(MagicCardTypes.Land))
        {
            // Static metadata is independent of adjacent printed abilities. Match whole fields,
            // not the whole multi-field card or an unconditional prefix of a conditional rule.
            var effects = new List<IEffect>();
            foreach (var field in definition.OracleText.Split('$'))
            {
                if (NoMaximumHandSize().IsMatch(field.Trim()))
                    effects.Add(new NoMaximumHandSizeEffect());
                var match = EachLandIsA().Match(field.Trim());
                if (match.Success && TryLandType(match.Groups["colour"].Value, out var colour))
                    effects.Add(new AddLandTypeEffect(colour));
            }
            return effects;
        }

        // "You may play an additional land on each of your turns." (and the each-player form): static permissions the land-play
        // allowance counts (MagicCardPool.LandPlayAllowance); the other fields are read as before.
        if (MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Contains(" additional land", StringComparison.Ordinal)
            && definition.OracleText.Split('$').Select(LandPlayPermissionLines.Read).OfType<IEffect>().ToArray() is { Length: > 0 } permissions)
        {
            var rest = string.Join("$", definition.OracleText.Split('$').Where(field => LandPlayPermissionLines.Read(field) is null));
            return rest.Trim().Length == 0 ? permissions
                : [.. permissions, .. ReadInternal(WithOracleText(definition, rest), partial: true)?.Effects ?? []];
        }
        return ReadInternal(definition, partial: true)?.Effects
            ?? (IReadOnlyList<IEffect>)Array.Empty<IEffect>();
    }

    // "Search your library for a Forest card and a Plains card, put them onto the battlefield tapped, then shuffle.": two
    // one-card searches of one sentence (Krosan Verge, Corpse Harvester), read as the singular sentence once per named card.
    [GeneratedRegex(@"\A(?<lead>.*?)(?<s>[Ss])earch your library for (?<a>an? (?:basic )?[A-Z][a-z]+ card) and (?<b>an? (?:basic )?[A-Z][a-z]+ card)(?<reveal>, reveal them,| and reveal them,)?,? (?:and )?put them (?<where>onto the battlefield tapped|onto the battlefield|on the battlefield tapped|into your hand)(?:,? then shuffle(?: your library)?|\. Then shuffle(?: your library)?)\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex TwoCardSearch();

    public static IEffect? ReadSearch(string text)
    {
        if (TwoCardSearch().Match(text.Trim()) is { Success: true, Groups: var two } && two["lead"].Value.Length == 0)
        {
            var where = two["where"].Value.Replace("on the battlefield", "onto the battlefield", StringComparison.Ordinal);
            string Single(string what) => $"{two["s"].Value}earch your library for {what}{(two["reveal"].Success ? ", reveal it," : ",")} put it {where}, then shuffle.";
            return ReadSearch(Single(two["a"].Value)) is EffectComponent first && ReadSearch(Single(two["b"].Value)) is EffectComponent second
                ? new SequentialEffects([first, second]) : null;
        }
        var trimmed = text.Trim();
        var start = trimmed.IndexOf("search your library", StringComparison.OrdinalIgnoreCase);

        if (start < 0)
            return null;

        var match = SearchLibrary().Match(trimmed[start..]);

        if (!match.Success)
            return null;

        var effects = new List<IEffect>();

        if (!ApplySearch(match, effects))
            return null;

        // Cultivate's two-destination form is the only search that yields more than one effect, and
        // returning the first of them would drop the card the player also wanted in hand.
        if (effects.Count == 1)
            return effects[0];

        // Two effects, two destinations, one printed sentence. The order is the printed order: the
        // land arrives before the hand is filled, so a player choosing between two lands is choosing
        // between what goes down and what stays.
        return new SequentialEffects(
            effects.OfType<EffectComponent>().Select(x => (EffectComponent)x).ToArray());
    }

    /// <summary>
    /// Reads what a search is looking for, from the words between "search your library for" and the
    /// "card" that ends the clause.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Four shapes cover the searches in the real decks, and anything else returns null so the card
    /// is left unimplemented rather than fetched with a filter the text does not print:
    /// </para>
    /// <list type="bullet">
    /// <item>"a card" with nothing after it - Demonic Tutor, and its filter is the whole library.</item>
    /// <item>"a card you choose" - the same, said differently.</item>
    /// <item>"a permanent card" - anything that can be put onto the battlefield.</item>
    /// <item>"a basic land card", "a Plains, Island, Swamp, or Mountain card", "a creature card" - a
    /// type, a named list, or both.</item>
    /// </list>
    /// <para>
    /// Null rather than a default of "anything", because "search for an instant card" and "search for
    /// a card" are different cards, and reading both as "any card" is a search that takes something the
    /// text never offered.
    /// </para>
    /// </remarks>
    private static bool IsSourceName(CardDefinition definition, string who)
    {
        var name = who.Trim();
        return name == definition.Name || name == "~" || name is "It" or "it" or "This spell" or "this spell"
            || definition.Name.Contains(',') && name == definition.Name[..definition.Name.IndexOf(',')];
    }

    // Every word of a search filter must be one ReadSearchFilter turns into a test; "a card named X or an Equipment card", "a creature
    // card with mana value 3 or less" or "a nonbasic land card" would otherwise become a looser search than the printed one.
    private static bool EveryFilterWordIsRead(string lower)
    {
        var known = new HashSet<string>(StringComparer.Ordinal) { "a", "an", "card", "cards", "basic", "legendary", "or", "and", "permanent" };
        foreach (var type in CardTypeNames) { known.Add(type.ToLowerInvariant()); known.Add(type.ToLowerInvariant() + "s"); }
        foreach (var basic in MagicBasicLands.All) { known.Add(basic.ToLowerInvariant()); known.Add(basic.ToLowerInvariant() + "s"); }
        var words = System.Text.RegularExpressions.Regex.Replace(lower, @"\s+you choose\z", "");
        return System.Text.RegularExpressions.Regex.Split(words, @"[\s,/]+").Where(word => word.Length > 0).All(known.Contains);
    }

    private static SearchFilter? ReadSearchFilter(string what)
    {
        var text = what.Trim().TrimEnd('.');
        var lower = text.ToLowerInvariant();
        if (!EveryFilterWordIsRead(lower))
            return null;

        // "search for a card" and "search for a card you choose" both mean the whole library - the
        // text after the word "card" says where the card goes, not what it is.
        //
        // The word "card" does not have to come first. "a Forest or Island card" is a search for
        // two named basics, and reading it as "a card, then whatever follows" widened the filter to
        // the whole library - so a fetch land would offer a player a card it never printed. Offering
        // a card the text did not name is worse than refusing the search, which is what the rest of
        // this method does when it meets something it does not know.
        if (System.Text.RegularExpressions.Regex.IsMatch(lower, @"^cards?\b"))
        {
            return lower.Contains("permanent card", StringComparison.Ordinal)
                ? new SearchFilter(PermanentTypes, Array.Empty<string>(), Array.Empty<string>())
                : new SearchFilter(Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>());
        }

        var types = new List<string>();
        var names = new List<string>();

        foreach (var type in CardTypeNames)
        {
            if (lower.Contains(type.ToLowerInvariant(), StringComparison.Ordinal))
                types.Add(type);
        }

        // "a legendary creature card" (Seek the Heart): Legendary is a supertype the card must
        // also carry, so every named type must match, not any one of them.
        var requireAll = lower.Contains("legendary", StringComparison.Ordinal);
        if (requireAll) types.Add("Legendary");

        // "a basic land card" names a type and a word that is not one, and both have to be checked:
        // "a basic land card" is not "a land card", and treating it as one would offer Temple of the
        // Deeps to a search that printed neither.
        if (lower.Contains("basic", StringComparison.Ordinal))
        {
            if (!types.Contains(MagicCardTypes.Land))
                return null;

            names.AddRange(MagicBasicLands.All);
        }

        // A named basic is a name condition, not a colour one: the five basics print no symbol in
        // their cost, so a colour match would find none of them.
        foreach (var basic in MagicBasicLands.All)
        {
            if (lower.Contains(basic.ToLowerInvariant(), StringComparison.Ordinal))
                names.Add(basic);
        }

        if (types.Count == 0 && names.Count == 0)
            return null;

        return new SearchFilter(types, names, Array.Empty<string>(), requireAll);
    }

    /// <summary>The types a search will accept when it says "a permanent card".</summary>
    private static readonly string[] PermanentTypes =
    {
        MagicCardTypes.Creature, MagicCardTypes.Land, MagicCardTypes.Artifact,
        MagicCardTypes.Enchantment, MagicCardTypes.Planeswalker,
    };

    /// <summary>The card types a search filter can name, longest first so "planeswalker" is not read as "walker".</summary>
    private static readonly string[] CardTypeNames =
    {
        MagicCardTypes.Planeswalker, MagicCardTypes.Creature, MagicCardTypes.Artifact,
        MagicCardTypes.Enchantment, MagicCardTypes.Instant, MagicCardTypes.Sorcery,
        MagicCardTypes.Land,
    };

    private static IEnumerable<(Regex Pattern, Func<CardDefinition, Match, List<IEffect>, List<ITargetSpec>, bool> Apply)> Steps()
    {
        yield return (FlashPermissionStep(), (d, m, e, t) =>
        {
            if (FlashPermissions.TryParseFilter(m.Groups["what"].Value) is not { } filter) return false;
            e.Add(new GrantFlashPermissionEffect(filter));
            return true;
        });
        // Vor allen anderen Schritten: ein Token hat kein Ziel, und die Schritte unten erwarten
        // alle eines. Und es ist eine ganze Zeile, kein Praefix - "create a tapped 1/1 ..." ist eine
        // Anweisung, kein Praefix, an dem man die Haelfte abtrennen koennte.
        yield return (TokenSentenceHead(), (d, m, e, t) =>
        {
            // Die "where X is"-Klausel steht im Feld nach der Anweisung, mit "$" getrennt. Sie wird
            // mitgegeben, weil der Wert von X nicht auf der Karte steht, sondern in diesem Satz -
            // und ohne sie ist "create X Treasure tokens" eine Karte, die eine unbekannte Zahl
            // Token erzeugen soll.
            if (TokenSentence.Read(m.Value, WhereClauseOf(m.Value)) is not { } token)
            {
                // "Create a ... token, then creatures you control get +1/+0 and gain haste until end
                // of turn." (Kavaron): the token sentence ends at ", then"; the rest is one group
                // instruction (SubjectGroup), read only whole.
                var thenAt = m.Value.IndexOf(", then ", StringComparison.Ordinal);
                if (thenAt > 0
                    && TokenSentence.Read(m.Value[..thenAt], WhereClauseOf(m.Value)) is { } thenToken
                    && SubjectGroup.Read(m.Value[(thenAt + ", then ".Length)..].Trim().TrimEnd('.')) is { } thenGroup)
                {
                    e.Add(thenToken);
                    e.Add(thenGroup);
                    return true;
                }
                return false;
            }

            e.Add(token);
            return true;
        });

        // A search is the sentence that runs through the most cards in the real decks: Farseek,
        // Demonic Tutor, Cultivate, Rampant Growth, Solemn Simulacrum. The filter is read from the
        // text so a filter the engine cannot express is refused rather than quietly widened to "any
        // card" - fetching a card the text never named is worse than not fetching.
        yield return (SearchLibrary(), (d, m, e, t) => ApplySearch(m, e));

        yield return (DrawCards(), (d, m, e, t) =>
        {
            var n = Number(m.Groups["count"].Value);

            if (n == 0)
                return false;

            e.Add(new DrawCardsEffect(n));
            return true;
        });

        yield return (DestroySameName(), (d, m, e, t) =>
        {
            var what = m.Groups["what"].Value.ToLowerInvariant();
            var plural = m.Groups["plural"].Value.ToLowerInvariant();
            if ((what, plural) is not ("artifact", "artifacts") and not ("enchantment", "enchantments") and not ("land", "lands"))
                return false;
            if (!string.IsNullOrWhiteSpace(m.Groups["restriction"].Value.Trim().TrimEnd('.'))) return false;
            t.Add(TargetFor(what));
            e.Add(new DestroySameNameEffect());
            return true;
        });

        yield return (DestroyTarget(), (d, m, e, t) =>
        {
            var what = m.Groups["what"].Value.ToLowerInvariant();
            var restriction = m.Groups["restriction"].Value.Trim();
            // A qualified subject ("creature with power 4 or greater", "tapped creature") is read by the
            // shared PermanentSubject grammar; an unparsed qualifier refuses the spell outright.
            var subjectWhat = what is "artifact or enchantment" or "creature or planeswalker" or "artifact or creature"
                ? null : m.Groups["what"].Value;
            if (subjectWhat is not null && (restriction.Length > 0 || what.Contains(' ')))
            {
                var subject = restriction.Length == 0 ? subjectWhat : $"{subjectWhat} {restriction}";
                if (PermanentSubject.Read(subject) is not { } test) return false;
                t.Add(new TargetSpec($"target {subject}", (state, chooser, id) =>
                    state.Cards.TryGet(id) is { } card && test(state, card, chooser)));
            }
            else
            {
                if (HasUnreadPermanentRemovalRestriction(what, m)) return false;
                t.Add(TargetFor(what));
            }

            // Only the complete printed two-sentence recipe gets the replacement restriction.
            // Additional clauses are owned by their own complete readers, never guessed here.
            // "A creature destroyed this way can't be regenerated." (Damn) says the same as "It can't be regenerated." (CR 701.19c);
            // an Overload field beside it is the overloaded cast of this same program (Overload).
            var own = System.Text.RegularExpressions.Regex.Replace(d.OracleText.Trim(), @"\$Overload \{[^$]*\z", string.Empty).Trim();
            var noRegen = string.Equals(own, $"Destroy target {what}. It can't be regenerated.", StringComparison.OrdinalIgnoreCase)
                || what == "creature" && string.Equals(own, "Destroy target creature. A creature destroyed this way can't be regenerated.", StringComparison.Ordinal);
            if (!noRegen && d.OracleText.Contains("regenerat", StringComparison.OrdinalIgnoreCase)) return false;
            e.Add(new DestroyEffect(noRegen));
            return true;
        });

        yield return (ReturnTarget(), (d, m, e, t) =>
        {
            // The rest of the sentence must be exactly where it goes, with at most a controller restriction on the target:
            // "... you don't control to its owner's hand". Anything else (a second target, "and all other permanents with the
            // same name", a graveyard card) belongs to another reader and is refused here.
            var what = m.Groups["what"].Value.ToLowerInvariant();
            // (Some older rows misprint "it's owner's hand".)
            var restriction = m.Groups["restriction"].Value.Trim().Replace("to it's owner's hand", "to its owner's hand", StringComparison.Ordinal);
            if (what == "creature card" || !restriction.EndsWith("to its owner's hand", StringComparison.OrdinalIgnoreCase)) return false;
            var qualifier = restriction[..^"to its owner's hand".Length].Trim();
            ITargetSpec spec = what switch
            {
                "permanent" => new TargetSpec("target permanent", (state, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }),
                "noncreature permanent" => new TargetSpec("target noncreature permanent", (state, id) =>
                    state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } && !MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)),
                _ => TargetFor(what),
            };
            if (qualifier.Length > 0)
            {
                Func<MatchState, PlayerId, CardInstanceId, bool>? controlled = qualifier switch
                {
                    "you control" => (state, chooser, id) => state.Cards.Get(id).Controller == chooser,
                    "you don't control" => (state, chooser, id) => state.Cards.Get(id).Controller != chooser,
                    "an opponent controls" => (state, chooser, id) => state.Cards.Get(id).Controller != chooser,
                    _ => null,
                };
                if (controlled is null || spec is not TargetSpec inner) return false;
                spec = new TargetSpec($"{inner.Describe()} {qualifier}", (state, chooser, id) => inner.IsLegalTarget(state, id, chooser) && controlled(state, chooser, id));
            }
            t.Add(spec);
            e.Add(new ReturnToHandEffect());
            return true;
        });

        yield return (CounterTarget(), (d, m, e, t) =>
        {
            // Die Bedingung wird jetzt gelesen, wo dieser Zweig sie vorher abgelehnt hat. Damals
            // stand hier, sie sei nicht implementiert - und der Counter verweigerte die ganze Karte,
            // was richtig war: "Counter target spell unless its controller pays {4}" als bedingungsloses
            // "Counter target spell" waere eine Karte, die etwas zerstoert, wofuer niemand bezahlt
            // hat. Drei Woerter im Kommentar, 178 Karten in der Sammlung.
            // Die Bedingung wandert mit in den Effekt statt in eine Variable des Durchlaufs:
            // "Counter target spell unless its controller pays {4}" ist eine bedingte Wirkung, und
            // eine Bedingung, die am Zauber haengt statt an der Wirkung, wird einen Schritt zu
            // frueh gestellt - dort, wo der Stack zwischen Cast und Aufloesen genau das ist, worum
            // es in diesem Spiel geht.
            var rest = ReminderText().Replace(m.Groups["tail"].Value, string.Empty).Trim().TrimEnd('.');
            UnlessPaymentCondition? payment = null;

            if (rest.Length > 0)
            {
                payment = OracleInterpreter.UnlessPaymentOf(rest);

                if (payment is null)
                    return false;
            }

            // "Counter target noncreature spell" narrows the legal targets, and the narrowing belongs
            // in the target spec rather than in the effect: the effect runs after the target is
            // chosen, so a filter there would be a check that arrives too late to protect the choice.
            var qualifier = m.Groups["qualifier"].Value.ToLowerInvariant();
            var what = m.Groups["what"].Value.ToLowerInvariant();

            if (qualifier.Length > 0 && what != "spell")
            {
                // "counter target noncreature ability" is not a card that exists, and guessing which
                // half of it was meant would be a card that counters the wrong thing.
                return false;
            }

            // A null stack filter admits spells AND abilities; an unqualified printed subject still restricts kind.
            t.Add(new StackTargetSpec(
                qualifier.Length > 0 ? $"target {qualifier} {what}" : $"target {what}",
                qualifier.Length > 0 ? SpellTypeFilter(qualifier)
                    : (_, entry) => what switch
                    {
                        "spell" => entry.Kind == StackItemKind.Spell,
                        "spell, activated ability, or triggered ability" => entry.Kind is StackItemKind.Spell or StackItemKind.ActivatedAbility or StackItemKind.TriggeredAbility,
                        "activated or triggered ability" => entry.Kind is StackItemKind.ActivatedAbility or StackItemKind.TriggeredAbility,
                        _ => entry.Kind == StackItemKind.ActivatedAbility,
                    }));
            var counter = new CounterTargetSpellEffect(t.Count - 1);

            // Die Bedingung als Wrapper um den Effekt, nicht als Feld im Effekt. Der Unterschied ist
            // der Zeitpunkt: ein Feld im Counter kann nur im Moment seiner eigenen Aufloesung wirken,
            // und dieser Moment liegt NACH dem Poppen des Stack-Eintrags. Der Wrapper wird von
            // TryOpenPayment vor der Aufloesung gesehen, also kann der Eintrag zurueck auf den Stack
            // und die Frage wirklich offen bleiben.
            e.Add(payment is null ? counter : new UnlessPaymentEffect(payment, counter));
            return true;
        });

        yield return (GrantKeywordsUntilEndOfTurn(), (d, m, e, t) =>
        {
            // "hexproof and indestructible" - the printed list is prose, not a fixed set, so it is
            // split on "and" and each half checked against the keywords the rules actually honour. A
            // keyword nobody implements would grant a word the engine cannot act on.
            var words = m.Groups["keywords"].Value
                .Replace(" and ", " ")
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(w => w.Trim().ToLowerInvariant())
                .ToList();

            // Refused when any word is one the engine cannot honour, not filtered: dropping "phasing"
            // from "trample and phasing" would leave a card that grants trample and looks like it
            // granted both. A card that does nothing is better than one that works and is wrong.
            if (words.Count == 0 || words.Any(w => !GrantableKeywords.Contains(w)))
                return false;

            e.Add(new GrantKeywordUntilEndOfTurnEffect(words.ToArray()));
            return true;
        });

        yield return (GrantCreaturesKeywordsUntilEndOfTurn(), (d, m, e, t) =>
        {
            // The printed list is prose ("flying, vigilance, and double strike"; "protection from all
            // colors" as the five colour protections): every piece must be a keyword the rules honour,
            // refused whole rather than filtered, for the same reason as the permanents grant above.
            if (ParseGrantedKeywords(m.Groups["keywords"].Value) is not { } granted) return false;
            e.Add(new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.ControlledCreatures, 0, granted));
            return true;
        });

        yield return (ControlledCreaturesGet(), (d, m, e, t) =>
        {
            if (!int.TryParse(m.Groups["p"].Value, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var power)
                || !int.TryParse(m.Groups["t"].Value, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var toughness))
                return false;
            e.Add(new ModifyControlledCreatureStatsEffect(power, toughness));
            return true;
        });

        yield return (UntapThoseCreatures(), (d, m, e, t) =>
        {
            e.Add(new UntapAllControlledCreaturesEffect());
            return true;
        });

        yield return (EachPlayerShuffleHandGraveyard(), (d, m, e, t) =>
        {
            e.Add(new ShuffleIntoLibraryEffect(ShuffleIntoLibraryMode.HandsAndGraveyardsThenSeven));
            return true;
        });

        yield return (EachPlayerShuffleGraveyard(), (d, m, e, t) =>
        {
            e.Add(new ShuffleIntoLibraryEffect(ShuffleIntoLibraryMode.EachGraveyard));
            return true;
        });

        yield return (ExileAnyNumberWithMinusCounters(), (d, m, e, t) =>
        {
            var single = new TargetSpec("target creature with a -1/-1 counter", (state, chooser, id) =>
                state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
                && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
                && card.Counters.Any(counter => counter.Type == MagicCounters.MinusOneMinusOne && counter.Amount > 0));
            t.Add(new UpToTargetsSpec(single, int.MaxValue, 0));
            e.Add(new EachTargetEffect(int.MaxValue, [new ExileEffect()]));
            return true;
        });

        // "Enchanted creature gets ..." steht in einem eigenen Feld, hinter "Enchant creature".
        // Gesucht wird deshalb im ganzen Text und nicht am Anfang - genau wie bei Solemn Simulacrum,
        // wo der Suchsatz erst im zweiten Feld steht. Am Satzanfang gesucht findet er hier nie etwas,
        // und die Aura bliebe eine Karte, die auf dem Battlefield liegt und nichts tut.
        // Zwei verschiedene Regeln in einem Satz: die Zahl (AuraStatBonus) und das Verbot
        // (AttackProhibitionEffect). Getrennt, weil sie an verschiedenen Stellen geprueft werden -
        // die Zahl beim Statik-Zeitpunkt, das Verbot bei der Angriffserklaerung - und weil eine
        // Zahl nichts davon weiss und ein Verbot keine Zahl traegt.
        //
        // Der Satz kann auch NUR das Verbot tragen ("Enchanted creature can't be blocked") - dann
        // gibt es keine AuraStatBonus, und das ist kein Fehler, sondern die_card.
        yield return (EnchantedCreatureStatsOrProhibition(), (d, m, e, t) =>
        {
            // m.Value ist der abgeschnittene Treffer ("Enchanted creature gets +2/+2, has
            // intimidate, and can't attack you"), nicht der Satz. Die Leser brauchen aber den
            // Satz: sie pruefen am Ende, ob etwas UNGELESEN uebrig ist, und das Ende ist genau
            // der Teil, an dem "or a planeswalker you control" steht. Der ganze Satz wird
            // uebergeben, nicht der Treffer.
            var ganzerSatz = SentenceAt(m.Index, d.OracleText);
            var gelesen = false;

            if (EnchantedCreatureReader.Read(ganzerSatz) is { } bonus)
            {
                e.Add(new AuraStatBonus(bonus.Power, bonus.Toughness));
                gelesen = true;
            }

            // Zwei Verbote, zwei Validatoren: der Angriff wird bei DeclareAttackers geprueft, der
            // Block bei DeclareBlockers. Sie stehen im selben Satz ("has defender and can't be
            // blocked") und werden getrennt gelesen, weil sie getrennt gelten - ein Blocker, der
            // einen Angriff nicht setzen darf, darf die Blockzuordnung nicht unmoeglich machen.
            if (AttackProhibitionEffect.Read(ganzerSatz) is { } prohibition)
            {
                e.Add(prohibition);
                gelesen = true;
            }

            if (BlockProhibitionEffect.Read(ganzerSatz) is { } blockverbot)
            {
                e.Add(blockverbot);
                gelesen = true;
            }

            return gelesen;
        });

        yield return (GoadThenCannotBlock(), (d, m, e, t) =>
        {
            if (GoadEffect.Read("Goad " + m.Groups["who"].Value) is not { } sweep)
                return false;
            e.Add(sweep.WithBlockUntilNextTurn());
            return true;
        });

        // "Goad target creature", "Goad each creature your opponents control" - der Effekt, der den
        // Zustand erzeugt. Getrennt von "is goaded", das den Zustand an ein bereits vorhandenes
        // Wesen haengt.
        yield return (GoadSentence(), (d, m, e, t) =>
        {
            if (GoadEffect.Read(m.Value) is not { } goad)
                return false;

            if (goad.NeedsTarget)
            {
                var subject = goad.TargetSubject ?? "creature";
                t.Add(subject == "creature"
                    ? TargetFor("creature")
                    : PermanentSubject.Read(subject) is { } test
                        ? new TargetSpec($"target {subject}", (state, chooser, id) =>
                            state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card && test(state, card, chooser))
                        : throw new InvalidOperationException("Unreadable goad target subject: " + subject));
            }
            else if (goad.NeedsPlayerTarget)
                t.Add(new PlayerTargetSpec());

            e.Add(goad);
            return true;
        });

        yield return (ChaosWarp(), (d, m, e, t) =>
        {
            t.Add(TargetFor("permanent"));
            e.Add(new ChaosWarpEffect(t.Count - 1));
            return true;
        });

        yield return (UntapTarget(), (d, m, e, t) =>
        {
            // "attacking creature" narrows the legal targets; the engine's target spec does that, and
            // a card that untaps anything rather than what it printed is a card that reads correctly
            // and breaks a bluff.
            var what = m.Groups["what"].Value.ToLowerInvariant();
            if (what.StartsWith("attacking", StringComparison.Ordinal))
                t.Add(new TargetSpec("attacking creature", IsAttackingOrBlocked));
            else if (PermanentSubject.Read(m.Groups["what"].Value) is { } subjectTest
                && what is "snow permanent" or "snow creature")
                t.Add(new TargetSpec($"target {what}", (state, chooser, id) =>
                    state.Cards.TryGet(id) is { } card && subjectTest(state, card, chooser)));
            else
                t.Add(TargetFor(what));

            // "another" wandert in den Effekt, nicht in den Ziel-Spec: der Spec kennt die
            // Faehigkeit nicht, die fragt, und der Effekt kennt ueber ctx.Resolution.Source,
            // welche Karte es ist.
            e.Add(new UntapTargetEffect(m.Groups["another"].Success));
            return true;
        });

        yield return (PreventDamage(), (d, m, e, t) =>
        {
            var whom = m.Groups["whom"].Value.ToLowerInvariant();
            var hasCount = m.Groups["count"].Success;
            var amount = int.MaxValue;
            if (hasCount)
            {
                amount = Number(m.Groups["count"].Value);
                if (amount == 0)
                    return false;
            }
            if (whom == "you")
            {
                e.Add(new PreventNextDamageToYouEffect(amount));
                return true;
            }
            ITargetSpec? spec = whom switch
            {
                "any target" => MagicTargets.DamageTarget,
                "target player" => new PlayerTargetSpec(),
                "target creature" => MagicTargets.Creature,
                "target creature you control" => MagicTargets.CreatureYouControl,
                "target artifact creature" => new TargetSpec("target artifact creature", (state, chooser, id) =>
                    state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false }
                    && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature) && MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact)),
                "target legendary creature" => new TargetSpec("target legendary creature", (state, chooser, id) =>
                    state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false }
                    && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature) && state.Cards.GetDefinition(id).HasType("Legendary")),
                _ => null,
            };
            if (spec is null) return false;
            t.Add(spec);
            e.Add(hasCount ? new PreventDamageUntilEndOfTurnEffect(amount) : new PreventDamageUntilEndOfTurnEffect());
            return true;
        });

        yield return (EachLandIsA(), (d, m, e, t) =>
        {
            // A static rule, so it goes into the spell's own effect list rather than into a trigger:
            // it applies from the moment it resolves and has no condition, no timing and no cost.
            // The printed word is the land type's name - "Forest", not "{G}" - because this sentence
            // names a land type rather than spending a mana symbol. Mapping a single letter here
            // matched nothing at all: "Forest" is seven characters and the pattern wanted one.
            if (!TryLandType(m.Groups["colour"].Value, out var colour))
                return false;

            e.Add(new AddLandTypeEffect(colour));
            return true;
        });

        yield return (SharedCreatureTypeStat(), (d, m, e, t) =>
        {
            // A static rule about the whole board, and the first one that has to be computed live
            // rather than written onto anything: the number is different for every creature and it
            // changes whenever a creature dies. In 8 of the 82 real decks.
            if (!int.TryParse(m.Groups["amount"].Value,
                    System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var amount)
                || !int.TryParse(m.Groups["amount2"].Value,
                    System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var amount2)
                || amount <= 0 || amount != amount2)
                return false;

            e.Add(new SharedCreatureTypeStatBonus(amount));
            return true;
        });

        yield return (NoMaximumHandSize(), (d, m, e, t) =>
        {
            if (!d.HasType(MagicCardTypes.Artifact) && !d.HasType(MagicCardTypes.Creature)
                && !d.HasType(MagicCardTypes.Enchantment) && !d.HasType(MagicCardTypes.Planeswalker)
                && !d.HasType(MagicCardTypes.Land)) return false;
            e.Add(new NoMaximumHandSizeEffect());
            return true;
        });

        yield return (DamageEachCreaturePattern(), (d, m, e, t) =>
        {
            // "~ deals N damage to each creature [with / without flying] [and each player]"
            // (Breath of Darigaaz's base sentence, read by the kicker-instead path).
            // The subject is the spell itself; a longer lead ("If seven or more cards ..., instead destroy that land and ~") is a
            // condition and another instruction that this step would drop.
            if (m.Groups["who"].Success && !IsSourceName(d, m.Groups["who"].Value)) return false;
            var dealt = Number(m.Groups["count"].Value);
            if (dealt <= 0) return false;
            if (m.Groups["fly"].Success || m.Groups["players"].Success)
            {
                var filter = m.Groups["fly"].Value == " with flying" ? SweepFilter.WithFlying
                    : m.Groups["fly"].Value == " without flying" ? SweepFilter.WithoutFlying : SweepFilter.All;
                e.Add(new SourceDamageSweepEffect(dealt, filter, m.Groups["players"].Success));
            }
            else
            {
                e.Add(new DamageEachCreatureEffect(dealt));
            }
            return true;
        });

        yield return (SelfCostReduction(), (d, m, e, t) =>
        {
            // This bounded reader must consume every field, not certify a prefix of a card.
            var parsed = new List<IEffect>();
            foreach (var rawField in d.OracleText.Split('$'))
            {
                var field = rawField.Trim();
                if (field.Length == 0) continue;
                var reduction = SelfCostReduction().Match(field);
                if (reduction.Success)
                {
                    if (field[reduction.Length..].Trim() is not ("" or ".")
                        || !int.TryParse(reduction.Groups["amount"].Value,
                            System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture,
                            out var amount) || amount <= 0) return false;
                    parsed.Add(new SelfCostReductionEffect(amount));
                    continue;
                }
                var damage = DamageEachCreaturePattern().Match(field);
                if (!damage.Success || field[damage.Length..].Trim() is not ("" or ".")) return false;
                var count = damage.Groups["count"].Value;
                if (char.IsDigit(count[0]) && !int.TryParse(count,
                    System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _)) return false;
                var dealt = Number(count);
                if (damage.Groups["fly"].Success || damage.Groups["players"].Success)
                {
                    // "deals N damage to each creature without flying and each player" (Breath of Darigaaz).
                    var filter = damage.Groups["fly"].Value == " with flying" ? SweepFilter.WithFlying
                        : damage.Groups["fly"].Value == " without flying" ? SweepFilter.WithoutFlying : SweepFilter.All;
                    if (dealt > 0) parsed.Add(new SourceDamageSweepEffect(dealt, filter, damage.Groups["players"].Success));
                }
                else if (dealt > 0) parsed.Add(new DamageEachCreatureEffect(dealt));
            }
            e.AddRange(parsed);
            return true;
        });

        // "You may choose new targets for target spell or ability." - CR 608.10.
        //
        // Der Retargeting-Zweig liest die Karte NICHT selbst, er ruft nur StackTargetSpec auf: der
        // Zaubersatz ist keine Kartenregel, sondern die Aussage, dass es auf dem Stack etwas gibt,
        // was Ziele hat. Der Effekt enthaelt die neuen Ziele, die beim Casten gewaehlt wurden.
        //
        // 374 Karten im gedruckten Katalog erwaehnen Retargeting - von Aethersnatch bis Deflecting
        // Swat. Es ist die am weitesten verbreitete fehlende Stapel-Faehigkeit des Spiels, und sie
        // gehoert an den Stack, nicht in eine Karte.
        // "Lightning Bolt deals 3 damage to any target." - CR 510.1d.
        //
        // <b>VOR dem Stapel-Zweig, und der Grund ist messbar.</b> Die erste Fassung stand
        // irgendwo im Lauf und brach vier Stapel-Tests; diese Stelle ist die einzige, an der ein
        // Schadensmuster vor einem Stapelmuster stehen kann, ohne die Reihenfolge umzubauen. Der
        // Stapel-Zweig liest "Counter target spell", nicht "deals N damage", und die beiden
        // ueberschneiden sich nicht - aber sie stehen in derselben Schrittkette, und die Kette
        // endet beim ersten Treffer.
                // "Target creature gets +2/+2 until end of turn." - CR 701.2.
        //
        // Direkt neben dem Schadenszweig und aus demselben Grund: beide Muster stehen fuer
        // Karten, die ein Ziel nennen, und beide nutzen TargetFor, damit "target creature"
        // nicht auf "irgendein Ziel" verweist.
        // "Tap target permanent" - CR 701.19a, und die Haelfte, die fehlte: "Untap target
        // creature" hatte ein Muster, "Tap target permanent" nicht, obwohl beide Effekte seit
        // Anfang an existieren. 110 Karten drucken es hinter einer Kostenzeile.
        // "Tap target <qualified creature>. It doesn't untap ... for as long as ~ remains tapped."
        // (Ice Floe): the subject is the shared PermanentSubject grammar ("creature without flying
        // that's attacking you"); an unparsed qualifier refuses the sentence outright.
        yield return (FreezeTap(), (d, m, e, t) =>
        {
            if (ReadFreezeTap(m.Value, d.Name) is not { } freeze) return false;
            t.Add(freeze.Spec);
            e.Add(freeze.Effect);
            return true;
        });

        // "Create a token that's a copy of target <subject>(, except it's legendary)." and the
        // "put a token ... onto the battlefield" forms (TokenCopy): a subject the shared grammar
        // cannot read refuses the sentence rather than widening the target set.
        yield return (CopyTokenSentence(), (d, m, e, t) =>
        {
            var sentence = m.Groups["sentence"].Value;
            var clause = char.ToLowerInvariant(sentence[0]) + sentence[1..];
            if (TokenCopy.ReadTarget(clause) is not var (subject, copies, exceptLegendary, artifactInAddition)) return false;
            if (PermanentSubject.Read(subject) is not { } subjectTest) return false;
            t.Add(new TargetSpec($"target {subject}", (state, chooser, id) =>
                state.Cards.TryGet(id) is { } card && subjectTest(state, card, chooser)));
            e.Add(new CreateTokenCopyEffect(true, copies, exceptLegendary, null, artifactInAddition));
            return true;
        });

        yield return (TapTarget(), (d, m, e, t) =>
        {
            var what = m.Groups["what"].Value.ToLowerInvariant();

            // <b>Der Tail wird gelesen, nicht verschluckt.</b> "Tap target creature unless its
            // controller pays 2 life" ist eine bedingte Faehigkeit, und die Bedingung haengt an
            // der Faehigkeit, nicht am Effekt: sie wird beim Aktivieren geprueft, nicht beim
            // Aufloesen. Ein Muster, das bei "Tap target" endet, laesst den Rest als unlesbaren
            // Text stehen - und das heisst nicht "ungefaehr richtig", es heisst, dass die Karte
            // beim Start abgelehnt wird.
            var tail = m.Groups["tail"].Value.Trim().TrimEnd('.');

            e.Add(new TapTargetEffect());
            t.Add(TargetFor(what.Contains("creature") ? "creature"
                : what.Contains("artifact") ? "artifact"
                : "permanent"));

            if (tail.Length > 0)
            {
                // "with flying" und "or untap target" sind keine Bezahlbedingung, und fuer die
                // gibt es noch keinen Leser. Eine Karte, die eine dieser Klauseln verliert,
                // verliert eine Wahl, die niemand getroffen hat - also bleibt sie abgelehnt.
                var bedingung = OracleInterpreter.UnlessPaymentOf(tail);

                if (bedingung is null)
                    return false;

                // Die Bedingung um den Tap herum, nicht danach: "tap unless paid" heisst, dass
                // der Tap nur passiert, wenn nicht bezahlt wurde - und die Reihenfolge hier ist
                // der Unterschied zwischen einer Karte mit einer Wahl und einer, die die Wahl
                // erfindet.
                e.Clear();
                e.Add(new UnlessPaymentEffect(bedingung, new TapTargetEffect()));
            }

            return true;
        });

        // "Add {B}{B}{B}." — one mana per printed symbol, in printed order.
        yield return (AddManaSymbolsLine(), (d, m, e, t) =>
        {
            var colours = new List<MagicColors>();
            foreach (System.Text.RegularExpressions.Match symbol in System.Text.RegularExpressions.Regex.Matches(m.Groups["symbols"].Value, @"\{([WUBRG])\}"))
            {
                var colour = symbol.Groups[1].Value.ToUpperInvariant() switch
                {
                    "W" => MagicColors.White,
                    "U" => MagicColors.Blue,
                    "B" => MagicColors.Black,
                    "R" => MagicColors.Red,
                    "G" => MagicColors.Green,
                    _ => (MagicColors?)null,
                };
                if (colour is null) return false;
                colours.Add(colour.Value);
            }
            if (colours.Count == 0) return false;

            // One colour repeated is a single pool addition with that quantity; mixed symbols stay
            // separate so each contributes exactly one mana of its own colour.
            if (colours.Distinct().Count() == 1) e.Add(new AddManaEffect(colours[0], colours.Count));
            else foreach (var colour in colours) e.Add(new AddManaEffect(colour, 1));

            return true;
        });

        // A whole line that is only the printed blocking restriction admits the card. Multi-ability
        // cards are enforced from the definition by MagicRules.CanBlock, so this stays about
        // admission and never claims a partial text.
        yield return (PrintedRestrictions.CannotBlockLinePattern(), (d, m, e, t) =>
        {
            if (!PrintedRestrictions.IsCannotBlockLine(m.Value, d.Name))
                return false;

            e.Add(new CannotBlockEffect());
            return true;
        });

        // "Sunweb can't block creatures with power 2 or less." — the conditional form, admitted as a
        // marker so the card stops being reported as unread while the rule already applies.
        yield return (PrintedRestrictions.CannotBlockPowerLinePattern(), (d, m, e, t) =>
        {
            var limit = PrintedRestrictions.CannotBlockCreaturesWithPowerAtMost(d.OracleText, d.Name);
            if (limit is null) return false;

            e.Add(new CannotBlockPowerEffect(limit.Value));
            return true;
        });

        // "Stalking Tiger can't be blocked by more than one creature." — the ceiling on how many of
        // the defender's creatures may answer. Admitted as a marker, because the blocking rules read
        // the same sentence off the definition, so the card is neither reported unread nor judged by
        // a second, divergent copy of the rule.
        yield return (PrintedRestrictions.CannotBlockByMoreThanOneLinePattern(), (d, m, e, t) =>
        {
            var ceiling = PrintedRestrictions.CannotBlockByMoreThanOne(d.OracleText, d.Name);
            if (ceiling is null) return false;

            e.Add(new CannotBlockByMoreThanOneEffect(ceiling.Value));
            return true;
        });

        // "Each creature you control can't be blocked by more than one creature." (Familiar Ground,
        // Yuan Shao): a global ceiling on attackers its controller controls.
        yield return (new System.Text.RegularExpressions.Regex(@"\AEach creature you control can't be blocked by more than one creature\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant), (d, m, e, t) =>
        {
            e.Add(new ControlledCreaturesMaxBlockersEffect(1));
            return true;
        });

        // "Each creature you control can't be blocked except by two or more creatures." (Goblin War Drums).
        yield return (new System.Text.RegularExpressions.Regex(@"\AEach creature you control can't be blocked except by two or more creatures\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant), (d, m, e, t) =>
        {
            e.Add(new ControlledCreaturesMinBlockersEffect(2));
            return true;
        });

        yield return (TargetAttackingCreatureGetsStats(), (d, m, e, t) =>
        {
            if (!int.TryParse(m.Groups["power"].Value, out var power)
                || !int.TryParse(m.Groups["toughness"].Value, out var toughness)
                || (power == 0 && toughness == 0))
                return false;

            e.Add(new ModifyStatsEffect(power, toughness, "until end of turn"));
            t.Add(TargetFor("attacking creature"));
            return true;
        });

        yield return (TargetCreatureGetsStats(), (d, m, e, t) =>
        {
            if (!int.TryParse(m.Groups["power"].Value, out var power)
                || !int.TryParse(m.Groups["toughness"].Value, out var toughness)
                || (power == 0 && toughness == 0))
                return false;

            // Und das Schluesselwort, wenn der Satz eines druckt. Ohne diesen Zweig bleibt
            // "and gains trample" als Rest stehen, und ein stehengebliebener Rest verweigert
            // die ganze Karte - die Stat-Aenderung wurde gelesen und dann weggeworfen.
            var satzKeywords = m.Groups["keywords"].Success
                ? m.Groups["keywords"].Value
                    .Replace(" and ", " ")
                    .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Select(w => w.Trim().ToLowerInvariant())
                    .ToList()
                : new List<string>();

            // Ein Wort, das die Engine nicht kennt, verweigert den ganzen Satz - kein Teil davon.
            if (satzKeywords.Any(w => !GrantableKeywords.Contains(w) && w != MagicKeywords.Reach))
                return false;

            if (m.Groups["reachReminder"].Success && !satzKeywords.Contains(MagicKeywords.Reach))
                return false;

            // Reach is certified here only for a whole single-target stat-plus-grant spell.
            // Do not widen the global-permanent reader or silently consume extra clauses.
            if (satzKeywords.Contains(MagicKeywords.Reach)
                && (satzKeywords.Count != 1 || (d.OracleText.Trim() != m.Value && d.OracleText.Trim() != m.Value + ".")))
                return false;

            e.Add(new ModifyStatsEffect(power, toughness, "until end of turn"));
            t.Add(TargetFor("creature"));

            if (satzKeywords.Count > 0)
                e.Add(new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, satzKeywords.ToArray()));

            return true;
        });

        // Beide Wortformen, ein Effekt. Sie stehen VOR dem Zweig fuer "deals N damage to target
        // creature", weil das Zielwort der Unterschied ist und nicht die Menge: "deals 3 damage to
        // you" und "deals 3 damage to target creature" unterscheiden sich an genau einem Wort, und
        // ein Muster, das nur auf die Zahl schaut, liest die erste als die zweite.
        // CR 118: "You may X. If you do, Y." Das Muster nimmt beide Haelften und legt sie als
        // einen MayEffect zusammen - nicht als zwei Effekte hintereinander, denn die zweite
        // Haelfte ist an der Wahl gebunden und nicht an ein Ereignis.
        //
        // Vor allen anderen Zweigen, weil "you may" am Satzanfang steht und ein Muster, das nicht
        // darauf verankert ist, den ganzen Satz als etwas anderes liest. Und das Muster endet
        // fest an "if you do", damit der Zweig nur die Form bekommt, die eine Entscheidung hat -
        // "you may pay {1} and return a land" ist eine Kostenangabe und keine Frage.
        // "Discard a card" und "Target opponent discards two cards" - dieselbe Regel mit einer
        // Zahl und einem optionalen Ziel. Steht vor dem Modal-Zweig, weil "you may discard a
        // card" als Modal gelesen wird und der Modal-Zweig den ganzen Satz nimmt.
        // "Sacrifice a creature", "sacrifice another artifact", "sacrifice target creature" und
        // "sacrifice Illusory Demon" - vier Formen einer Regel, und die haeufigste nennt weder Ziel
        // noch Namen. 4543 Katalogsaetze sind die erste Form.
        //
        // Steht vor dem Discard-Zweig, weil "you may sacrifice a creature. If you do" als Modal
        // gelesen wird und der Modal-Zweig den ganzen Satz nimmt.
        // "Put a card from your hand onto the battlefield" und "put a card from your hand on the
        // bottom of your library" - dieselbe Quelle, zwei Ziele, und der Unterschied ist das ganze
        // Verhalten. Der Zweig steht VOR dem Sacrifice-Zweig, weil "put" kein "sacrifice" beginnt
        // und beide nichts miteinander zu tun haben.
        yield return (PutFromHandPattern(), (d, m, e, t) =>
        {
            // "a creature card" ist ein Filter ueber die eigene Hand, kein Ziel - es gibt nichts
            // auf dem Feld, worauf man zeigen koennte. "target" gibt es in dieser Form nicht.
            var typ = m.Groups["type"].Success ? m.Groups["type"].Value.Trim() : null;

            // Die Gruppe "to" ist "top" oder "bottom", nicht "library" - sie haengt an der Stelle,
            // an der die beiden stehen. Nach "library" zu suchen war immer falsch, und ein Fehler,
            // der nie wahr wird, sieht aus wie ein Feature das man abwarten muss.
            var ziel = m.Groups["to"].Success
                ? FetchDestination.Library
                : FetchDestination.Battlefield;

            // Die Ankunftsbedingungen kommen aus der Gruppe, nicht aus dem Satz. "tapped" steht
            // in einem Kartennamen auch, und ein Wort zu erraten statt zu lesen heisst hier
            // einmal: eine Kreatur die angetappt ankommt und den ganzen Zug nicht benutzt werden kann.
            var ankunft = m.Groups["arrival"].Value;
            var tapped = ankunft.Contains("tapped", StringComparison.OrdinalIgnoreCase);
            var faceDown = ankunft.Contains("face down", StringComparison.OrdinalIgnoreCase);

            e.Add(new PutFromHandEffect(ziel, typ, tapped, !faceDown));

            return true;
        });

        yield return (SacrificePattern(), (d, m, e, t) =>
        {
            // "target creature" ist ein Ziel und geht in die Zielliste - "a creature" ist eine
            // Wahl aus dem eigenen Feld und bleibt im Effekt. Der Unterschied ist, ob die Karte
            // etwas benennt, auf das man zeigen kann.
            // "sacrifice three creatures" opfert DREI. Der Typ-Filter waere "three creatures",
            // und ein Filter, den keine Karte erfuellt, sieht aus wie "nichts zu opfern" - der
            // Spieler wuerde eine Karte bekommen, die weniger kostet als gedruckt.
            //
            // Also wird die Zahl abgelehnt, statt sie zu einem Typ zu machen. Eine abgewiesene
            // Karte ist sichtbar; eine die zu wenig kostet, nicht.
            if (m.Groups["count"].Success)
                return false;

            var istZiel = m.Groups["target"].Success;
            var istAnderes = m.Groups["another"].Success;
            var name = m.Groups["name"].Success ? m.Groups["name"].Value.Trim() : null;
            var typ = m.Groups["type"].Success ? m.Groups["type"].Value.Trim() : null;

            if (istZiel)
            {
                t.Add(TargetFor(typ ?? "permanent"));
                e.Add(new SacrificeEffect());

                return true;
            }

            // "another" heisst nicht-die-Queuelle. Und "target creature" als Ziel geht nicht durch
            // diesen Weg, weil der Typ dort eine Zielanweisung ist und kein Filter.
            e.Add(new SacrificeEffect(typ, name, istAnderes));

            return true;
        });

        yield return (StuporDiscardPattern(), (d, m, e, t) =>
        {
            e.Add(new DiscardAtRandomEffect(1, "opponent"));
            e.Add(new DiscardEffect(1, "opponent"));
            return true;
        });

        yield return (DiscardPattern(), (d, m, e, t) =>
        {
            // "discards two cards": the printed number, a word or digits.
            var menge = m.Groups["count"].Success && m.Groups["count"].Value.Length > 0 ? Number(m.Groups["count"].Value) : 1;

            if (menge <= 0)
                return false;

            // "you discard" meint den Besitzer, und null heisst im Effekt "der Kontrolleur" - das
            // ist genau das, was die Karte sagt, ohne einen zweiten Namen fuer dasselbe.
            //
            // Die anderen drei brauchen eine Abbildung, weil der Effekt kurze Werte nimmt und das
            // Muster die gedruckten Woerter liefert. Ohne sie stuende "target opponent" im Effekt,
            // und die Abfrage nach einem Gegner wuerde ihn nicht finden.
            var wem = m.Groups["whom"].Success
                ? m.Groups["whom"].Value.ToLowerInvariant() switch
                {
                    "you" => null,
                    "target opponent" or "each opponent" => "opponent",
                    "each player" or "a player" => "a player",
                    var w => w,
                }
                : null;

            // "a player" ist nicht "target opponent": die erste Form nennt einen Spieler, den die
            // Karte nicht bestimmt, und sie zu einem festen Gegner zu machen waere eine Karte, die
            // den Falschen trifft. Der Effekt weiss beide und dieser Zweig sagt, welche es ist.
            e.Add(new DiscardEffect(menge, wem));

            return true;
        });

        yield return (MayDoPattern(), (d, m, e, t) =>
        {
            // Both halves are read whole: "discard a card or sacrifice a land", "target creature gets +5/+5 ... Otherwise, ..." or a
            // second sentence behind the first would otherwise be dropped without a word.
            if ((WholeUntargeted(d, m.Groups["may"].Value) ?? OneSacrifice(d, m.Groups["may"].Value)) is not { } was || WholeUntargeted(d, m.Groups["then"].Value) is not { } danach)
                return false;

            e.Add(new MayEffect(was, danach));

            return true;
        });

        yield return (DamagePlayerPattern(), (d, m, e, t) =>
        {
            // A targeted opponent cannot be replaced by the first opponent in a targetless recipe.
            if (m.Groups["whom"].Value.Equals("target opponent", StringComparison.OrdinalIgnoreCase))
                return false;

            var menge = Number(m.Groups["count"].Value);

            if (menge <= 0)
                return false;

            // "each opponent" ist ein eigener Wert und nicht "opponent" mit einem Extra: der
            // Unterschied ist drei Spieler in einem Freifall und einer in einem Duell, und ein
            // Zweig, der den Unterschied nicht kennt, trifft einen statt drei.
            e.Add(new DamagePlayerEffect(menge, DamagePlayerNames.Wem(m.Groups["whom"].Value)));

            return true;
        });

        yield return (TakeDamagePattern(), (d, m, e, t) =>
        {
            var menge = Number(m.Groups["count"].Value);

            if (menge <= 0)
                return false;

            e.Add(new DamagePlayerEffect(menge));

            return true;
        });

        yield return (CoinFlipPattern(), (d, m, e, t) =>
        {
            // Der Schwanz ist der ganze Zweigh: "If you win the flip, Winter Sky deals 1 damage to
            // each creature an opponent controls." Ohne ihn gae es nur Karten, die muenzwerfen und
            // sonst nichts tun - und "Flip a coin." mit leerem Rest ist genau eine solche Karte,
            // die es nicht gibt. Eine Kette, die den Rest nicht liest, meldet sie als unterstuetzt
            // und tut nichts.
            var rest = m.Groups["rest"].Value.Trim().TrimEnd('.');

            // Eine Bedingung, die gar keine nennt, ist keine Bedingung: "Flip a coin." allein ist
            // eine Anweisung ohne Zweig, und ein Gate ohne Inhalt wuerde einen Wurf verbrauchen und
            // danach nichts tun - sichtbar als Logzeile, unsichtbar im Spiel.
            if (rest.Length == 0)
                return false;

            // Zwei Formen, eine Regel. "If you win the flip" und "If it comes up heads" fragen
            // dasselbe, und die eine nennt den Sieg, die andere die Seite. Wer den Sieg nicht
            // ausdrueckt, hat gefragt nach der Seite - und die Seite ist die Bedingung.
            var gewonnen = m.Groups["result"].Success
                ? m.Groups["result"].Value.Equals("win", StringComparison.OrdinalIgnoreCase)
                : m.Groups["side"].Value.Equals("heads", StringComparison.OrdinalIgnoreCase);

            // The other side may be printed behind the first ("If you win the flip, ... If you lose the flip, ..."). Each side has to
            // be read whole and without a target of its own: a branch whose second half is dropped is a different card.
            var other = m.Groups["result"].Success ? gewonnen ? " If you lose the flip, " : " If you win the flip, "
                : gewonnen ? " If it comes up tails, " : " If it comes up heads, ";
            var cut = rest.IndexOf(other, StringComparison.OrdinalIgnoreCase);
            if (Branch(cut < 0 ? rest : rest[..cut]) is not { } first) return false;
            var second = cut < 0 ? null : Branch(rest[(cut + other.Length)..]);
            if (cut >= 0 && second is null) return false;
            e.Add(gewonnen ? new CoinFlipEffect(first, second) : new CoinFlipEffect(second, first));

            IEffect? Branch(string sentence) => WholeUntargeted(d, sentence);

            return true;
        });

        // "Target opponent reveals their hand. You choose a nonland card from it. That player discards that card." (HandPickDiscardEffect)
        yield return (HandPickDiscardStep(), (d, m, e, t) =>
        {
            if (HandPickFilterOf(m.Groups["what"].Value) is not { } filter) return false;
            var opponents = m.Groups["who"].Value == "opponent";
            t.Add(new PlayerTargetSpec(opponentsOnly: opponents));
            e.Add(new HandPickChoiceEffect(filter, opponents));
            return true;
        });

        // "Return target spell to its owner's hand." (not a counter: ReturnSpellToHandEffect).
        yield return (ReturnSpellToHand(), (d, m, e, t) =>
        {
            t.Add(new StackTargetSpec("target spell", (_, entry) => entry is { Kind: StackItemKind.Spell, Countered: false }));
            e.Add(new ReturnSpellToHandEffect());
            return true;
        });

        yield return (DamageTargetPattern(), (d, m, e, t) =>
        {
            // <b>Kein eigener Feld-Durchlauf.</b> Die erste Fassung lief ueber
            // d.OracleText.Split('$') und gab beim ersten passenden Feld true zurueck - damit
            // las die Kette den Rest der Karte nicht, und der Rest ist genau der Teil, der
            // entscheidet, ob eine Karte ueberhaupt spielbar ist. Gemessen: 11.833 Karten wanderten
            // von "unimplementiert" in eine andere Fehlerklasse, und die Zahl der spielbaren
            // Karten blieb exakt gleich. Eine Verschiebung, die als Fortschritt gemeldet wird,
            // ist die schlimmste Form davon.
            //
            // Die Kette schneidet ab, was der Treffer abdeckt, und entscheidet am Rest, ob die
            // Karte gelesen wurde. Dieser Zweig bekommt deshalb den Treffer und tut, was alle
            // anderen auch tun: Menge lesen, Effekt bauen, Ziel nennen, true liefern.
            var dealt = Number(m.Groups["count"].Value);

            // Die Zahl wird gelesen, nie geraten. Ein Verbrennungszauber mit der falschen Menge
            // ist schlimmer als einer, der sich weigert zu loesen: das erste ist ein falsches
            // Spiel, das zweite eine sichtbare Luecke.
            if (dealt <= 0)
                return false;

            var subject = m.Groups[1].Value;
            // "... and you gain 3 life" / "... and 2 damage to target player" is read by the walk (TargetSlots.DamageTail).
            var whole = m.Groups["continuation"].Value.Trim();
            var damageTail = TargetSlots.DamageTail().Match(whole);
            var restriction = damageTail.Success ? whole[..damageTail.Index].Trim() : whole;
            // Explicit player-only/compound subjects still need their own complete recipes.
            if ((!subject.Equals("any target", StringComparison.OrdinalIgnoreCase)
                    && !subject.Equals("target creature", StringComparison.OrdinalIgnoreCase))
                || ExplicitPlayerDamageTarget().IsMatch(restriction))
                return false;
            // The rest of the sentence is the target's restriction: none, or whose creature it is ("target creature you don't
            // control"). Anything else ("and 2 damage to you", "with flying") belongs to another reader.
            // The rest of the sentence: nothing, or whose creature it is ("target creature you don't control"); any other clause
            // ("and you gain 3 life", "and 1 damage to another target", "with flying") is not this step's.
            var continuation = restriction;
            // "target creature or planeswalker" (damage to a planeswalker removes loyalty, MagicRules.TryApplyPermanentDamage).
            var planeswalker = subject.Equals("target creature", StringComparison.OrdinalIgnoreCase)
                && continuation.StartsWith("or planeswalker", StringComparison.Ordinal);
            if (planeswalker) continuation = continuation["or planeswalker".Length..].Trim();
            Func<MatchState, PlayerId, CardInstanceId, bool>? controlled = subject.Equals("target creature", StringComparison.OrdinalIgnoreCase)
                ? continuation switch
                {
                    "" => (_, _, _) => true,
                    "you control" => (state, chooser, id) => state.Cards.Get(id).Controller == chooser,
                    "you don't control" or "an opponent controls" => (state, chooser, id) => state.Cards.Get(id).Controller != chooser,
                    _ => null,
                }
                : null;
            if (continuation.Length > 0 && controlled is null)
                return false;
            if (continuation.Length == 0 && !planeswalker) controlled = null;

            e.Add(new DamageTargetEffect(dealt));
            var damaged = subject.Equals("any target", StringComparison.OrdinalIgnoreCase)
                ? MagicTargets.DamageTarget
                : planeswalker
                    ? new TargetSpec("target creature or planeswalker", (state, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
                        && (MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature) || MagicRules.HasCurrentType(state, id, MagicCardTypes.Planeswalker)))
                    : TargetFor(ZielOderAnyTarget(subject));
            t.Add(controlled is not null && continuation.Length > 0 && damaged is TargetSpec creature
                ? new TargetSpec($"{creature.Describe()} {continuation}", (state, chooser, id) => creature.IsLegalTarget(state, id, chooser) && controlled(state, chooser, id))
                : damaged);

            return true;
        });
        // "Change the target of target spell with a single target." (CR 115.7a): the target must change if another is legal.
        yield return (ChangeTargetPattern(), (d, m, e, t) =>
        {
            var spells = m.Groups["what"].Value != "ability";
            var abilities = m.Groups["what"].Value != "spell";
            t.Add(new StackTargetSpec("target " + m.Groups["what"].Value + " with a single target", (_, entry) => !entry.Countered
                && (entry.Kind == StackItemKind.Spell ? spells : abilities) && ChooseNewTargetsEffect.HasSingleTarget(entry)));
            e.Add(new ChooseNewTargetsEffect(mustChange: true));
            return true;
        });
        yield return (RetargetPattern(), (d, m, e, t) =>
        {
            t.Add(new StackTargetSpec(m.Value.Contains("spell or ability", StringComparison.Ordinal) ? "spell or ability"
                : m.Value.Contains("target spell", StringComparison.Ordinal) ? "spell" : "ability",
                (_, entry) => !entry.Countered && (m.Value.Contains("spell or ability", StringComparison.Ordinal)
                    || (entry.Kind == StackItemKind.Spell) == m.Value.Contains("target spell", StringComparison.Ordinal))));
            // CR 115.7: the new target is chosen while this spell resolves (ChooseNewTargetsEffect asks its controller).
            e.Add(new ChooseNewTargetsEffect(mustChange: false));

            // "If you control a commander, you may cast this spell without paying its mana cost."
            // steht bei Deflecting Swat VOR dem Retargeting, in einem eigenen "$"-Feld, und
            // blockiert den Satz-Walk: der Musterlauf endet, sobald ein Muster nichts mehr findet,
            // und der zweite Satz wird nie versucht. Eine Karte, die sich umleiten laesst und nichts
            // kostet, ist zwei falsche Karten in einer.
            //
            // Die Kommandeur-Kostenbedingung wird weiter oben aus dem Rest entfernt und als
            // eigenes Effekt-Objekt hinzugefuegt. Hier gehoert sie nicht hin: dieser Zweig laeuft auf
            // dem, was vom Free-Cast-Satz uebrig ist, und der Satz steht da nicht mehr.
            return true;
        });

        // "Destroy all creatures." und "Exile all creatures." - dieselbe Regel in zwei Schreibweisen.
        //
        // Das ist die groesste Familie unimplementierter Karten in der Testsammlung: 12 Karten, 24
        // Deck-Vorkommen, alle mit demselben einen Satz. Wrath of God zerstoert, Final Judgment
        // verbannt, und der Unterschied ist der ganze Unterschied zwischen den Karten: Zerstoerung
        // beantworten Indestructible, Praevention und Regeneration, Verbanzung nicht.
        //
        // Die Variante mit Klammern - "Destroy all creatures [with mana value 2 or less]" - ist
        // dieselbe Regel mit einem Filter, und ein Filter ist Daten, keine zweite Regel. Deshalb
        // SweepCreaturesEffect statt zweier Klassen.
        yield return (SweepCreaturesPattern(), (d, m, e, t) =>
        {
            var mode = m.Groups["mode"].Value.StartsWith("Exile", StringComparison.OrdinalIgnoreCase)
                ? BoardSweepMode.Exile
                : BoardSweepMode.Destroy;

            // The bounded family owns its whole text. Never consume an unknown extra clause.
            var printed = d.OracleText.Trim();
            // Rout's cast sentence ("You may cast Rout as though it had flash if you pay {2}
            // more to cast it.") rides on the same text; the flash-pay cast machinery owns it,
            // so the sweep owns the rest of the printed program.
            if (FlashPayCast.HasTrailingFlashPay(printed, d.Name))
                printed = FlashPayCast.WithoutTrailingFlashPay(printed);
            if (FlashPayCast.HasLeadingFlashPay(printed, d.Name))
                printed = FlashPayCast.WithoutLeadingFlashPay(printed);
            var simple = m.Value.Trim() + ".";
            // Decree of Pain closes with the count the sweep just made: "Draw a card for each creature destroyed this way."
            var drawTail = " Draw a card for each creature destroyed this way.";
            var core = printed.EndsWith(drawTail, StringComparison.OrdinalIgnoreCase) ? printed[..^drawTail.Length] : printed;
            var drawEach = core != printed;
            var noRegen = mode == BoardSweepMode.Destroy && string.Equals(core,
                simple + " They can't be regenerated.", StringComparison.OrdinalIgnoreCase);
            if ((!string.Equals(core, simple, StringComparison.OrdinalIgnoreCase) && !noRegen)
                || (m.Groups["each"].Success && (mode != BoardSweepMode.Destroy || !m.Groups["limit"].Success || noRegen || drawEach)))
                return false;

            int? limit = null;

            if (m.Groups["limit"].Success)
            {
                // A malformed or overflowing restriction must never become an unlimited wipe.
                if (!int.TryParse(m.Groups["limit"].Value, out var parsed)) return false;
                limit = parsed;
            }

            e.Add(new SweepCreaturesEffect(mode, limit) { NoRegeneration = noRegen });
            if (drawEach) e.Add(new DrawCardsEffect(new DestroyedThisWayValue()));
            return true;
        });

        yield return (SweepCreaturesToughnessPattern(), (d, m, e, t) =>
        {
            // Own only the whole observed spell, never an unread tail or permanent ability.
            if ((!d.HasType(MagicCardTypes.Instant) && !d.HasType(MagicCardTypes.Sorcery))
                || !string.Equals(d.OracleText.Trim(), m.Value.Trim() + ".", StringComparison.OrdinalIgnoreCase)
                || !int.TryParse(m.Groups["limit"].Value, out var minimum))
                return false;
            e.Add(new SweepCreaturesEffect(BoardSweepMode.Destroy) { ToughnessAtLeast = minimum });
            return true;
        });

        yield return (SweepCreaturesManaValueGreaterPattern(), (d, m, e, t) =>
        {
            // Own only the whole observed spell (or one modal mode of it), never an unread tail.
            if ((!d.HasType(MagicCardTypes.Instant) && !d.HasType(MagicCardTypes.Sorcery))
                || !string.Equals(d.OracleText.Trim(), m.Value.Trim() + ".", StringComparison.OrdinalIgnoreCase)
                || !int.TryParse(m.Groups["limit"].Value, out var minimum))
                return false;
            var mode = m.Groups["mode"].Value.StartsWith("Exile", StringComparison.OrdinalIgnoreCase)
                ? BoardSweepMode.Exile : BoardSweepMode.Destroy;
            e.Add(new SweepCreaturesEffect(mode) { ManaValueAtLeast = minimum });
            return true;
        });

        yield return (SweepCreaturesPowerPattern(), (d, m, e, t) =>
        {
            // Own only the whole observed spell (or one modal mode of it), never an unread tail.
            if ((!d.HasType(MagicCardTypes.Instant) && !d.HasType(MagicCardTypes.Sorcery))
                || !string.Equals(d.OracleText.Trim(), m.Value.Trim() + ".", StringComparison.OrdinalIgnoreCase)
                || !int.TryParse(m.Groups["limit"].Value, out var minimum))
                return false;
            var mode = m.Groups["mode"].Value.StartsWith("Exile", StringComparison.OrdinalIgnoreCase)
                ? BoardSweepMode.Exile : BoardSweepMode.Destroy;
            e.Add(new SweepCreaturesEffect(mode) { PowerAtLeast = minimum });
            return true;
        });

        yield return (ReturnWeakGraveyardCreaturesPattern(), (d, m, e, t) =>
        {
            if ((!d.HasType(MagicCardTypes.Instant) && !d.HasType(MagicCardTypes.Sorcery))
                || !string.Equals(d.OracleText.Trim(), m.Value.Trim(), StringComparison.OrdinalIgnoreCase)
                || !int.TryParse(m.Groups["limit"].Value, out var maximum))
                return false;
            e.Add(new ReturnWeakGraveyardCreaturesEffect(maximum));
            return true;
        });

        yield return (ExileTarget(), (d, m, e, t) =>
        {
            var what = m.Groups["what"].Value.ToLowerInvariant();
            if (HasUnreadPermanentRemovalRestriction(what, m)) return false;
            t.Add(TargetFor(what));
            e.Add(new ExileEffect());

            // "Exile target creature. Its controller gains life equal to its power." is two
            // sentences, and the second one starts with a word no instruction pattern begins with -
            // "Its" - so the sentence walk would drop it as a clause of the exile and the card
            // would exile and pay nothing. It is a second effect, and it is looked for here rather
            // than in the next pass because the next pass is what dropped it.
            if (d.OracleText.Contains("Its controller gains life equal to its power", StringComparison.OrdinalIgnoreCase))
                // "Its controller" is the controller of the creature being exiled, not of the caster.
                e.Add(new ChangeLifeEffect(new TargetPower(t.Count - 1), "target controller"));

            return true;
        });

        yield return (GainLife(), (d, m, e, t) =>
        {
            if (m.Groups["unconsumedLifeQualifier"].Value.TrimStart().StartsWith("for each", StringComparison.OrdinalIgnoreCase))
                return false;
            var n = Number(m.Groups["count"].Value);

            if (n == 0)
                return false;

            e.Add(new ChangeLifeEffect(n));
            return true;
        });

        yield return (OpponentLosesLife(), (d, m, e, t) =>
        {
            var n = Number(m.Groups["count"].Value);

            if (n == 0)
                return false;

            // Negative means "loses": ChangeLifeEffect reads the sign, so a positive amount here
            // would gain the opponent life instead of taking it - the exact opposite of the card.
            e.Add(new ChangeLifeEffect(-n, who: "opponent"));
            return true;
        });

        // "You lose 2 life." after the spell's instruction (Swift End): the caster loses, never a target.
        yield return (YouLoseLife(), (d, m, e, t) =>
        {
            var n = Number(m.Groups["count"].Value);
            if (n == 0)
                return false;
            e.Add(new ChangeLifeEffect(-n));
            return true;
        });

        yield return (VentureSentence(), (d, m, e, t) =>
        {
            e.Add(new VentureIntoDungeonEffect());
            return true;
        });

        // No counter pattern on purpose. "Counter target spell" is 651 of the most frequent spell
        // lines in the file, and almost none of them are a plain counter - "unless its controller
        // pays {4}" is the common form. The engine has no counter effect, so a card that counters
        // would be a card the caster paid for and nothing happened. It is left inert and reported,
        // which is at least honest.
    }

    /// <summary>The target a printed word means, as the rules module already spells it.</summary>
    /// <summary>
    /// The printed target phrase reduced to what <see cref="TargetFor"/> understands.
    /// </summary>
    /// <remarks>
    /// The alternative to a switch with five arms on the raw phrase. "any target" and "target
    /// creature" name different legal target sets, and a burn spell that says "any target" must be
    /// able to hit a creature, a player and a planeswalker - which is what AnyTarget means, and
    /// what a pattern reading only "target" would refuse.
    /// </remarks>
    private static string ZielOderAnyTarget(string gedruckt)
    {
        var klein = gedruckt.ToLowerInvariant();

        if (klein.Contains("creature"))
            return "creature";

        if (klein.Contains("permanent"))
            return "permanent";

        if (klein.Contains("artifact"))
            return "artifact";

        return "any";
    }

    private static ITargetSpec TargetFor(string what) => what switch
    {
        "creature" => MagicTargets.Creature,
        // CR 508.1/115.1: only a creature that is currently attacking can be that target.
        "attacking creature" => new TargetSpec("target attacking creature", (state, chooser, id) =>
            state.Cards.TryGet(id) is { IsAttacking: true } && MagicTargets.Creature.IsLegalTarget(state, id, chooser)),
        "artifact" => PermanentOfType(MagicCardTypes.Artifact),
        "enchantment" => PermanentOfType(MagicCardTypes.Enchantment),
        "land" => PermanentOfType(MagicCardTypes.Land),
        "artifact or enchantment" => MagicTargets.ArtifactOrEnchantment,
        // Current types, as PermanentSubject reads them: a face-down permanent is a creature, never a planeswalker or artifact.
        "creature or planeswalker" => new TargetSpec("target creature or planeswalker", (state, id) =>
            state.Cards.TryGet(id) is { } card && card.Zone.Kind == ZoneKind.Battlefield
            && (card.IsFaceDown || MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
                || MagicRules.HasCurrentType(state, id, MagicCardTypes.Planeswalker))),
        "artifact or creature" => new TargetSpec("target artifact or creature", (state, id) =>
            state.Cards.TryGet(id) is { } card && card.Zone.Kind == ZoneKind.Battlefield
            && (card.IsFaceDown || MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
                || MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact))),
        "nonland permanent" => new TargetSpec("target nonland permanent", (state, id) =>
            state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
            && (card.IsFaceDown || !state.Cards.GetDefinition(id).HasType(MagicCardTypes.Land))),
        "permanent" => MagicTargets.AnyTarget,
        _ => MagicTargets.AnyTarget,
    };

    private static ITargetSpec PermanentOfType(string type) => new TargetSpec(
        $"target {type.ToLowerInvariant()}", (state, id) => state.Cards.Get(id).Zone.Kind == ZoneKind.Battlefield
            && !state.Cards.Get(id).IsFaceDown && state.Cards.GetDefinition(id).HasType(type));

    // Capture without consuming the clause, preserving the existing sentence walk for other domains.
    private static bool HasUnreadPermanentRemovalRestriction(string what, Match match) =>
        what is "creature" or "artifact" or "enchantment" or "artifact or enchantment"
            or "creature or planeswalker" or "artifact or creature"
            && !string.IsNullOrWhiteSpace(match.Groups["restriction"].Value);

    /// <summary>
    /// A printed number as a count, or zero when the word is not one.
    /// </summary>
    /// <remarks>
    /// Zero rather than a default, because "draw two cards" read as "draw one" is a card that quietly
    /// works and is quietly wrong - harder to notice than a card that does nothing, and worse for the
    /// player. The caller refuses the whole spell when it gets zero, so the card stays inert and is
    /// reported instead.
    /// </remarks>
    /// <summary>
    /// The legal targets for "attacking creature" (CR 509.1a).
    /// </summary>
    /// <remarks>
    /// Attacking or already declared a blocker, because a creature that has attacked stays on the
    /// battlefield after combat damage and "untap target attacking creature" is printed on cards that
    /// are used in the combat damage step, when the creature is still marked as attacking.
    /// </remarks>
    private static bool IsAttackingOrBlocked(MatchState state, CardInstanceId id)
    {
        // A blocker is recognised by being named in some attacker's BlockedBy list rather than by a
        // flag of its own, which is how the combat state records it - and how "declared as a blocker"
        // is answered without a second source of truth that could disagree with the first.
        if (state.Cards.Get(id) is { IsAttacking: true } || state.Cards.Get(id) is { HasBeenBlocked: true })
            return true;

        return state.Battlefields.Any(attacker =>
            state.Cards.Get(attacker.Id).BlockedBy.Contains(id));
    }

    /// <summary>
    /// Whether a land's whole printed text is a static rule this reader knows.
    /// </summary>
    /// <remarks>
    /// This is a whole-text spell guard, not the partial battlefield-metadata reader.
    /// Adjacent activated abilities belong to their own execution path, never on-entry resolution.
    /// </remarks>
    private static bool IsLandStaticRule(string text) => EachLandIsA().IsMatch(text.Trim());

    /// <summary>
    /// Maps a printed land type name - "Forest", "Swamp" - to the engine's colour.
    /// </summary>
    /// <remarks>
    /// By name rather than by the mana letter the rest of the file uses. "Each land is a Forest in
    /// addition to its other land types" names a <em>land type</em>, and a land type is a word; the
    /// "{G}" form is a symbol and appears on a mana cost. Reading one as the other produces a rule
    /// that matches nothing.
    /// </remarks>
    private static bool TryLandType(string name, out MagicColors colour)
    {
        switch (name.ToLowerInvariant())
        {
            case "plains": colour = MagicColors.White; return true;
            case "island": colour = MagicColors.Blue; return true;
            case "swamp": colour = MagicColors.Black; return true;
            case "mountain": colour = MagicColors.Red; return true;
            case "forest": colour = MagicColors.Green; return true;
            default: colour = MagicColors.Colorless; return false;
        }
    }

    /// <summary>
    /// Maps a printed mana letter to the engine's colour.
    /// </summary>
    /// <remarks>
    /// "C" is not a colour: it is the any-colour symbol (CR 107.4c), and a card that printed it where
    /// a land type is meant is not one this reader can act on. Returning false leaves the card
    /// refused rather than granting a sixth land type nobody can produce mana for.
    /// </remarks>
    private static bool TryColour(string letter, out MagicColors colour)
    {
        switch (letter.ToUpperInvariant())
        {
            case "W": colour = MagicColors.White; return true;
            case "U": colour = MagicColors.Blue; return true;
            case "B": colour = MagicColors.Black; return true;
            case "R": colour = MagicColors.Red; return true;
            case "G": colour = MagicColors.Green; return true;
            default: colour = MagicColors.Colorless; return false;
        }
    }

    /// <summary>
    /// Keywords a "gains ... until end of turn" sentence may grant.
    /// </summary>
    /// <remarks>
    /// Restricted to the keywords the rules actually honour, so the sentence cannot grant a word the
    /// engine has no use for. Granting one anyway would be a card that reads correctly, does nothing
    /// visible, and looks like the counter worked.
    /// </remarks>
    private static readonly HashSet<string> GrantableKeywords = new(StringComparer.Ordinal)
    {
        MagicKeywords.Hexproof,
        MagicKeywords.Indestructible,
        MagicKeywords.Flying,
        MagicKeywords.Vigilance,
        MagicKeywords.Trample,
        MagicKeywords.FirstStrike,
        MagicKeywords.DoubleStrike,
        MagicKeywords.Deathtouch,
        MagicKeywords.Lifelink,
        MagicKeywords.Haste,
        // CR 702.73a: granted changeling is honoured by CountSubtypePermanents and the chosen-type
        // answer, so the sentence may grant it. A keyword with no consumer stays out of this set.
        MagicKeywords.Changeling,
    };

    /// <summary>The keywords of a "gain ... until end of turn" list, protection expanded to its colour
    /// keywords, or null when any piece is not a keyword the rules honour.</summary>
    private static string[]? ParseGrantedKeywords(string list)
    {
        var keywords = new List<string>();
        foreach (var raw in list.Split([", ", " and "], StringSplitOptions.RemoveEmptyEntries))
        {
            var piece = raw.Trim();
            if (piece.StartsWith("and ", StringComparison.Ordinal)) piece = piece[4..];
            if (piece.StartsWith("protection from ", StringComparison.OrdinalIgnoreCase))
            {
                var what = piece["protection from ".Length..];
                var expanded = ProtectionQuality.ColorKeywords(what) ?? ProtectionQuality.KeywordsOfLine(piece);
                if (expanded is null) return null;
                keywords.AddRange(expanded);
                continue;
            }
            var keyword = piece.ToLowerInvariant();
            if (!GrantableKeywords.Contains(keyword)) return null;
            keywords.Add(keyword);
        }
        return keywords.Count > 0 ? keywords.ToArray() : null;
    }

    public static int Number(string word) => word.ToLowerInvariant() switch
    {
        "a" or "an" or "one" => 1,
        "two" => 2,
        "three" => 3,
        "four" => 4,
        "five" => 5,
        "six" => 6,
        "seven" => 7,
        "eight" => 8,
        "nine" => 9,
        "ten" => 10,
        "eleven" => 11,
        "twelve" => 12,
        "thirteen" => 13,
        "fourteen" => 14,
        "fifteen" => 15,
        "sixteen" => 16,
        "seventeen" => 17,
        "eighteen" => 18,
        "nineteen" => 19,
        "twenty" => 20,
        _ => int.TryParse(word, out var n) ? n : 0,
    };
}


/// <summary>
/// Names the player a card damages, in the words this module's effects take.
/// </summary>
/// <remarks>
/// <b>One place, so the two damage words cannot drift apart.</b> "target opponent" and "each
/// opponent" mean different things at a table of four and the same thing at a table of two, and a
/// card that prints the wrong one is a card that damages the wrong number of people.
/// </remarks>
internal static class DamagePlayerNames
{
    /// <summary>Maps a printed phrase to the value <see cref="DamagePlayerEffect"/> takes.</summary>
    public static string? Wem(string gedruckt) => gedruckt.ToLowerInvariant() switch
    {
        "you" => null,
        "target opponent" => "opponent",
        "each opponent" => "each opponent",
        "each player" => "each player",
        _ => gedruckt,
    };
}
