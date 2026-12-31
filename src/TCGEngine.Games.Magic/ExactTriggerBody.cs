// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// A strict reader for the body of a trigger: one to three clauses joined by " and " or ", then ", each of which must be a
/// known mandatory instruction. Every word has to be accounted for, so "you gain 1 life and draw a card" is two effects and
/// never one, and an unknown clause refuses the whole body instead of being dropped (the shared spell reader drops it).
/// </summary>
internal static partial class ExactTriggerBody
{
    // Marks a copy whose printed text lets its controller choose new targets (stripped sentence, see the copy readings).
    private const string CopyWithNewTargets = " (with new targets)";

    [GeneratedRegex(@"\A(?:you )?draw (?<n>a|one|two|three) cards?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Draw();

    // "search your library for up to X Plains cards, where X is the number of players who control more lands than you. Reveal those cards, put them into your hand, then shuffle your library." (Oreskos Explorer).
    [GeneratedRegex(@"\Asearch your library for up to x (?<kind>[a-z]+) cards, where x is the number of players who control more lands than you\. reveal those cards, put them into your hand, then shuffle(?: your library)?\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex OreskosSearch();

    // "this creature gets +1/+1 until end of turn. if five or more mana was spent to cast that spell, <payoff>" (Opus).
    [GeneratedRegex(@"\Athis creature gets (?<p>[+-]\d+)/(?<t>[+-]\d+) until end of turn\. if five or more mana was spent to cast that spell, (?<payoff>.+)\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex OpusBody();

    // "it deals X damage to each opponent, where X is the number of ..." (The Lord Master of Hell's Starfall).
    [GeneratedRegex(@"\A(?<who>.+?) deals X damage to each opponent, where X is the number of (?<what>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex DamageEachOpponentWhereX();

    // "sacrifice it unless {U} was spent to cast it." (Azorius Herald cycle).
    [GeneratedRegex(@"\Asacrifice (?<who>.+?) unless \{(?<c>[WUBRG])\} was spent to cast it\z", RegexOptions.CultureInvariant)]
    private static partial Regex SacrificeUnlessCastColor();

    // "create a Treasure token for each mana from a Treasure spent to cast it." (Marut).
    [GeneratedRegex(@"\Acreate a Treasure token for each mana from a Treasure spent to cast it\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex CreateTreasurePerTreasureSpent();

    // "The Prima Vista becomes an artifact creature until end of turn." (artifact without a printed P/T in the sentence).
    [GeneratedRegex(@"\A(?<who>.+?) becomes an artifact creature until end of turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex ArtifactCreatureUntilEndOfTurn();

    // "it gains first strike and haste until end of turn" (Jaded Sell-Sword).
    [GeneratedRegex(@"\A(?<who>.+?) gains (?<keywords>[a-z ,]+?) until end of turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex SelfGainsKeywords();

    // "exile the top card of each opponent's library. until end of turn, you may cast spells/nonland cards from among those exiled cards, and you may spend mana as though it were mana of any color to cast those spells" (Nassari / Stolen Strategy).
    [GeneratedRegex(@"\Aexile the top card of each opponent's library\. until end of turn, you may cast (?:spells|nonland cards) from among those exiled cards, and you may spend mana as though it were mana of any color to cast those spells\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex ExileOpponentsTop();

    // "sacrifice it unless you return a non-Lair land you control to its owner's hand" (Karoo cycle).
    [GeneratedRegex(@"\Asacrifice it unless you return an? (?<subject>.+?) to its owner's hand\z", RegexOptions.CultureInvariant)]
    private static partial Regex KarooClause();
    // "you get {E}{E} (two energy counters)." prints its reminder inside the sentence.
    [GeneratedRegex(@" (?:<i>)?\((?:an?|one|two|three|four|five|six|seven|eight) energy counters?\)(?:</i>)?(?=\.)", RegexOptions.CultureInvariant)]
    private static partial Regex EnergyReminder();

    [GeneratedRegex(@"\A(?:(?<who>.+?) gets (?<p>[+-]\d+)/(?<t>[+-]\d+) until end of turn|you gain (?<gain>\d+) life|(?<draw>(?:you )?draw a card)) for each (?<what>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex ForEachBody();

    [GeneratedRegex(@"\Aput (?<n>a|an|one|two|three|four|five|\d+) \+1/\+1 counters? on (?<who>.+?) or create (?<tokens>(?:a|an|one|two|three|four|five|\d+) \d+/\d+ [A-Za-z ]+ tokens?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex CountersOrTokens();

    [GeneratedRegex(@"\Aremove an? (?<kind>fade|time) counter from (?<a>.+?)\. (?:If you can't|(?<last>When the last is removed)), sacrifice (?<b>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex RemoveOrSacrifice();

    [GeneratedRegex(@"\A(?<body>[^,]+), where X is the number of (?<what>[^,]+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex WhereXBody();

    [GeneratedRegex(@"\Ayou may pay (?<e>(?:\{E\})+)\. If you do, (?<rest>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex MayPayEnergy();

    [GeneratedRegex(@"\Ayou may pay (?<n>\w+) life\. If you do, (?<rest>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex MayPayLife();

    [GeneratedRegex(@"\Athat player may pay (?<cost>(?:\{[0-9WUBRG]\})+)\. If they do, untap (?:the|that) creature\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex ThatPlayerPayUntap();

    [GeneratedRegex(@"\Acreate a number of (?<spec>.+?) equal to the number of cards you've drawn this turn\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex NumberOfDrawnTokens();

    [GeneratedRegex(@"\A(?:you )?gain (?<n>\d+) life\z", RegexOptions.CultureInvariant)]
    private static partial Regex Gain();
    [GeneratedRegex(@"\A(?:you )?gain life equal to (?:its|that creature's) (?<stat>power|toughness)\z", RegexOptions.CultureInvariant)]
    private static partial Regex DeathGainLife();
    [GeneratedRegex(@"\A(?:its|that creature's) controller loses life equal to (?:its|that creature's) (?<stat>power|toughness)\z", RegexOptions.CultureInvariant)]
    private static partial Regex DeathControllerLosesLife();
    [GeneratedRegex(@"\A(?:you )?draw cards equal to (?:its|that creature's) (?<stat>power|toughness)\z", RegexOptions.CultureInvariant)]
    private static partial Regex DeathDrawCards();
    [GeneratedRegex(@"\Ait deals damage equal to its (?<stat>power|toughness) to (?<who>each opponent|each player)\z", RegexOptions.CultureInvariant)]
    private static partial Regex DeathDamageEach();
    [GeneratedRegex(@"\Ayou lose (?<n>\w+) life unless you attacked with a creature this turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex LoseUnlessAttacked();
    [GeneratedRegex(@"\A(?:you )?lose (?<n>\d+) life\z", RegexOptions.CultureInvariant)]
    private static partial Regex Lose();
    // Also Extort's "each opponent loses 1 life and you gain that much life" (the total actually lost, CR 702.101a).
    [GeneratedRegex(@"\A(?<who>each opponent|each other player) loses (?<n>\w+) life(?:\. You gain life equal to the life lost this way| and you gain that much life)\z", RegexOptions.CultureInvariant)]
    private static partial Regex DrainEach();

    /// <summary>
    /// The body with "It"/"it"/"he"/"she" replaced by the source's name where the sentence before ends on the source ("... on ~",
    /// "untap ~") or starts with it; null when nothing was replaced.
    /// </summary>
    private static string? WithSelfPronouns(string text, string cardName)
    {
        if (cardName.Length == 0 || text.Contains('"') || text.Contains('(')) return null;
        var shortName = cardName.Contains(',') ? cardName[..cardName.IndexOf(',')] : cardName;
        string[] names = [cardName, shortName, "this creature", "This creature"];
        var trimmed = text.Trim().TrimEnd('.');
        var sentences = (Sentences(trimmed + ".") ?? [trimmed]).ToList();
        var changed = false;
        for (var i = 0; i < sentences.Count; i++)
        {
            // Few sentences have the pronoun at all, and a pattern with a card's name in it is built anew for every card.
            foreach (var name in sentences[i].Contains(" and it ", StringComparison.Ordinal) || sentences[i].Contains(" and he ", StringComparison.Ordinal)
                         || sentences[i].Contains(" and she ", StringComparison.Ordinal) ? names.Distinct() : [])
            {
                // Within one sentence: "... on ~ and it gains flying until end of turn".
                var inner = Regex.Match(sentences[i], @"\A(?<head>.*\b(?:on|untap) " + Regex.Escape(name) + @") and (?:it|he|she) (?<tail>(?:gains|gets|can't|has) .+)\z");
                if (inner.Success)
                {
                    var subject = name == "this creature" ? "This creature" : name;
                    sentences[i] = inner.Groups["head"].Value;
                    sentences.Insert(i + 1, subject + " " + inner.Groups["tail"].Value);
                    changed = true;
                    break;
                }
            }
            if (i == 0 || !sentences[i].StartsWith("It ", StringComparison.Ordinal)) continue;
            var before = sentences[i - 1];
            foreach (var name in names.Distinct())
                if (before.EndsWith(name, StringComparison.Ordinal) && Regex.IsMatch(before, @"\b(?:on|untap) " + Regex.Escape(name) + @"\z")
                    || before.StartsWith(name + " ", StringComparison.Ordinal))
                {
                    sentences[i] = (name == "this creature" ? "This creature" : name) + sentences[i][2..];
                    changed = true;
                    break;
                }
        }
        return changed ? string.Join(". ", sentences) + "." : null;
    }

    [GeneratedRegex(@"\A(?:that player|they) sacrifices? (?<n>a|an|two|three) (?<kind>[A-Za-z -]+?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex EventPlayerSacrifices();

    [GeneratedRegex(@"\A(?<who>each player|each opponent|each other player) sacrifices (?<n>a|an|two|three) (?<kind>[A-Za-z -]+?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex EachSacrifices();

    // The singular permanent description of an edict, when PermanentSubject reads it.
    internal static string? SacrificeKind(string printed, int count)
    {
        var kind = count == 1 ? printed
            : printed.EndsWith("ies", StringComparison.Ordinal) ? printed[..^3] + "y"
            : printed.EndsWith('s') ? printed[..^1] : null;
        // "a creature of their choice" means the player chooses which one; the choice is the effect's own selection.
        if (kind?.EndsWith(" of their choice", StringComparison.Ordinal) == true) kind = kind[..^" of their choice".Length];
        if (kind is null || kind.Contains(" of ", StringComparison.Ordinal) || kind.Contains(" with ", StringComparison.Ordinal)
            || kind.Contains(" that ", StringComparison.Ordinal) || kind.Contains(" unless", StringComparison.Ordinal)) return null;
        // "creatures or planeswalkers" pluralises each noun.
        if (count > 1 && kind.Contains(" or ", StringComparison.Ordinal)) return null;
        return PermanentSubject.Read(kind) is not null ? kind : null;
    }

    private static string[]? Sentences(string text)
    {
        if (!text.Contains(". ", StringComparison.Ordinal) || text.Contains('(')) return null;
        // A quoted token ability keeps its own sentences (masked while the body is split).
        var (masked, quotes) = MaskQuotes(text);
        if (masked.Contains('"')) return null;
        var parts = Regex.Split(masked, @"(?<=\.)\s+(?=[A-Z])").Select(part => UnmaskQuotes(part.Trim().TrimEnd('.'), quotes)).ToArray();
        return parts.All(part => part.Length > 1) ? parts : null;
    }

    private static (string Masked, List<string> Quotes) MaskQuotes(string text)
    {
        var quotes = new List<string>();
        var masked = Regex.Replace(text, @"""[^""]+""", match =>
        {
            quotes.Add(match.Value);
            return "\u0002" + (quotes.Count - 1).ToString(CultureInfo.InvariantCulture) + "\u0002";
        });
        return (masked, quotes);
    }

    private static string UnmaskQuotes(string text, List<string> quotes) =>
        Regex.Replace(text, "\u0002(?<i>\\d+)\u0002", match => quotes[int.Parse(match.Groups["i"].Value, CultureInfo.InvariantCulture)]);

    [GeneratedRegex(@"\A(?:If|Otherwise|That|Those|It|They|Its|Then)\b|\b(?:it|its|that card|that creature|those cards|this way|them|that player|the exiled|instead)\b", RegexOptions.CultureInvariant)]
    private static partial Regex BackReference();

    [GeneratedRegex(@"\Amill (?<n>four|five|six|seven|eight|nine|ten|\d+) cards\z", RegexOptions.CultureInvariant)]
    private static partial Regex MillMany();

    // "you may return a non-Avatar creature card or a planeswalker card from your graveyard to your hand"
    // (Overlord of the Balemurk): an optional choice on resolution, not a target.
    [GeneratedRegex(@"\Ayou may return a non-avatar creature card or a planeswalker card from your graveyard to your hand\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MayReturnNonAvatarOrPlaneswalker();

    [GeneratedRegex(@"\Aeach opponent loses (?<n>\d+) life\z", RegexOptions.CultureInvariant)]
    private static partial Regex OpponentsLose();
    [GeneratedRegex(@"\Aif that player has (?<hand>one|\d+) or fewer cards in hand, they lose (?<n>\d+) life\z", RegexOptions.CultureInvariant)]
    private static partial Regex LoseLifeIfHandAtMost();
    [GeneratedRegex(@"\Adraw an additional card for each opponent who has (?<hand>one|\d+) or fewer cards in hand\z", RegexOptions.CultureInvariant)]
    private static partial Regex DrawPerLowHandOpponent();
    [GeneratedRegex(@"\Areveal cards from the top of your library until you reveal an? (?<kind>[a-z ]+?) card\. Put that card into your hand and the rest on the bottom of your library in a random order\z", RegexOptions.CultureInvariant)]
    private static partial Regex RevealUntilKind();
    [GeneratedRegex(@"\Amill (?<mill>a|an|one|two|three|four|\d+) cards?, draw (?<draw>a|an|one|two|three|four|\d+) cards?, then discard (?<discard>a|an|one|two|three|four|\d+) cards?\z", RegexOptions.CultureInvariant)]
    private static partial Regex MillDrawDiscard();
    [GeneratedRegex(@"\A(?<who>.+?) deals (?<n>\d+) damage to (?<to>each opponent|you)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Damage();
    [GeneratedRegex(@"\A(?<who>.+?) gets (?<p>[+-]\d+)/(?<t>[+-]\d+) until end of turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex SelfPump();
    // "Elusive Spellfist gets +1/+0 until end of turn and can't be blocked this turn." / "... and can attack this turn as though it didn't have defender."
    [GeneratedRegex(@"\A(?<who>.+?) gets (?<p>[+-]\d+)/(?<t>[+-]\d+) until end of turn and (?<permission>can't be blocked this turn|is unblockable this turn|can attack this turn as though it didn't have defender)\z", RegexOptions.CultureInvariant)]
    private static partial Regex SelfPumpAndPermission();
    [GeneratedRegex(@"\A(?<who>.+?) gets (?<p>[+-]\d+)/(?<t>[+-]\d+) until end of turn\. Untap it\z", RegexOptions.CultureInvariant)]
    private static partial Regex SelfPumpThenUntap();
    [GeneratedRegex(@"\A(?<who>.+?) gets \+(?<p>\d+)/\+(?<t>\d+) and gains? (?<keywords>[a-z ,]+?) until end of turn\. It can attack this turn as though it didn't have defender\z", RegexOptions.CultureInvariant)]
    private static partial Regex SelfPumpGainsThenAttack();
    [GeneratedRegex(@"\Auntil end of turn, (?<who>.+?) loses (?<lost>[a-z ]+?) and gains (?<keywords>[a-z ,]+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex UntilEotLosesAndGains();
    [GeneratedRegex(@"\Athe player with the most life gains control of (?<who>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex MostLifeGainsControl();
    [GeneratedRegex(@"\A(?<who>[^.]+?) gets \+(?<p>\d+)/\+(?<t>\d+) and gains? (?<keywords>[a-z ,]+?) until end of turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex SelfPumpAndGains();
    [GeneratedRegex(@"\A(?:you )?scry (?<n>[123])\z", RegexOptions.CultureInvariant)]
    private static partial Regex Scry();
    [GeneratedRegex(@"\Aexile all (?:cards from all )?graveyards\z", RegexOptions.CultureInvariant)]
    private static partial Regex ExileAllGraveyards();
    [GeneratedRegex(@"\Aeach player loses (?<n>\d+) life\z", RegexOptions.CultureInvariant)]
    private static partial Regex EachPlayerLoses();
    [GeneratedRegex(@"\Aput a \+1/\+1 counter on (?<who>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex SelfCounter();
    // "put a corpse counter on Scavenging Ghoul for each creature that died this turn".
    [GeneratedRegex(@"\Aput an? (?<kind>\+1/\+1|-1/-1|[a-z]+) counters? on (?<who>.+) for each creature that died this turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex DeathsCounters();
    // "return up to X target creature cards from your graveyard to the battlefield, where X is the number of times Marshal's Anthem was kicked".
    [GeneratedRegex(@"\Areturn up to X target creature cards from your graveyard to the battlefield, where X is the number of times (?<who>.+) was kicked\z", RegexOptions.CultureInvariant)]
    private static partial Regex KickedReturn();
    // "put a storage counter on it" (storage lands): a named counter on the source itself.
    [GeneratedRegex(@"\Aput (?<n>a|an|one|two|three|four|five) (?<kind>[a-z][a-z ]*?) counters? on (?<who>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex NamedCounterOn();
    [GeneratedRegex(@"\Aput (?<n>a|one|two|three|four|five|six|seven|eight|nine|ten|\d+) \+1/\+1 counters? on (?<who>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex CountedCounter();
    [GeneratedRegex(@"\Asacrifice (?<who>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex SelfSacrifice();
    // "Power Surge deals X damage to that player, where X is the number of untapped lands they controlled at the beginning of this turn".
    [GeneratedRegex(@"\A(?<who>.+?) deals X damage to that player, where X is the number of untapped lands they controlled at the beginning of this turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex PowerSurgeBody();
    // "Erg Raiders deals 2 damage to you unless it came under your control this turn".
    [GeneratedRegex(@"\A(?<who>.+?) deals (?<n>\d+) damage to you unless it came under your control this turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex SourceDamageUnlessEntered();
    // "unless you pay {B}{B}{B}, tap Demonic Hordes and sacrifice a land of an opponent's choice".
    [GeneratedRegex(@"\Aunless you pay (?<cost>(?:\{[0-9WUBRG]\})+), tap (?<who>.+?) and sacrifice a land of an opponent's choice\z", RegexOptions.CultureInvariant)]
    private static partial Regex HordesUpkeepBody();
    [GeneratedRegex(@"\Areturn (?<who>.+) to its owner's hand\z", RegexOptions.CultureInvariant)]
    private static partial Regex SelfBounce();
    [GeneratedRegex(@"\A(?:create|put) (?<n>a|an|one|two|three|four|five|six|seven|\d+) (?<tapped>tapped )?\d+/\d+ (?<kind>[A-Za-z ]+?) creature tokens?(?<with> with (?:flying|haste|vigilance|trample|lifelink|deathtouch|reach|first strike|menace|defender|indestructible|hexproof)(?:(?:,? and |, )(?:flying|haste|vigilance|trample|lifelink|deathtouch|reach|first strike|menace|defender|indestructible|hexproof))*)?(?: onto the battlefield)?(?<attacking> that's tapped and attacking| tapped and attacking)?(?<tapped2> tapped)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex TokenClause();
    [GeneratedRegex(@"(?<a>white|blue|black|red|green) and (?<b>white|blue|black|red|green)", RegexOptions.CultureInvariant)]
    private static partial Regex ColorPair();
    // "return a permanent / another creature you control to its owner's hand" (a choice on resolution).
    [GeneratedRegex(@"\Areturn (?:(?<another>another) |an? )(?<kind>[A-Za-z][A-Za-z -]*?) you control to its owner's hand\z", RegexOptions.CultureInvariant)]
    private static partial Regex ReturnOwn();
    // "equipped creature gets +2/+2 until end of turn." / "enchanted creature gains hexproof until end of turn."
    [GeneratedRegex(@"\A(?<host>equipped|enchanted) creature (?:(?:gets (?<p>[+-]\d{1,3})/(?<t>[+-]\d{1,3})(?: and gains (?<kw>[a-z ,]+?))?)|(?:gains (?<kw2>[a-z ,]+?))) until end of turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex AttachedHostBody();
    // "you may discard your hand. If you do, draw three cards."
    [GeneratedRegex(@"\Ayou may discard your hand\. If you do, draw (?<n>a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d+) cards?\z", RegexOptions.CultureInvariant)]
    private static partial Regex OptionalDiscardHandDraw();
    [GeneratedRegex(@"\Alook at the top (?<n>two|three|four) cards of your library, then put them back in any order\z", RegexOptions.CultureInvariant)]
    private static partial Regex LookOrder();
    [GeneratedRegex(@"\Abolster (?<n>[1-9])\z", RegexOptions.CultureInvariant)]
    private static partial Regex Bolster();
    // "amass 2" (Zombie Army) / "amass Orcs 3".
    [GeneratedRegex(@"\Aamass (?:(?<type>[A-Z][a-z]+) )?(?<n>[1-9]|10)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Amass();
    [GeneratedRegex(@"\Aput (?:a )?\+1/\+1 counter on each (?<pre>other |attacking )?creature(?: you control)?(?<with> with a \+1/\+1 counter on it)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex CounterEach();
    // "put a +1/+1 counter on each Klingon you control" (General Chang, Cold Warrior).
    [GeneratedRegex(@"\Aput a \+1/\+1 counter on each (?<subtype>[A-Z][a-z]+) you control\z", RegexOptions.CultureInvariant)]
    private static partial Regex CounterEachSubtype();
    [GeneratedRegex(@"\A(?<who>.+?) deals (?<n>\d+) damage to each (?<other>other )?creature(?<fly> without flying| with flying)?(?<players> and each player)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex SourceSweep();
    [GeneratedRegex(@"\A(?<who>.+?) deals (?<n>\d+) damage to each (?<subject>[a-zA-Z ,'-]+?)(?: and each (?<players>player|opponent))?\z", RegexOptions.CultureInvariant)]
    private static partial Regex SubjectSweep();
    [GeneratedRegex(@"\A(?<who>.+?) deals (?<n>\d+) damage to that player\z", RegexOptions.CultureInvariant)]
    private static partial Regex EventPlayerDamage();
    [GeneratedRegex(@"\A(?:that player loses|they lose) (?<n>a|one|two|three|four|five|\d+) life\z", RegexOptions.CultureInvariant)]
    private static partial Regex EventPlayerLoses();
    [GeneratedRegex(@"\Athat player mills (?<n>a|one|two|three|four|five|six|seven|eight|nine|ten|\d+) cards?\z", RegexOptions.CultureInvariant)]
    private static partial Regex EventPlayerMills();

    // "you may move any number of +1/+1 counters from ~ onto other creatures" (Forgotten Ancient).
    [GeneratedRegex(@"\Ayou may move any number of \+1/\+1 counters from (?<src>.+?) onto other creatures\z", RegexOptions.CultureInvariant)]
    private static partial Regex MoveCountersFromSourceClause();

    [GeneratedRegex(@"\Aexile the top card of each player's library, then you may cast any number of (?:nonland cards exiled this way|spells from among those cards) without paying their mana costs\z", RegexOptions.CultureInvariant)]
    private static partial Regex EtaliBody();

    // "you may put an Angel, Demon, or Dragon creature card from your hand onto the battlefield tapped and attacking that opponent" (Kaalia).
    [GeneratedRegex(@"\Ayou may put an (?<kinds>.+?) creature card from your hand onto the battlefield tapped and attacking that opponent\z", RegexOptions.CultureInvariant)]
    private static partial Regex PutFromHandAttackingClause();

    // "draw a card for each creature destroyed this way" (Decree of Pain), counted by the sweep before it.
    [GeneratedRegex(@"\Adraw a card for each creature destroyed this way\z", RegexOptions.CultureInvariant)]
    private static partial Regex DrawDestroyedThisWay();

    // "draw a card for each creature you control with a +1/+1 counter on it. Those creatures gain indestructible until end of turn" (Inspiring Call).
    [GeneratedRegex(@"\Adraw a card for each creature you control with a \+1/\+1 counter on it\. [Tt][Hh]ose creatures gain indestructible until end of turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex InspiringCallBody();

    // "create a 1/1 green Insect creature token. If you control six or more lands, create a token that's a copy of Scute Swarm instead" (Scute Swarm).
    [GeneratedRegex(@"\Acreate a 1/1 green Insect creature token\. If you control six or more lands, create a token that's a copy of (?<name>.+?) instead\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex ScuteSwarmBody();

    // "put a +1/+1 counter on Oran-Rief Hydra. If that land is a Forest, put two +1/+1 counters on Oran-Rief Hydra instead" (Oran-Rief Hydra).
    [GeneratedRegex(@"\Aput (?<n1>a|one|two|three|four) \+1/\+1 counters? on (?<who>[^.]+?)\.\s+If that land is a (?<subtype>[A-Z][A-Za-z]+), put (?<n2>a|one|two|three|four) \+1/\+1 counters? on (?<who2>[^.]+?) instead\z", RegexOptions.CultureInvariant)]
    private static partial Regex EnteredLandCountersBody();

    // "each opponent loses x life, where x is your devotion to black. you gain life equal to the life lost this way" (Gray Merchant of Asphodel).
    [GeneratedRegex(@"\Aeach opponent loses x life, where x is your devotion to (?<color>white|blue|black|red|green)\. you gain life equal to the life lost this way\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex DevotionDrainBody();

    // Enchanted-land tap triggers: "that land's controller" / "its controller" is the host's controller.
    [GeneratedRegex(@"\A(?<who>.+?) deals (?<n>\d+) damage to that land's controller\z", RegexOptions.CultureInvariant)]
    private static partial Regex HostDamage();
    [GeneratedRegex(@"\Aits controller loses (?<n>a|one|two|three|four|five|\d+) life\z", RegexOptions.CultureInvariant)]
    private static partial Regex HostLoses();
    [GeneratedRegex(@"\Aits controller puts the top (?<n>a|one|two|three|four|five|\d+) cards? of their library into their graveyard\z", RegexOptions.CultureInvariant)]
    private static partial Regex HostMills();

    [GeneratedRegex(@"\Aeach other creature that's attacking one of your opponents gets (?<p>[+-]\d+)/(?<t>[+-]\d+) until end of turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex OtherAttackersBoost();

    [GeneratedRegex(@"\Athat player draws (?<n>a|an|one|two|three|\d)(?: additional)? cards?\z", RegexOptions.CultureInvariant)]
    private static partial Regex EventPlayerDraws();

    [GeneratedRegex(@"\Athat player discards (?<n>a|one|two|three|\d) cards?\z", RegexOptions.CultureInvariant)]
    private static partial Regex EventPlayerDiscards();
    [GeneratedRegex(@"\Auntap up to (?<n>two|three|four|five|six|seven) lands\z", RegexOptions.CultureInvariant)]
    private static partial Regex UntapLands();
    [GeneratedRegex(@"\Asacrifice an? (?<kind>[A-Za-z][A-Za-z -]*?)(?: other than (?<other>.+))?\z", RegexOptions.CultureInvariant)]
    private static partial Regex SacrificeOwn();
    [GeneratedRegex(@"\Asacrifice an? (?<kind>[A-Za-z][A-Za-z -]*?)(?: other than (?<other>.+?))?\. If you can't, (?<who>.+?) deals (?<n>\d+) damage to you\z", RegexOptions.CultureInvariant)]
    private static partial Regex SacrificeOrDamage();
    [GeneratedRegex(@"\Ayou may sacrifice (?<another>another|an?) (?<kind>[A-Za-z][A-Za-z -]*?)\. If you do, (?<rest>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex MaySacrifice();
    [GeneratedRegex(@"\Ayou may discard a card\. If you do, (?<rest>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex MayDiscard();
    [GeneratedRegex(@"\Acreate (?<n>a|an|one|two|three|four|five|\d{1,3}) (?:tapped )?(?:Treasure|Food|Clue|Lander|Blood) tokens?\z", RegexOptions.CultureInvariant)]
    private static partial Regex ArtifactTokenClause();

    // Manifest (CR 701.62): "manifest the top card/two cards of your library", optionally ", then put N +1/+1 counters on it".
    [GeneratedRegex(@"\Amanifest the top (?<n>card|two cards) of your library(?:, then put (?<c>a|two) \+1/\+1 counters? on it)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex ManifestTop();

    [GeneratedRegex(@"\Amill (?<m>two|three|four) cards, then incubate X, where X is the number of creature cards in your graveyard\z", RegexOptions.CultureInvariant)]
    private static partial Regex IncubateMillBody();

    // "draw three cards. Then discard two cards unless you discard an artifact card" (Thirst for Knowledge).
    [GeneratedRegex(@"\Adraw (?<draw>a|one|two|three|four) cards?\. [Tt]hen discard (?<discard>two) cards unless you discard (?<kind>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex DrawDiscardUnless();

    // "then discard two cards unless you discard an artifact card" as one clause/sentence.
    [GeneratedRegex(@"\Athen discard (?<discard>two) cards unless you discard (?<kind>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex ThenDiscardUnless();

    // "incubate 2" / "incubate 2 twice" (CR 701.55a).
    [GeneratedRegex(@"\Aincubate (?<n>\d+)(?<twice> twice)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex IncubateClause();

    // "Its controller manifests dread / the top card ..." as a targeted trigger's tail (Fear of Impostors).
    [GeneratedRegex(@"\AIts controller manifests (?<dread>dread|the top card of their library)\z", RegexOptions.CultureInvariant)]
    internal static partial Regex ItsControllerManifestsTail();

    [GeneratedRegex(@"\A(?<other>other )?creatures you control (?:get (?<p>[+-]\d+)/(?<t>[+-]\d+)(?: and gain (?<kw>[a-z ]+?))?|gain (?<kw2>[a-z ]+?)) until end of turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex TeamPump();

    private static readonly HashSet<string> TeamKeywords = new(StringComparer.Ordinal)
    {
        MagicKeywords.Flying, MagicKeywords.FirstStrike, MagicKeywords.Trample, MagicKeywords.Vigilance, MagicKeywords.Haste,
        MagicKeywords.Lifelink, MagicKeywords.Deathtouch, MagicKeywords.Menace, MagicKeywords.Indestructible,
    };

    [GeneratedRegex(@"\Aadd (?<symbols>(?:\{[WUBRGC]\})+)(?: and you gain (?<life>\d+) life)?\. Until end of turn, (?:this mana doesn't empty from your mana pool|you don't lose this mana) as steps and phases end\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RetainedManaText();

    [GeneratedRegex(@"\Aadd (?<n>a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d+) \{(?<color>[WUBRGC])\}\. Until end of turn, (?:this mana doesn't empty from your mana pool|you don't lose this mana) as steps and phases end\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RetainedManaWordText();

    [GeneratedRegex(@"\Athat player adds (?<symbols>(?:\{[WUBRGC]\})+)(?: to their mana pool)?\. Until end of turn, this mana doesn't empty from that player's mana pool as steps and phases end\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EventPlayerRetainedManaText();

    private static bool BuildRetainedMana(Match match, out IReadOnlyList<IEffect> effects)
    {
        var list = new List<IEffect>();
        if (match.Groups["symbols"].Success)
        {
            list.AddRange(BuildManaSymbolList(match.Groups["symbols"].Value));
        }
        else if (match.Groups["color"].Success && Number(match.Groups["n"].Value.ToLowerInvariant()) is { } amount)
            list.Add(new AddManaEffect(MagicColorsFromLetter(match.Groups["color"].Value), amount));
        if (match.Groups["life"].Success && int.TryParse(match.Groups["life"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var life) && life > 0)
            list.Add(new ChangeLifeEffect(life));
        effects = list;
        return list.Count > 0;
    }

    private static List<AddManaEffect> BuildManaSymbolList(string symbols) =>
        Regex.Matches(symbols, @"\{([WUBRGC])\}").Select(m => m.Groups[1].Value).GroupBy(letter => letter)
            .Select(group => new AddManaEffect(MagicColorsFromLetter(group.Key), group.Count())).ToList();

    internal static int? Number(string word) => word switch
    {
        "a" or "an" or "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "seven" => 7,
        "eight" => 8, "nine" => 9, "ten" => 10,
        _ => int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null,
    };

    [GeneratedRegex(@"\Ayou may draw (?<d>a|two|three) cards?\. If you do, discard (?<x>a|two) cards?\z", RegexOptions.CultureInvariant)]
    private static partial Regex OptionalLoot();

    // "you may draw a card. If you do, Ophidian assigns no combat damage this turn."
    [GeneratedRegex(@"\Ayou may draw (?<d>a|two|three) cards?\. If you do, (?<who>.+?) assigns no combat damage this turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex OptionalDrawNoCombatDamage();

    // "it gains haste until end of turn and you draw two cards" (Tyvar Kell's emblem).
    [GeneratedRegex(@"\Ait gains (?<kw>[a-z ,]+?) until end of turn and you draw (?<n>a|two|three) cards\z", RegexOptions.CultureInvariant)]
    private static partial Regex ItGainsAndDraws();

    // "~ deals N damage to each opponent" (Syr Konrad, the Grim).
    [GeneratedRegex(@"\A(?<who>.+?) deals (?<n>\d+) damage to each opponent\z", RegexOptions.CultureInvariant)]
    private static partial Regex DamageEachOpponentBody();

    // "~ deals N damage to each player" (Rumbling Slum).
    [GeneratedRegex(@"\A(?<who>.+?) deals (?<n>\d+) damage to each player\z", RegexOptions.CultureInvariant)]
    private static partial Regex DamageEachPlayerBody();

    [GeneratedRegex(@"\Aput the top (?:card|(?<n>two|three|four|five|\d+) cards) of your library into your graveyard\z", RegexOptions.CultureInvariant)]
    private static partial Regex OldSelfMill();

    // "each opponent mills three cards" / "each player puts the top two cards of their library into their graveyard" / "you mill
    // four cards".
    [GeneratedRegex(@"\A(?<who>each opponent|each player|you) (?:mills? (?<n>a|one|two|three|four|five|six|seven|eight|nine|ten|\d+) cards?|puts? the top (?:card|(?<n2>two|three|four|five|six|seven|eight|nine|ten|\d+) cards) of (?:their|his or her|your) library into (?:their|his or her|your) graveyard)\z", RegexOptions.CultureInvariant)]
    private static partial Regex PlayersMill();

    /// <summary>The effects of the whole body, or null when any part of it is not a known instruction.</summary>
    /// <summary>
    /// The body after an intervening if, read as an untargeted spell body when the trigger reader does not know it ("create a
    /// 4/4 white Angel creature token with flying and vigilance"): the same sentence a trigger without the condition reads.
    /// </summary>
    private static IReadOnlyList<IEffect>? UntargetedSpellBody(string rest, string cardName)
    {
        if (rest.Contains(cardName, StringComparison.Ordinal) || rest.Contains(" it", StringComparison.Ordinal)
            || rest.StartsWith("it ", StringComparison.Ordinal) || rest.Contains("that ", StringComparison.Ordinal)) return null;
        return SpellInterpreter.ReadBody(char.ToUpperInvariant(rest[0]) + rest[1..] + ".") is { Targets.Count: 0, Effects.Count: > 0 } body
            ? body.Effects : null;
    }


    private static IReadOnlyList<IEffect>? TryReadSacrificeOwn(string body)
    {
        var t = body.Trim();
        if (t.Equals("sacrifice another permanent.", StringComparison.OrdinalIgnoreCase))
            return [new SacrificeEffect(null, null, true)];
        return null;
    }
    internal static IReadOnlyList<IEffect>? Read(string body, string cardName, bool deathLki = false) =>
        // "put each permanent card exiled with it onto the battlefield under the control of that card's owner." (Trove Warden's dies trigger).
        ScaretillerRecipe.ReadUntargeted(body, cardName) ??
        SweepCountersOnSourceEffect.Read(body, cardName) ??
        RandomGraveyardCardEffect.Read(body) ??
        DestroyEachTypeManaValueAtMostEffect.Read(body) ??
        DamageEachOpponentByOwnCountEffect.Read(body, cardName)
        ?? (body.Trim() == LinkedExile.DiesBody ? (IReadOnlyList<IEffect>)[new ReturnLinkedExileEffect()] : null)
        ?? QuotedToken(body) ?? ReadCycledXToken(body) ?? ReadGrazerBody(body) ?? EnduringReturn.Read(body, cardName)
        ?? (body.Contains('"') && TokenDefinitionReader.WithQuotedAbilities(body) is var merged && merged != body ? Read(merged, cardName, deathLki) : null)
        ?? ReadOwn(body, cardName, deathLki) ?? ReadCounted(body, cardName)
        // "you create a Treasure token": the controller is the one who creates (the subject names the instruction's player).
        ?? (YouCreate().Replace(body, "${lead}create ") is var plain && plain != body ? Read(plain, cardName, deathLki) : null)
        // "until end of turn, creatures you control get +1/+0.": the duration-last wording.
        ?? (SpellInterpreter.UnfrontDuration(body.Trim()) is { } unfronted ? Read(unfronted, cardName, deathLki) : null)
        ?? TryReadSacrificeOwn(body)
        // Last: a whole body the spell reader reads as an untargeted program ("each opponent discards a card").
        ?? WholeUntargetedSpellBody(body, cardName);

    /// <summary>
    /// "create X 1/1 colorless Pilot creature tokens with \"...\"" (Valor's Flagship's cycle trigger):
    /// the X announced for the cycling cost, read back off the cycled card (CycledXAmount). Read here,
    /// before the quoted-text merge would unquote the token text.
    /// </summary>
    private static IReadOnlyList<IEffect>? ReadCycledXToken(string body)
    {
        var trimmed = body.Trim().TrimEnd('.');
        if (!trimmed.StartsWith("create X ", StringComparison.Ordinal) || !trimmed.Contains(" tokens with \"", StringComparison.Ordinal))
            return null;
        return TokenDefinitionReader.Read("Create a " + trimmed["create X ".Length..].Replace(" tokens with ", " token with ", StringComparison.Ordinal) + ".") is { } spec
            ? [new CreateTokenEffect(spec.DefinitionId, new CycledXAmount())] : null;
    }

    // Switchgrass Grazer's whole body, read before the quoted-text merge unquotes the grants.
    private static IReadOnlyList<IEffect>? ReadGrazerBody(string body)
    {
        var trimmed = body.Trim().TrimEnd('"').TrimEnd('.');
        return trimmed.Equals("it deals 1 damage to any target. If Switchgrass Grazer is saddled and a creature was dealt damage this way, that creature perpetually gains \"This creature can't block\" and \"Damage isn't removed from this creature during cleanup steps",
            StringComparison.Ordinal) ? [new PerpetualDamageChoiceEffect()] : null;
    }

    [GeneratedRegex(@"\b(?:[Ii]t|[Ii]ts|[Ii]t's|[Tt]hat|[Tt]hose|[Tt]his|[Tt]hese|[Tt]hem|X|[Hh]e|[Ss]he|[Hh]im|[Hh]er|[Hh]is)\b", RegexOptions.CultureInvariant)]
    private static partial Regex WholeBodyBackReference();

    [GeneratedRegex(@"\Ayou may exile (?<n>one|two|three|four|five|six|seven|eight|nine|ten|\d+) cards from your graveyard\. If you do, (?:this creature|it) becomes prepared\z", RegexOptions.CultureInvariant)]
    private static partial Regex ExileToBecomePrepared();

    [GeneratedRegex(@"\AThen if (?<cond>.+), (?<rest>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex ThenIfSentence();

    /// <summary>
    /// A trigger body the spell reader reads completely as an untargeted program, when it names nothing the trigger would have
    /// to supply (the source, the event's object or player, an X): its instructions mean the same for the trigger's controller
    /// as for a spell's.
    /// </summary>
    private static IReadOnlyList<IEffect>? WholeUntargetedSpellBody(string body, string cardName)
    {
        var text = ExactActivationBody.WithoutReminder(body.Trim());
        if (string.Equals(text, "you and that player each draw that many cards.", StringComparison.OrdinalIgnoreCase))
            return [new DrawEventAmountEffect(), new EventPlayerDrawEventAmountEffect()];
        if (string.Equals(text, "gain control of all artifacts that player controls.", StringComparison.OrdinalIgnoreCase))
            return [new EventPlayerGainControlOfAllArtifactsEffect()];
        if (string.Equals(text, "create a Treasure token for each artifact they control.", StringComparison.OrdinalIgnoreCase))
            return [new EventPlayerCreateTreasurePerArtifactTheyControlEffect()];
        // "that is every basic land type" (Overlord of the Hauntwoods) describes the created token;
        // its "that" is not a sentence back-reference.
        var guarded = text.Replace(" that is every basic land type", string.Empty, StringComparison.OrdinalIgnoreCase);
        if (text.Length < 4 || !text.EndsWith('.') || WholeBodyBackReference().IsMatch(guarded) || text.Contains('~')
            || text.Contains(cardName, StringComparison.Ordinal)
            || cardName.Contains(',') && text.Contains(cardName[..cardName.IndexOf(',')], StringComparison.Ordinal)
            || text.Contains("spell", StringComparison.Ordinal) || text.Contains('"') || text.Contains("target", StringComparison.Ordinal))
            return null;
        return SpellInterpreter.ReadBody(char.ToUpperInvariant(text[0]) + text[1..]) is { Targets.Count: 0, Effects.Count: > 0 } read
            && read.Effects.All(effect => effect is not InterveningIfGate) ? read.Effects : null;
    }

    [GeneratedRegex(@"(?<lead>\A|\. |, then | and )you create ", RegexOptions.CultureInvariant)]
    private static partial Regex YouCreate();

    [GeneratedRegex(@"\A(?<may>you may )?(?<create>(?:create|put) (?:a|an|one|two|three|four|five|\d+) [^"".]*?tokens? (?:named [^""]*? )?(?:with [a-z, ]*?(?:and )?)?""[^""]+""(?: and ""[^""]+"")?(?: onto the battlefield)?(?: and equip \{[0-9WUBRG]+\})?)\.?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex QuotedTokenBody();

    /// <summary>
    /// "create a 1/1 black Fungus creature token with \"This creature can't block.\"" as the whole body: the token's quoted abilities
    /// are its rules text (TokenDefinitionReader reads them and refuses the token unless every one reads).
    /// </summary>
    private static IReadOnlyList<IEffect>? QuotedToken(string body)
    {
        if (!body.Contains('"') || QuotedTokenBody().Match(TokenDefinitionReader.WithQuotedAbilities(body.Trim())) is not { Success: true } match
            || TokenSentence.Read(match.Groups["create"].Value) is not { CounterType: null, CounterAmount: null, Amount: StaticValue } created) return null;
        return match.Groups["may"].Success ? [new OptionalTriggerEffect([created])] : [created];
    }

    // Fallback: "create a 1/1 ... token for each land you control", one instruction whose amount is counted as it resolves
    // (CountedAmount). A leave trigger's source has left, so counts of its counters or attachments are refused.
    private static IReadOnlyList<IEffect>? ReadCounted(string body, string cardName) =>
        (body.Contains(" for each ", StringComparison.Ordinal) || body.Contains("where X is", StringComparison.Ordinal)
            || CountedEqualTo.Rewrite(body.Trim()) is not null)
        && CountedAmount.Read(ExactActivationBody.WithoutReminder(body.Trim()), cardName, sentence => ReadOwn(sentence, cardName),
            onBattlefield: false) is { } counted ? [counted] : null;

    // The reflexive trigger of the sentence being read, standing in for its "If you do" instructions (ReadReflexive).
    [ThreadStatic] private static ReflexiveTriggerEffect? _reflexive;
    private const string ReflexivePlaceholder = "magic reflexive trigger";

    [GeneratedRegex(@"\A(?<head>you may [^.]+)\. When you do, (?<body>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex WhenYouDo();

    /// <summary>
    /// "you may pay {2}. When you do, target creature gets -2/-2 until end of turn.": the optional action reads as its "If you
    /// do" form whose instruction is the reflexive trigger (CR 603.12); the reflexive body is a targeted or exact body.
    /// </summary>
    private static IReadOnlyList<IEffect>? ReadReflexive(string text, string cardName)
    {
        if (WhenYouDo().Match(text) is not { Success: true } match || _reflexive is not null) return null;
        var body = match.Groups["body"].Value;
        var sentence = body.StartsWith(cardName, StringComparison.Ordinal) ? body : char.ToUpperInvariant(body[0]) + body[1..];
        ReflexiveTriggerEffect? reflexive = TargetedTriggerBody.Read(body + ".", cardName) is { } targeted
                && targeted.Effects.All(effect => effect is not (OptionalTriggerEffect or OptionalPaymentEffect))
            ? new ReflexiveTriggerEffect([targeted.Spec], targeted.Effects, sentence + ".")
            : Read(body + ".", cardName) is { Count: > 0 } exact && !exact.Any(IsQuestion) && !exact.Any(effect => effect is InterveningIfGate)
                ? new ReflexiveTriggerEffect([], exact, sentence + ".") : null;
        if (reflexive is null) return null;
        _reflexive = reflexive;
        try
        {
            return Read(match.Groups["head"].Value + ". If you do, " + ReflexivePlaceholder + ".", cardName) is { Count: > 0 } outer
                && ReflexiveTriggerEffect.In(outer).Count() == 1 ? outer : null;
        }
        finally { _reflexive = null; }
    }

    private static IReadOnlyList<IEffect>? ReadOwn(string body, string cardName, bool deathLki = false)
    {
        if (_reflexive is { } pendingReflexive && body.Trim() == ReflexivePlaceholder + ".") return [pendingReflexive];
        if (body.Contains(". When you do, ", StringComparison.Ordinal)
            && ReadReflexive(ExactActivationBody.WithoutReminder(body.Trim()).TrimEnd('.'), cardName) is { } reflexiveOuter)
            return reflexiveOuter;
        // "~ becomes a 3/4 Gargoyle creature with flying" (SelfAnimation) on a trigger.
        if (SelfAnimation.Read(char.ToUpperInvariant(body.TrimStart()[0]) + body.TrimStart()[1..], cardName) is { } animation)
            return [new AnimateSelfEffect(animation)];
        // Reminder text after the last sentence is not rules text (CR 207.2).
        var text = EnergyReminder().Replace(ExactActivationBody.WithoutReminder(body.Trim()), "");
        // A quoted sentence at the very end ("... it has "You may cast ... this turn."") closes with
        // a quote after its period; both are sentence punctuation, not rules text.
        if (text.EndsWith(".\"", StringComparison.Ordinal)) text = text[..^1];
        if (!text.EndsWith('.')) return null;
        text = text[..^1];
        if (GroupClauseForms.ReadToughnessX(text) is { } toughnessX) return [toughnessX];
        if (text == DistributeCastXAmongCommandersEffect.Text) return [new DistributeCastXAmongCommandersEffect()];
        if (GroupClauseForms.RewriteExceptFor(text) is { } exceptFor) return ReadOwn(exceptFor + ".", cardName, deathLki);
        // "equipped creature gets +2/+2 until end of turn." / "enchanted creature gains hexproof until end of turn."
        if (AttachedHostBody().Match(text) is { Success: true } attachedHost)
        {
            var hostEffects = new List<IEffect>();
            if (attachedHost.Groups["p"].Success)
            {
                if (!int.TryParse(attachedHost.Groups["p"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var hostPower)
                    || !int.TryParse(attachedHost.Groups["t"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var hostToughness)
                    || hostPower == 0 && hostToughness == 0) return null;
                hostEffects.Add(new AttachedHostEffect(HostAction.Pump, hostPower, hostToughness));
                if (attachedHost.Groups["kw"].Success)
                {
                    if (ParseGrantableKeywords(attachedHost.Groups["kw"].Value) is not { Count: > 0 } pumpKeywords) return null;
                    hostEffects.AddRange(pumpKeywords.Select(keyword => (IEffect)new AttachedHostEffect(HostAction.Keyword, keyword: keyword)));
                }
                return hostEffects;
            }
            if (attachedHost.Groups["kw2"].Success)
            {
                if (ParseGrantableKeywords(attachedHost.Groups["kw2"].Value) is not { Count: > 0 } onlyKeywords) return null;
                return onlyKeywords.Select(keyword => (IEffect)new AttachedHostEffect(HostAction.Keyword, keyword: keyword)).ToArray();
            }
            return null;
        }
        if (text is "add one mana of any color" or "add one mana of any colour")
            return [new AddAnyColorManaEffect(1)];
        if (text is "you may add one mana of any color" or "you may add one mana of any colour")
            return [new AddAnyColorManaEffect(1, optional: true)];
        // "create a Food token or a Treasure token." (Tireless Provisioner): one either-or token choice.
        if (text is "create a Food token or a Treasure token"
            && TokenSentence.Read("Create a Food token.") is { } foodChoice
            && TokenSentence.Read("Create a Treasure token.") is { } treasureChoice)
            return [new EitherOrEffect("create a Food token", [foodChoice], "create a Treasure token", [treasureChoice])];
        // "double Devilish Valet's power until end of turn." / "double Tifa Lockhart's power until end of turn."
        if (System.Text.RegularExpressions.Regex.Match(text, @"\Adouble (?<who>[^']+)'s power until end of turn\z", RegexOptions.CultureInvariant) is { Success: true } doubleSource
            && IsSelf(doubleSource.Groups["who"].Value, cardName))
            return [new DoubleSourcePowerUntilEndOfTurnEffect()];
        // "~ has base power and toughness 5/5 until end of turn." (the clause splitter would cut "and toughness").
        if (Regex.Match(text, @"\A(?<who>.+?) has base power and toughness (?<p>\d{1,2})/(?<t>\d{1,2}) until end of turn\z",
                RegexOptions.CultureInvariant) is { Success: true } selfBasePt && IsSelf(selfBasePt.Groups["who"].Value, cardName)
            && int.TryParse(selfBasePt.Groups["p"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var selfBasePower)
            && int.TryParse(selfBasePt.Groups["t"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var selfBaseToughness))
            return [new BasePowerToughnessEffect(selfBasePower, selfBaseToughness)];
        // "The Prima Vista becomes an artifact creature until end of turn": an artifact without
        // printed creature stats in the sentence keeps its printed power and toughness.
        if (ArtifactCreatureUntilEndOfTurn().Match(text) is { Success: true } artifactCreature
            && IsSelf(artifactCreature.Groups["who"].Value, cardName))
            return [new BecomeArtifactCreatureSelfEffect()];
        // "it gains first strike and haste until end of turn" (Jaded Sell-Sword): one grant per keyword.
        if (SelfGainsKeywords().Match(text) is { Success: true } selfGains && IsSelf(selfGains.Groups["who"].Value, cardName)
            && KeywordGrants.Parse(selfGains.Groups["keywords"].Value) is { Count: > 0 } selfGained
            && selfGained.All(SourceSelfBody.IsGrantable))
            return selfGained.Select(keyword => (IEffect)new GrantSourceKeywordEffect(keyword)).ToArray();
        // "sacrifice it unless {U} was spent to cast it." (Azorius Herald cycle).
        if (SacrificeUnlessCastColor().Match(text) is { Success: true } sacrificeCast
            && (sacrificeCast.Groups["who"].Value == "~" || IsSelf(sacrificeCast.Groups["who"].Value, cardName)))
            return [new SacrificeUnlessCastColorEffect(sacrificeCast.Groups["c"].Value)];
        // "create a Treasure token for each mana from a Treasure spent to cast it." (Marut).
        if (CreateTreasurePerTreasureSpent().IsMatch(text))
            return [new CreateTokenEffect(TreasureSpellRecipe.Treasure.DefinitionId, new ArrivalTreasureSpentValue())];
        // "copy that spell. You may choose new targets for the copy.": the copy's controller is asked (MagicRules.CopyTargets.cs,
        // CR 707.10c). The sentence is carried as a suffix into the nested reading of a payment ("you may pay {2}. If you do, ...");
        // a bare "copy that spell" (Reflections of Littjara) keeps the targets.
        if (Regex.Match(text, @"\A(?<copy>.*\b(?:copy that spell|copy it))\.\s+You may choose new targets for the copy\z", RegexOptions.CultureInvariant) is { Success: true } newTargets)
            text = newTargets.Groups["copy"].Value + CopyWithNewTargets;
        // "put a corpse counter on Scavenging Ghoul for each creature that died this turn".
        if (DeathsCounters().Match(text) is { Success: true } deaths && IsSelfName(deaths.Groups["who"].Value, cardName))
            return [new DeathsThisTurnCountersEffect(deaths.Groups["kind"].Value)];
        // "return up to X target creature cards from your graveyard to the battlefield, where
        // X is the number of times Marshal's Anthem was kicked".
        if (KickedReturn().Match(text) is { Success: true } kickedReturn && IsSelf(kickedReturn.Groups["who"].Value, cardName))
            return [new ReturnKickedUpToEffect()];
        // "that player puts the cards in their hand on the bottom of their library in any
        // order, then draws that many cards" (Teferi's Puzzle Box).
        if (text == "that player puts the cards in their hand on the bottom of their library in any order, then draws that many cards")
            return [new TeferisPuzzleBoxEffect()];
        if (text is "copy that spell" + CopyWithNewTargets or "copy it" + CopyWithNewTargets) return [new CopyEventSpellEffect()];
        if (text is "copy that spell" or "copy it") return [new CopyEventSpellEffect(newTargets: false)];
        if (text == "you win the game") return [new WinGameEffect()];
        if (text == "you lose the game") return [new LoseGameEffect()];
        if (text is "you may copy that spell" + CopyWithNewTargets or "you may copy it" + CopyWithNewTargets)
            return [new OptionalTriggerEffect([new CopyEventSpellEffect()])];
        if (text is "you may copy that spell" or "you may copy it") return [new OptionalTriggerEffect([new CopyEventSpellEffect(newTargets: false)])];
        // "if you control another Elf, create a 1/1 green Elf Warrior creature token": an intervening if (CR 603.4).
        if (text.StartsWith("if ", StringComparison.Ordinal) && text.IndexOf(", ", StringComparison.Ordinal) is > 3 and var comma)
        {
            var condition = text[3..comma];
            var rest = text[(comma + 2)..];
            if (rest.Length > 0 && InterveningIfGate.Read(condition, cardName) is { } gate
                && (Read(rest + ".", cardName) ?? UntargetedSpellBody(rest, cardName)) is { Count: > 0 } gated
                && gated.All(effect => effect is not InterveningIfGate))
                return [gate, .. gated];
        }
        // "you may exile it, then return it to the battlefield under its owner's control" (Gossip's Talent
        // level 3): "it" is the creature that dealt the combat damage.
        if (text.Equals("you may exile it, then return it to the battlefield under its owner's control",
                StringComparison.Ordinal))
            return [new CombatDamageFlickerEffect()];
        // "Exile this Saga, then return it to the battlefield transformed under your control." (chapter III).
        if (text.Equals("exile this Saga, then return it to the battlefield transformed under your control",
                StringComparison.Ordinal))
            return [new ExileAndReturnTransformedEffect()];
        // "you may sacrifice three other nonland permanents. If you do, return a creature card from your
        // graveyard to the battlefield with a finality counter on it" (Scavenger's Talent level 3).
        if (text.Equals("you may sacrifice three other nonland permanents. If you do, return a creature card from your graveyard to the battlefield with a finality counter on it",
                StringComparison.Ordinal))
            return [new ScavengerSacrificeReturnEffect()];
        // "manifest dread, then attach this Equipment to that creature" (Conductive Machete and kin).
        if (text.Equals("manifest dread, then attach this Equipment to that creature", StringComparison.Ordinal))
            return [new ManifestDreadEffect(ManifestWho.Controller, attachSource: true)];
        // "you may manifest the top card of your library" (Primordial Mist).
        if (text.Equals("you may manifest the top card of your library", StringComparison.Ordinal))
            return [new ManifestMayEffect()];
        // "return it to the battlefield under its owner's control at the beginning of the next end step
        // and you skip your next draw step" (Ivory Gargoyle, Molten Firebird).
        if (text.Equals("return it to the battlefield under its owner's control at the beginning of the next end step and you skip your next draw step",
                StringComparison.Ordinal))
            return [new DelayedReturnSelfSkipDrawEffect()];
        // "reveal the top card of your library and put it into your hand. You lose life equal to that
        // card's mana value if Caustic Bronco isn't saddled. Otherwise, each opponent loses that much
        // life." (Caustic Bronco).
        if (text.Equals("reveal the top card of your library and put it into your hand. You lose life equal to that card's mana value if Caustic Bronco isn't saddled. Otherwise, each opponent loses that much life",
                StringComparison.Ordinal))
            return [new RevealTopLifeEffect()];
        // "it gains +1/+2 until end of turn. Then you may return any number of creatures that saddled
        // it this turn to their owner's hand." (Rambling Possum).
        if (text.Equals("it gains +1/+2 until end of turn. Then you may return any number of creatures that saddled it this turn to their owner's hand",
                StringComparison.Ordinal))
            return [new AttackSelfPumpEffect(1, 2), new RiderReturnChoiceEffect()];
        // "put a +1/+1 counter on target creature that saddled it this turn" (Giant Beaver).
        if (text.Equals("put a +1/+1 counter on target creature that saddled it this turn",
                StringComparison.Ordinal))
            return [new RiderCounterChoiceEffect()];
        // "that Mount or Vehicle gains flying until end of turn" (Canyon Vaulter).
        if (text.Equals("that Mount or Vehicle gains flying until end of turn", StringComparison.Ordinal))
            return [new CrewedVehicleGrantEffect(0, 0, [MagicKeywords.Flying])];
        // "that Mount or Vehicle gets +2/+0 and gains trample until end of turn" (Reckless Velocitaur).
        if (text.Equals("that Mount or Vehicle gets +2/+0 and gains trample until end of turn", StringComparison.Ordinal))
            return [new CrewedVehicleGrantEffect(2, 0, [MagicKeywords.Trample])];
        // "choose a nonlegendary creature that saddled it this turn and create a tapped and attacking
        // token that's a copy of it. Sacrifice that token at the beginning of the next end step.
        // Repeat this process once." (Calamity, Galloping Inferno).
        if (text.Equals("choose a nonlegendary creature that saddled it this turn and create a tapped and attacking token that's a copy of it. Sacrifice that token at the beginning of the next end step. Repeat this process once",
                StringComparison.Ordinal))
            return [new CalamityCopyChoiceEffect()];
        // "at end of combat, exile it and up to one creature that saddled it this turn, then return
        // those cards to the battlefield under their owner's control." (Fortune, Loyal Steed).
        if (text.Equals("at end of combat, exile it and up to one creature that saddled it this turn, then return those cards to the battlefield under their owner's control",
                StringComparison.Ordinal))
            return [new FortuneChoiceEffect()];
        // "you may exile eight cards from your graveyard. If you do, this creature becomes prepared" (Emeritus of Ideation).
        if (ExileToBecomePrepared().Match(text) is { Success: true } exileToBecome
            && Number(exileToBecome.Groups["n"].Value) is { } exileCount)
            return [new ExileFromGraveyardBecomePreparedEffect(exileCount)];
        // "each instant and sorcery card in your graveyard gains flashback until end of turn. The
        // flashback cost is equal to its mana cost." (Past in Flames, Backdraft Hellkite).
        if (text.Equals("each instant and sorcery card in your graveyard gains flashback until end of turn. The flashback cost is equal to its mana cost",
                StringComparison.Ordinal))
            return [new GrantFlashbackAllEffect()];
        // "you may sacrifice a creature that saddled it this turn. If you do, draw X cards, then put
        // up to X land cards from your hand onto the battlefield tapped, where X is the sacrificed
        // creature's power." (The Gitrog, Ravenous Ride).
        if (text.Equals("you may sacrifice a creature that saddled it this turn. If you do, draw X cards, then put up to X land cards from your hand onto the battlefield tapped, where X is the sacrificed creature's power",
                StringComparison.Ordinal))
            return [new GitrogSacrificeChoiceEffect()];
        // (The "create X ... tokens with \"...\"" body is read in Read() before the quoted-text merge.)
        // "you lose 4 life unless you attacked with a creature this turn" (Bellowing Saddlebrute).
        if (LoseUnlessAttacked().Match(text) is { Success: true } loseUnless
            && Number(loseUnless.Groups["n"].Value) is { } loseAmount)
            return [new LoseLifeUnlessAttackedEffect(loseAmount)];
        if (ReadLoseUnlessOpponentLow(text) is { } loseUnlessLow) return [loseUnlessLow];
        // "return ~ from your graveyard to your hand": the card moves itself out of its graveyard (GraveyardSelfReturn, CR 113.6k).
        if (GraveyardSelfReturn.Read(text, who => IsSelf(who, cardName)) is { } selfReturn) return [selfReturn];
        // "each opponent loses N life. You gain life equal to the life lost this way.": one drain.
        if (DrainEach().Match(text) is { Success: true } drainEach && Number(drainEach.Groups["n"].Value) is { } drained)
            return [new DrainEachEffect(drained, drainEach.Groups["who"].Value == "each opponent")];
        // Impulse draw: "exile the top card of your library. You may play that card this turn."
        if (ImpulseExileEffect.Read(text) is { } impulse) return [impulse];
        // "exile the top card of that player's library. You may cast that card ..." (Ramirez DePietro, Cunning Rhetoric).
        if (EventPlayerImpulseEffect.Read(text) is { } eventImpulse) return [eventImpulse];
        // "create a Treasure token and exile the top card of that player's library. Until end of turn, you may cast that card."
        // (Ragavan): one plain clause, then the event player's impulse grant.
        if (text.IndexOf(" and exile the top card of that player's library. ", StringComparison.Ordinal) is > 0 and var impulseAt
            && EventPlayerImpulseEffect.Read(text[(impulseAt + " and ".Length)..]) is { } ledImpulse
            && Read(text[..impulseAt] + ".", cardName) is [EffectComponent lead]
            && !IsQuestion(lead) && lead is not (InterveningIfGate or OptionalTriggerEffect))
            return [lead, ledImpulse];
        // "discover N": the whole body (Cascade).
        if (Cascade.ReadDiscover(text + ".") is { } discover) return [discover];
        // Fabricate: "put N +1/+1 counters on it or create N 1/1 colorless Servo artifact creature tokens" - one side, chosen.
        if (CountersOrTokens().Match(text) is { Success: true } either && IsSelf(either.Groups["who"].Value, cardName)
            && Number(either.Groups["n"].Value) is { } counters && counters <= 10
            && SpellInterpreter.ReadBody("Create " + either.Groups["tokens"].Value + ".") is { Targets.Count: 0, Effects: [CreateTokenEffect
                { Tapped: false, CounterType: null, CounterAmount: null } tokens] })
            return [new EitherOrEffect($"put {either.Groups["n"].Value} +1/+1 counter{(counters == 1 ? "" : "s")} on it",
                Enumerable.Range(0, counters).Select(_ => (IEffect)new PlusOneCounterOnSourceEffect()).ToArray(),
                "create " + either.Groups["tokens"].Value, [tokens])];
        // Fading and Vanishing upkeeps (FadingVanishing): one counter off the source, then the sacrifice.
        if (RemoveOrSacrifice().Match(text) is { Success: true } fade && IsSelf(fade.Groups["a"].Value, cardName) && IsSelf(fade.Groups["b"].Value, cardName))
            return [new RemoveCounterOrSacrificeEffect(fade.Groups["kind"].Value, fade.Groups["last"].Success)];
        // "sacrifice a creature other than ~. If you can't, ~ deals N damage to you."
        if (SacrificeOrDamage().Match(text) is { Success: true } orDamage && OwnPermanentKinds.IsKnown(orDamage.Groups["kind"].Value)
            && (!orDamage.Groups["other"].Success || IsSelf(orDamage.Groups["other"].Value, cardName)) && IsSelf(orDamage.Groups["who"].Value, cardName))
            return [new SacrificeOwnPermanentEffect(orDamage.Groups["kind"].Value, orDamage.Groups["other"].Success,
                int.Parse(orDamage.Groups["n"].Value, CultureInfo.InvariantCulture), false, [])];
        // "you may sacrifice a <kind>. If you do, <instructions>."
        if (MaySacrifice().Match(text) is { Success: true } maySacrifice)
        {
            var kind = maySacrifice.Groups["kind"].Value;
            var rest = maySacrifice.Groups["rest"].Value;
            return (maySacrifice.Groups["another"].Value == "another" ? kind == "creature" : OwnPermanentKinds.IsKnown(kind))
                && Read(char.ToLowerInvariant(rest[0]) + rest[1..] + ".", cardName) is { Count: > 0 } then
                && then.All(effect => effect is not (ResolutionChoiceEffect or OptionalTriggerEffect or OptionalPaymentEffect or EntryScryEffect
                    or SurveilEffect or ProliferateEffect))
                ? [new SacrificeOwnPermanentEffect(kind, maySacrifice.Groups["another"].Value == "another", 0, true, then)] : null;
        }
        // "you may discard a card. If you do, <instructions>.": the discard is chosen on resolution.
        if (MayDiscard().Match(text) is { Success: true } mayDiscard)
        {
            var rest = mayDiscard.Groups["rest"].Value;
            return Read(char.ToLowerInvariant(rest[0]) + rest[1..] + ".", cardName) is { Count: > 0 } then
                && then.All(effect => !IsQuestion(effect))
                ? [new MayDiscardThenEffect(then)] : null;
        }
        // "sacrifice ~ unless you pay <mana>." as the whole body: a payment question; declining sacrifices the source.
        if (text.StartsWith("sacrifice ", StringComparison.Ordinal) && SacrificeUnlessCardsEffect.Read(text, who => IsSelf(who, cardName)) is { } unlessCards)
            return [unlessCards];
        if (text.StartsWith("sacrifice ", StringComparison.Ordinal) && text.Contains(" unless you pay {", StringComparison.Ordinal))
            return OptionalPaymentEffect.ReadSacrificeUnless(text, who => IsSelf(who, cardName)) is { } upkeep ? [upkeep] : null;
        // "you may pay {E}{E}. If you do, <instructions>.": a yes/no question whose yes pays the energy (PayEnergyThenEffect).
        if (MayPayEnergy().Match(text) is { Success: true } mayEnergy && Energy.Count(mayEnergy.Groups["e"].Value) is { } energy)
        {
            var rest = mayEnergy.Groups["rest"].Value;
            return Read(char.ToLowerInvariant(rest[0]) + rest[1..] + ".", cardName) is { Count: > 0 } then && then.All(effect => !IsQuestion(effect))
                ? [new OptionalTriggerEffect([new PayEnergyThenEffect(energy, then)])] : null;
        }
        // "you may pay N life. If you do, <instructions>.": a yes/no question whose yes pays the life (PayLifeThenEffect).
        if (MayPayLife().Match(text) is { Success: true } mayLife && Number(mayLife.Groups["n"].Value) is > 0 and var life)
        {
            var rest = mayLife.Groups["rest"].Value;
            return Read(char.ToLowerInvariant(rest[0]) + rest[1..] + ".", cardName) is { Count: > 0 } then && then.All(effect => !IsQuestion(effect))
                ? [new OptionalTriggerEffect([new PayLifeThenEffect(life, then)])] : null;
        }
        // "you may draw two additional cards. If you do, choose two cards in your hand drawn
        // this turn. For each of those cards, pay 4 life or put the card on top of your
        // library." (Sylvan Library's draw-step process).
        if (text is "you may draw two additional cards. If you do, choose two cards in your hand drawn this turn. For each of those cards, pay 4 life or put the card on top of your library")
            return [new SylvanLibraryEffect()];
        // "each opponent can't cast instant and sorcery spells during that player's next turn." (Azor).
        if (text == "each opponent can't cast instant and sorcery spells during that player's next turn")
            return [new AzorsLawEffect()];
        // "that player may pay {N}. If they do, untap the creature." (Paralyze's aura upkeep):
        // the event player (the enchanted creature's controller) pays to untap the host.
        // Dance of the Dead pays {1}{B} and says "that creature".
        if (ThatPlayerPayUntap().Match(text) is { Success: true } thatPlayerPay
            && OptionalPaymentEffect.ParseCost(thatPlayerPay.Groups["cost"].Value) is { TotalRequired: > 0 } thatPlayerCost)
            return [new OptionalPaymentEffect(thatPlayerCost, thatPlayerPay.Groups["cost"].Value, [new UntapEnchantedCreatureEffect()], eventPayer: true)];
        // "you may pay {X}, where X is less than or equal to the amount of life you gained. If
        // you do, draw X cards." (Well of Lost Dreams): the event amount caps the announced X.
        if (text == "you may pay {X}, where X is less than or equal to the amount of life you gained. If you do, draw X cards")
            return [new OptionalPaymentEffect(new MagicMana.ManaCost(0, []), "{X}",
                [new DrawCardsEffect(new AnnouncedXValue())], capAtEventAmount: true)];
        // "add {...}[ and you gain N life]. Until end of turn, this mana doesn't empty ... as steps and phases end."
        if (RetainedManaText().Match(text) is { Success: true } retainedMana
            && BuildRetainedMana(retainedMana, out var retainedEffects))
            return [new RetainedManaEffect(retainedEffects)];
        if (RetainedManaWordText().Match(text) is { Success: true } retainedWord
            && BuildRetainedMana(retainedWord, out var retainedWordEffects))
            return [new RetainedManaEffect(retainedWordEffects)];
        if (EventPlayerRetainedManaText().Match(text) is { Success: true } eventRetained
            && BuildManaSymbolList(eventRetained.Groups["symbols"].Value) is { Count: > 0 } eventMana)
            return [new EventPlayerRetainedManaEffect(eventMana)];
        if (ManaAndLifePayment.Read(text, rest => Read(rest, cardName)) is { } manaAndLife) return [manaAndLife];
        // "you may pay <mana>. If you do, <instructions>." as the whole body: an optional payment on resolution.
        if (text.StartsWith("you may pay {", StringComparison.Ordinal))
            return OptionalPaymentEffect.Read(text, rest => Read(rest, cardName)) is { } payment ? [payment] : null;
        // "<instructions> unless you pay <mana>." as the whole body: the instructions run when the payment is declined.
        if (OptionalPaymentEffect.ReadUnless(text, rest => Read(rest, cardName)) is { } unlessPayment) return [unlessPayment];
        // "<instructions> unless that player pays <mana>." / "that player may pay <mana>. If the player doesn't, <instructions>.": the event's player is asked.
        if (OptionalPaymentEffect.ReadEventUnless(text, cardName, rest => Read(rest, cardName)) is { } eventUnless) return [eventUnless];
        // "look at the top N cards of your library. ... put it into your hand. Put the rest on the bottom ...": one question.
        if (TopCardsPickEffect.Read(text) is { } topPick) return [topPick];
        // "create a 1/1 white Soldier creature token, then attach ~ to it." (Ancestral Blade): the Equipment onto the new token.
        if (TokenThenAttach().Match(text.Trim()) is { Success: true } tokenAttach
            && (tokenAttach.Groups["who"].Value == cardName || tokenAttach.Groups["who"].Value is "this Equipment"
                || cardName.Contains(',') && tokenAttach.Groups["who"].Value == cardName[..cardName.IndexOf(',')])
            && tokenAttach.Groups["token"].Value.StartsWith("a ", StringComparison.Ordinal)
            && TokenDefinitionReader.Read("Create " + tokenAttach.Groups["token"].Value + ".") is { } attachedToken)
            return [new CreateTokenThenAttachSourceEffect(attachedToken.DefinitionId)];
        // "sacrifice it unless you return a non-Lair land you control to its owner's hand" (Karoo cycle).
        if (KarooClause().Match(text) is { Success: true } karoo)
        {
            var subject = karoo.Groups["subject"].Value.Trim();
            if (subject.EndsWith(" you control", StringComparison.Ordinal)) subject = subject[..^" you control".Length].TrimEnd();
            if (PermanentSubject.Read(subject) is not null) return [new KarooReturnOrSacrificeEffect(subject)];
        }
        // "create a number of 1/1 black Vampire Knight creature tokens with lifelink equal to
        // the number of cards you've drawn this turn" (Elenda and Azor): the count clause rides
        // inside the token sentence, reshaped onto the X-token door (TokenSentence + PrintedXValue).
        if (NumberOfDrawnTokens().Match(text) is { Success: true } drawnTokens
            && TokenSentence.Read("create X " + drawnTokens.Groups["spec"].Value,
                "the number of cards you've drawn this turn") is { } drawnCreated)
            return [drawnCreated];
        // "create a 1/1 red Goblin creature token that's tapped and attacking" as the whole body:
        // the clause splitter would cut "tapped and attacking" apart, so the token sentence is read whole.
        if (TokenClause().Match(text) is { Success: true } wholeToken
            && !wholeToken.Groups["kind"].Value.Contains(" with ", StringComparison.Ordinal)
            && Number(wholeToken.Groups["n"].Value) is { } wholeMade
            && SpellInterpreter.ReadBody(text + ".") is { Targets.Count: 0, Effects: [CreateTokenEffect
                { CounterType: null, CounterAmount: null, Amount: StaticValue { Value: var wholeAmount } } wholeCreated] }
            && wholeAmount == wholeMade
            && wholeCreated.Tapped == (wholeToken.Groups["tapped"].Success || wholeToken.Groups["tapped2"].Success || wholeToken.Groups["attacking"].Success)
            && wholeCreated.Attacking == wholeToken.Groups["attacking"].Success)
            return [wholeCreated];
        // "reveal the top card of your library. If it's a land card, put it onto the battlefield. Otherwise, ..." (TopCardSort).
        if (TopCardSort.Read(text) is { } topSort) return [topSort];
        if (TopCardsReorderEffect.Read(text) is { } reorder) return [reorder];
        // "that player loses half their life, rounded up" as the whole body (its comma is not a clause boundary).
        if (LoseHalfLifeEffect.Read(text) is { } halfLife) return [halfLife];
        if (PileSplitEffect.Read(text) is { } piles) return [piles];
        if (RevealTopToHand.Read(text) is { } confidant) return [confidant];
        // "switch ~'s power and toughness until end of turn" as the whole body (its "and" is not a clause boundary).
        if (SwitchPowerToughness.IsSelfClause(text.TrimEnd('.'), cardName)) return [new SwitchSourcePowerToughnessEffect()];
        // "search your library for up to X Plains cards, where X is the number of players who control
        // more lands than you" (Oreskos Explorer): the counted search (OreskosSearchEffect).
        if (OreskosSearch().Match(text) is { Success: true } oreskos)
            return [new OreskosSearchEffect(char.ToUpperInvariant(oreskos.Groups["kind"].Value[0]) + oreskos.Groups["kind"].Value[1..])];
        // "[you may] search your library for a card named ~ ...": the named-card search (NamedLibrarySearch).
        if (NamedLibrarySearch.Read(text + ".", cardName) is { } namedSearch) return [namedSearch];
        // "[you may] search your library for a Goblin card, reveal it, put it into your hand, then shuffle": one bounded search.
        if (LibrarySearchClause.Read(text) is { } search) return [search];
        if (RevealTakeAllEffect.Read(text) is { } takeAll) return [takeAll];
        // "you may draw a card. If you do, discard a card." - an optional loot: having drawn, the discard always follows.
        if (OptionalLoot().Match(text) is { Success: true } loot && Number(loot.Groups["d"].Value) is { } drawn
            && Number(loot.Groups["x"].Value) is { } discarded)
            return [new OptionalTriggerEffect([new DrawCardsEffect(drawn), new DiscardEffect(discarded)])];
        // "~ deals N damage to each opponent" (Syr Konrad, the Grim).
        if (DamageEachOpponentBody().Match(text) is { Success: true } eachOpponent
            && IsSelf(eachOpponent.Groups["who"].Value, cardName)
            && int.TryParse(eachOpponent.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var eachAmount))
            return [new DamageEachOpponentEffect(eachAmount)];
        // "~ deals N damage to each player" (Rumbling Slum).
        if (DamageEachPlayerBody().Match(text) is { Success: true } eachPlayer
            && IsSelf(eachPlayer.Groups["who"].Value, cardName)
            && int.TryParse(eachPlayer.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var eachPlayerAmount))
            return [new DamageEachPlayerEffect(eachPlayerAmount)];
        // "destroy enchanted permanent" (Quiet Disrepair).
        if (string.Equals(text.Trim().TrimEnd('.'), "destroy enchanted permanent", StringComparison.OrdinalIgnoreCase))
            return [new DestroyEnchantedPermanentEffect()];
        if (text is "put a +1/+1 counter on that creature")
            return [new EventObjectCounterEffect()];
        // "it gains haste until end of turn and you draw two cards" (Tyvar Kell's emblem): the
        // cast spell gains the keyword, then the draw.
        if (ItGainsAndDraws().Match(text) is { Success: true } gainsDraws
            && KeywordGrants.Parse(gainsDraws.Groups["kw"].Value) is { Count: > 0 } gainsKeywords
            && Number(gainsDraws.Groups["n"].Value) is { } gainsDrawn)
            return gainsKeywords.Select(keyword => (IEffect)new EventSpellGrantKeywordEffect(keyword))
                .Append(new DrawCardsEffect(gainsDrawn)).ToArray();
        // "you may draw a card. If you do, ~ assigns no combat damage this turn." (Ophidian):
        // the stamp stands inside the optional, so declining keeps the combat damage.
        if (OptionalDrawNoCombatDamage().Match(text) is { Success: true } noDamage && IsSelf(noDamage.Groups["who"].Value, cardName)
            && Number(noDamage.Groups["d"].Value) is { } drawnNoDamage)
            return [new OptionalTriggerEffect([new DrawCardsEffect(drawnNoDamage), new AssignNoCombatDamageEffect()])];
        // "this creature gets +P/+T until end of turn. If five or more mana was spent to cast
        // that spell, <payoff>" (the Opus family).
        if (OpusBody().Match(text) is { Success: true } opus
            && int.TryParse(opus.Groups["p"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var opusPower)
            && int.TryParse(opus.Groups["t"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var opusToughness)
            && (opus.Groups["payoff"].Value.ToLowerInvariant() switch
            {
                "create a token that's a copy of this creature" => OpusPayoff.CopySelf,
                "exile the top card of your library. you may play that card until the end of your next turn" => OpusPayoff.ImpulseTop,
                "this creature also gains double strike until end of turn" => OpusPayoff.DoubleStrike,
                "put three +1/+1 counters on this creature instead" => OpusPayoff.CountersInstead,
                _ => (OpusPayoff)(-1),
            }) is var opusPayoff and >= OpusPayoff.CopySelf)
            return [new OpusCastEffect(opusPower, opusToughness, opusPayoff)];
        // "exile up to two target cards from that player's graveyard" (Skullsnatcher).
        if (text == "exile up to two target cards from that player's graveyard")
            return [new ExileUpToTwoFromEventPlayerGraveyardEffect()];
        // "that creature's controller may draw a card" (Fecundity): the dying creature's
        // controller answers (EventPlayer.cs: an optional wrapping an event-player effect asks
        // the event player).
        if (text == "that creature's controller may draw a card")
            return [new OptionalTriggerEffect([new EventPlayerDrawEffect(1)])];
        // "creatures you control gain trample and get +X/+X until end of turn, where X is the
        // number of creatures you control" (Craterhoof Behemoth): X is counted first, then the
        // keyword grant lands (the Overwhelming Stampede order).
        if (text == "creatures you control gain trample and get +X/+X until end of turn, where X is the number of creatures you control")
            return [new ModifyControlledCreatureStatsByValueEffect(new NumberOfCreaturesYouControl()),
                new ModifyControlledCreatureStatsEffect(0, 0, ControlledCreatureStatFilter.All, MagicKeywords.Trample)];
        // "exile the top card of each opponent's library. Until end of turn, you may cast ...
        // spending mana of any color" (Nassari, Dean of Expression / Stolen Strategy).
        if (ExileOpponentsTop().IsMatch(text))
            return [new ExileOpponentsTopCastAnyColorEffect()];
        // "exile the top card of each player's library, then you may cast any number of nonland cards exiled
        // this way / spells from among those cards without paying their mana costs" (Etali, Primal Storm).
        if (EtaliBody().IsMatch(text))
            return [new EtaliExileCastEffect()];
        // "you may put an Angel, Demon, or Dragon creature card from your hand onto the battlefield tapped and
        // attacking that opponent" (Kaalia of the Vast): the effect carries its own decline option.
        if (PutFromHandAttackingClause().Match(text) is { Success: true } putFromHand)
            return [new PutFromHandAttackingEffect(putFromHand.Groups["kinds"].Value
                .Split([", ", " or "], StringSplitOptions.RemoveEmptyEntries).Select(kind => kind.Trim()).ToArray())];
        // "you may move any number of +1/+1 counters from ~ onto other creatures" (Forgotten Ancient): the
        // move effect carries its own decline option, so it is not wrapped in an optional instruction.
        if (MoveCountersFromSourceClause().Match(text) is { Success: true } moveWhole && IsSelf(moveWhole.Groups["src"].Value, cardName))
            return [new MoveCountersFromSourceEffect()];
        // "you may return another permanent you control to its owner's hand.": the decline is an option of the
        // resolution choice itself (CR 608.2d), not a second yes/no question before it.
        if (text.StartsWith("you may return ", StringComparison.Ordinal)
            && text["you may ".Length..] is var returnRest
            && Read(returnRest + ".", cardName) is [ReturnOwnPermanentEffect { Optional: false } returnOwn])
            return [new ReturnOwnPermanentEffect(returnOwn.PermanentKind, returnOwn.ExcludeSource, optional: true)];
        // "you may discard all the cards in your hand. If you do, draw that many cards." (Forgotten Creation).
        // "you may discard your hand. If you do, draw three cards." (Phyrexian Dragon Engine).
        if (text is "you may discard all the cards in your hand. If you do, draw that many cards"
            || text is "you may discard your hand. If you do, draw that many cards")
            return [new OptionalTriggerEffect([new HandWheelEffect(HandWheelDraw.SameAsOwn, controllerOnly: true)])];
        if (OptionalDiscardHandDraw().Match(text) is { Success: true } optionalWheel
            && Number(optionalWheel.Groups["n"].Value) is > 0 and <= 20 and var optionalWheelCount)
            return [new OptionalTriggerEffect([new HandWheelEffect(HandWheelDraw.Fixed, controllerOnly: true, fixedDraw: optionalWheelCount)])];
        // "you may <instruction>." as the whole body: a yes/no question on resolution (OptionalTriggerEffect).
        // "mya" is a known catalogue typo (e.g. Ninja of the Deep Hours, Planechase Anthology).
        var mayPrefix = text.StartsWith("you may ", StringComparison.Ordinal) ? "you may "
            : text.StartsWith("you mya ", StringComparison.Ordinal) ? "you mya " : null;
        if (mayPrefix is not null)
            return Read((MayHave.Rewrite(text[mayPrefix.Length..]) ?? text[mayPrefix.Length..]) + ".", cardName) is { Count: > 0 } inner
                && inner.All(effect => effect is not (EntryScryEffect or SurveilEffect or ProliferateEffect or ResolutionChoiceEffect or EachPlayerSacrificeEffect or EventPlayerSacrificeEffect or OptionalTriggerEffect))
                ? [new OptionalTriggerEffect(inner)] : null;
        // "it deals X damage to each opponent, where X is the number of noncreature, nonland cards in your graveyard."
        if (DamageEachOpponentWhereX().Match(text) is { Success: true } eachDamage
            && (eachDamage.Groups["who"].Value is "it" || IsSelf(eachDamage.Groups["who"].Value, cardName))
            && ForEachCount.ReadNumberOf(eachDamage.Groups["what"].Value, cardName, onBattlefield: false) is { } eachCount)
            return [new DamageEachOpponentForEachEffect(eachDamage.Groups["what"].Value, eachCount)];
        // "you draw X cards and you lose X life, where X is the number of Vampires you control": counted player instructions.
        if (WhereXBody().Match(text) is { Success: true } whereX
            && ForEachCount.ReadNumberOf(whereX.Groups["what"].Value, cardName, onBattlefield: false) is { } xCount)
        {
            var xEffects = new List<IEffect>();
            foreach (var clause in whereX.Groups["body"].Value.Split(" and "))
            {
                if (clause is "you draw X cards" or "draw X cards")
                    xEffects.Add(new CountedGainOrDrawEffect(true, 1, whereX.Groups["what"].Value, xCount));
                else if (clause is "you gain X life" or "gain X life")
                    xEffects.Add(new CountedGainOrDrawEffect(false, 1, whereX.Groups["what"].Value, xCount));
                else if (clause is "you lose X life" or "lose X life")
                    xEffects.Add(new CountedGainOrDrawEffect(false, 1, whereX.Groups["what"].Value, xCount, lose: true));
                else return null;
            }
            return xEffects;
        }
        // "it gets +1/+1 until end of turn for each other attacking Goblin" / "you gain 1 life for each Elf you control" /
        // "draw a card for each creature you control with a +1/+1 counter on it": one counted instruction (ForEachCount).
        if (ForEachBody().Match(text) is { Success: true } forEach
            && ForEachCount.Read(forEach.Groups["what"].Value, cardName, onBattlefield: forEach.Groups["who"].Success) is { } count)
        {
            var counted = forEach.Groups["what"].Value;
            if (forEach.Groups["who"].Success && IsSelf(forEach.Groups["who"].Value, cardName)
                && int.TryParse(forEach.Groups["p"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var eachPower)
                && int.TryParse(forEach.Groups["t"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var eachToughness)
                && (eachPower != 0 || eachToughness != 0))
                return [new CountedSelfPumpEffect(eachPower, eachToughness, counted, count)];
            if (forEach.Groups["gain"].Success && int.TryParse(forEach.Groups["gain"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var eachLife) && eachLife > 0)
                return [new CountedGainOrDrawEffect(false, eachLife, counted, count)];
            if (forEach.Groups["draw"].Success) return [new CountedGainOrDrawEffect(true, 1, counted, count)];
            return null;
        }
        // "~ gets +4/+4 and gains trample until end of turn": the source's pump and keywords together (the clause splitter would
        // cut the keyword grant from its subject).
        if (SelfPumpAndGains().Match(text.TrimEnd('.')) is { Success: true } both && IsSelf(both.Groups["who"].Value, cardName)
            && int.TryParse(both.Groups["p"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var bothPower)
            && int.TryParse(both.Groups["t"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var bothToughness)
            && bothPower + bothToughness > 0
            && KeywordGrants.Parse(both.Groups["keywords"].Value) is { Count: > 0 } bothKeywords && bothKeywords.All(SourceSelfBody.IsGrantable))
            return [new AttackSelfPumpEffect(bothPower, bothToughness), .. bothKeywords.Select(keyword => new GrantSourceKeywordEffect(keyword))];
        // "Elusive Spellfist gets +1/+0 until end of turn and can't be blocked this turn." / "Nivix Cyclops gets +3/+0
        // until end of turn and can attack this turn as though it didn't have defender."
        if (SelfPumpAndPermission().Match(text) is { Success: true } pumpPermission && IsSelf(pumpPermission.Groups["who"].Value, cardName)
            && int.TryParse(pumpPermission.Groups["p"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var permissionPower)
            && int.TryParse(pumpPermission.Groups["t"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var permissionToughness)
            && (permissionPower != 0 || permissionToughness != 0))
        {
            var permission = pumpPermission.Groups["permission"].Value;
            return [new AttackSelfPumpEffect(permissionPower, permissionToughness),
                permission.Contains("defender", StringComparison.Ordinal)
                    ? new SourceCanAttackIgnoringDefenderEffect()
                    : new SourceTurnRestrictionEffect(CannotBeBlockedThisTurnEffect.Kind, "this permanent can't be blocked this turn")];
        }
        // "Blistercoil Weird gets +1/+1 until end of turn. Untap it."
        if (SelfPumpThenUntap().Match(text) is { Success: true } pumpUntap && IsSelf(pumpUntap.Groups["who"].Value, cardName)
            && int.TryParse(pumpUntap.Groups["p"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var untapPower)
            && int.TryParse(pumpUntap.Groups["t"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var untapToughness)
            && (untapPower != 0 || untapToughness != 0))
            return [new AttackSelfPumpEffect(untapPower, untapToughness), new UntapSourceEffect()];
        // "Roving Keep gets +2/+0 and gains trample until end of turn. It can attack this turn as though it didn't have defender."
        if (SelfPumpGainsThenAttack().Match(text) is { Success: true } pumpGainsAttack && IsSelf(pumpGainsAttack.Groups["who"].Value, cardName)
            && int.TryParse(pumpGainsAttack.Groups["p"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var gainsPower)
            && int.TryParse(pumpGainsAttack.Groups["t"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var gainsToughness)
            && KeywordGrants.Parse(pumpGainsAttack.Groups["keywords"].Value) is { Count: > 0 } pumpGainsKeywords
            && pumpGainsKeywords.All(SourceSelfBody.IsGrantable))
            return [new AttackSelfPumpEffect(gainsPower, gainsToughness),
                .. pumpGainsKeywords.Select(keyword => new GrantSourceKeywordEffect(keyword)),
                new SourceCanAttackIgnoringDefenderEffect()];
        // "Until end of turn, Gargoyle Sentinel loses defender and gains flying."
        if (UntilEotLosesAndGains().Match(text) is { Success: true } losesGains && IsSelf(losesGains.Groups["who"].Value, cardName)
            && LoseSourceKeywordEffect.RemovableKeywords.Contains(losesGains.Groups["lost"].Value, StringComparer.OrdinalIgnoreCase)
            && KeywordGrants.Parse(losesGains.Groups["keywords"].Value) is { Count: > 0 } losesGainsKeywords
            && losesGainsKeywords.All(SourceSelfBody.IsGrantable))
            return [new LoseSourceKeywordEffect(losesGains.Groups["lost"].Value),
                .. losesGainsKeywords.Select(keyword => new GrantSourceKeywordEffect(keyword))];
        // "untap Pristine Skywise. It gains protection from the color of your choice until end of turn."
        if (Regex.Match(text, @"\Auntap (?<who>.+?)\. It gains protection from the color of your choice until (?:the )?end of turn\z", RegexOptions.CultureInvariant) is { Success: true } untapProtection
            && IsSelf(untapProtection.Groups["who"].Value, cardName))
            return [new UntapSourceEffect(), new ChosenColorProtectionEffect(false)];
        // "put two +1/+1 counters on ~. It gains menace until end of turn" / "untap ~ and it gains flying ...": the pronoun names the
        // source, so the sentence is read with the source's name in its place.
        if (WithSelfPronouns(text, cardName) is { } pronounless && Read(pronounless, cardName) is { Count: > 0 } pronounlessRead) return pronounlessRead;
        // "shuffle your hand and graveyard into your library, then draw seven cards" (Midnight Clock): the
        // clause splitter would cut "hand and graveyard" apart, so the whole sentence reads at once.
        if (text is "shuffle your hand and graveyard into your library, then draw seven cards")
            return [new ShuffleHandAndGraveyardEffect(), new DrawCardsEffect(7)];
        // "draw a card for each creature you control with a +1/+1 counter on it. Those creatures gain indestructible until end of turn" (Inspiring Call).
        if (InspiringCallBody().Match(text) is { Success: true })
            return [new InspiringCallEffect()];
        // "each opponent reveals cards from the top of their library until they reveal a land card, then puts those cards into their graveyard" (Consuming Aberration).
        if (text is "each opponent reveals cards from the top of their library until they reveal a land card, then puts those cards into their graveyard")
            return [new RevealUntilLandMillEffect()];
        // "that player chooses up to two creatures they control, then sacrifices the rest" (Archfiend of Depravity).
        if (text is "that player chooses up to two creatures they control, then sacrifices the rest")
            return [new SacrificeAllButChosenCreaturesEffect()];
        // "Power Surge deals X damage to that player, where X is the number of untapped lands they controlled at the beginning of this turn".
        if (PowerSurgeBody().Match(text) is { Success: true } surge && surge.Groups["who"].Value == cardName)
            return [new PowerSurgeDamageEffect()];
        // "destroy target nonartifact creature that player controls of their choice. It can't be regenerated" (The Abyss).
        if (text is "destroy target nonartifact creature that player controls of their choice. it can't be regenerated"
            or "destroy target nonartifact creature that player controls of their choice. It can't be regenerated")
            return [new DestroyChosenCreatureEffect()];
        // "Erg Raiders deals 2 damage to you unless it came under your control this turn".
        if (SourceDamageUnlessEntered().Match(text) is { Success: true } bite && IsSelf(bite.Groups["who"].Value, cardName)
            && int.TryParse(bite.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var biteAmount))
            return [new SourceDamageToControllerUnlessEnteredEffect(biteAmount)];
        // "unless you pay {B}{B}{B}, tap Demonic Hordes and sacrifice a land of an opponent's choice" (Demonic Hordes).
        if (HordesUpkeepBody().Match(text) is { Success: true } hordes && IsSelf(hordes.Groups["who"].Value, cardName)
            && hordes.Groups["cost"].Value == "{B}{B}{B}")
            return [new DemonicHordesUpkeepEffect()];
        // "tap Carnophage unless you pay 1 life" (Carnophage): self-upkeep tax.
        if (System.Text.RegularExpressions.Regex.Match(text, @"\Atap (?<self>.+) unless you pay (?<life>\d+) life\.?\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant) is { Success: true } tapLife
            && IsSelf(tapLife.Groups["self"].Value, cardName)
            && int.TryParse(tapLife.Groups["life"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var tapLifeAmount) && tapLifeAmount > 0)
            return [new TapSelfUnlessPayLifeUpkeepEffect(tapLifeAmount)];
        // "put a +1/+1 counter on each creature you control. Those creatures gain vigilance until end of turn" (Felidar Retreat's second landfall mode).
        if (text is "put a +1/+1 counter on each creature you control. Those creatures gain vigilance until end of turn"
            or "put a +1/+1 counter on each creature you control. those creatures gain vigilance until end of turn")
            return [new PutCounterOnControlledCreaturesEffect(),
                new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.ControlledCreatures, 0, MagicKeywords.Vigilance)];
        // "each opponent loses x life, where x is your devotion to black. you gain life equal to the life lost this way" (Gray Merchant of Asphodel).
        if (DevotionDrainBody().Match(text) is { Success: true } devotion)
            return [new DevotionDrainEffect(devotion.Groups["color"].Value.ToLowerInvariant())];
        // "draw a card for each equipped attacking creature you control. Then if ~ has power 7 or greater, create two Treasure tokens." (Cloud, Ex-SOLDIER)
        if (EquipmentAttachBodies.ReadAttackDraw(text, cardName) is { } equippedDraw) return equippedDraw;
        // "create a 0/1 green Plant creature token. If you control seven or more lands with different names, create a 2/2 black Zombie creature token instead." (The Necrobloom)
        if (TokenInsteadByLandNamesEffect.Read(text) is { } byLandNames) return [byLandNames];
        // "create a 1/1 green Insect creature token. If you control six or more lands, create a token that's a copy of Scute Swarm instead" (Scute Swarm).
        if (ScuteSwarmBody().Match(text) is { Success: true } swarm
            && (swarm.Groups["name"].Value.Equals(cardName, StringComparison.OrdinalIgnoreCase)
                || swarm.Groups["name"].Value.Equals("this creature", StringComparison.OrdinalIgnoreCase))
            && TokenDefinitionReader.Read("Create a 1/1 green Insect creature token.") is { } insect)
            return [new ScuteSwarmLandfallEffect(insect.DefinitionId)];
        // "create a 1/1 colorless Thopter artifact creature token with flying. That token gains haste until end of turn" (Loyal Apprentice).
        if (text is "create a 1/1 colorless Thopter artifact creature token with flying. That token gains haste until end of turn"
            && TokenDefinitionReader.Read("Create a 1/1 colorless Thopter artifact creature token with flying.") is { } thopter)
            return [new CreateTokenWithHasteEffect(thopter.DefinitionId)];
        // "put a +1/+1 counter on Oran-Rief Hydra. If that land is a Forest, put two +1/+1 counters on Oran-Rief Hydra instead" (Oran-Rief Hydra).
        if (EnteredLandCountersBody().Match(text) is { Success: true } hydra
            && (hydra.Groups["who"].Value.Equals(cardName, StringComparison.OrdinalIgnoreCase)
                || hydra.Groups["who"].Value.Equals("this creature", StringComparison.OrdinalIgnoreCase))
            && hydra.Groups["who2"].Value == hydra.Groups["who"].Value
            && Number(hydra.Groups["n1"].Value) is { } hydraNormal && Number(hydra.Groups["n2"].Value) is { } hydraSubtype
            && hydraSubtype > hydraNormal
            && EnchantedLandType.BasicTypes.Contains(hydra.Groups["subtype"].Value))
            return [new EnteredLandSubtypeCountersEffect(hydraNormal, hydraSubtype, hydra.Groups["subtype"].Value)];
        // "draw three cards. Then discard two cards unless you discard an artifact card" (Thirst for Knowledge).
        if (DrawDiscardUnless().Match(text) is { Success: true } thirst
            && Number(thirst.Groups["draw"].Value) is { } thirstDrawn
            && DiscardUnlessKindEffect.MatcherOf(thirst.Groups["kind"].Value) is not null)
            return [new DrawCardsEffect(thirstDrawn),
                new DiscardUnlessKindEffect(Number(thirst.Groups["discard"].Value) ?? 2, thirst.Groups["kind"].Value)];
        // "incubate X, where X is that spell's mana value" (cast triggers) / "where X is its power" (dies triggers).
        if (text.Equals("incubate X, where X is that spell's mana value", StringComparison.Ordinal))
            return [new IncubateEffect(new EventSpellManaValue())];
        if (text.Equals("incubate X, where X is its power", StringComparison.Ordinal))
            return [new IncubateEffect(new SourcePowerValue())];
        // "mill two cards, then incubate X, where X is the number of creature cards in your graveyard" (Blight Titan).
        if (IncubateMillBody().Match(text) is { Success: true } incubateMill
            && Number(incubateMill.Groups["m"].Value) is { } milledCards)
            return [new MillSelfEffect(milledCards), new IncubateEffect(new CountCreatureCardsInGraveyard())];
        // "manifest the top card of your library, then put a +1/+1 counter on it" as the whole body (the clause
        // splitter would cut it at ", then"): manifest, then counters on the manifested permanent.
        if (ManifestTop().Match(text) is { Success: true } manifestWhole)
        {
            var whole = new List<IEffect> { new ManifestTopEffect(manifestWhole.Groups["n"].Value == "card" ? 1 : 2) };
            if (manifestWhole.Groups["c"].Success && Number(manifestWhole.Groups["c"].Value) is { } wholeCounters)
                whole.Add(new CounterOnManifestedEffect(wholeCounters));
            return whole;
        }
        // Several independent sentences ("Draw a card. Each opponent loses 1 life."): each read on its own, in order. A sentence
        // that refers back to an earlier one ("it", "that card", "this way", "If you do") is not independent, except a
        // "Then if <condition>, <instruction>" sentence, whose instruction runs only while the condition holds.
        if (Sentences(text) is { Length: > 1 and <= 3 } sentences
            && sentences.Skip(1).All(sentence => !BackReference().IsMatch(sentence) || ThenIfSentence().IsMatch(sentence)))
        {
            var sequence = new List<IEffect>();
            for (var i = 0; i < sentences.Length; i++)
            {
                var sentence = sentences[i];
                if (i > 0 && ThenIfSentence().Match(sentence) is { Success: true } thenIf
                    && InterveningIfGate.ReadStateCondition(thenIf.Groups["cond"].Value, cardName) is { } holds)
                {
                    var rest = thenIf.Groups["rest"].Value;
                    var loweredRest = char.ToLowerInvariant(rest[0]) + rest[1..];
                    if (Read(loweredRest + ".", cardName) is not { Count: > 0 } inner
                        || inner.Any(IsQuestion) || inner.Any(effect => effect is InterveningIfGate)) return null;
                    sequence.Add(new ConditionalClauseEffect(holds, inner));
                    continue;
                }
                var named = cardName.Length > 0 && (sentence.StartsWith(cardName, StringComparison.Ordinal)
                    || cardName.Contains(',') && sentence.StartsWith(cardName[..cardName.IndexOf(',')], StringComparison.Ordinal));
                var lowered = named ? sentence : char.ToLowerInvariant(sentence[0]) + sentence[1..];
                if (Read(lowered + ".", cardName) is not { Count: > 0 } part) return null;
                // Only the last sentence may ask a question; an earlier question would be answered after the rest.
                if (i < sentences.Length - 1 && part.Any(IsQuestion)) return null;
                if (part.Any(effect => effect is InterveningIfGate)) return null;
                sequence.AddRange(part);
            }
            return WithTrailingScry(sequence);
        }
        // Whole-body instructions whose printed words the guard below would refuse verbatim:
        // "that spell deals damage to each opponent equal to the number of instant or sorcery spells you've cast this turn."
        if (text.Equals("that spell deals damage to each opponent equal to the number of instant or sorcery spells you've cast this turn",
                StringComparison.Ordinal))
            return [new CastSpellDealsDamageEffect()];
        // "each opponent loses life equal to the life they lost this turn." (Warlock Class level 3).
        if (text.Equals("each opponent loses life equal to the life they lost this turn", StringComparison.Ordinal))
            return [new LoseLifeLostThisTurnEffect()];
        // "attach target Equipment you control to up to one target creature you control." (Blacksmith's Talent level 2).
        if (text.Equals("attach target Equipment you control to up to one target creature you control", StringComparison.Ordinal))
            return [new AttachEquipmentPairChoiceEffect()];
        // "mill two cards, draw two cards, then discard two cards." (Does Machines): the comma between
        // the first two instructions is not a clause boundary the splitter knows.
        if (MillDrawDiscard().Match(text) is { Success: true } millDrawDiscard
            && Number(millDrawDiscard.Groups["mill"].Value) is { } seqMilled
            && Number(millDrawDiscard.Groups["draw"].Value) is { } seqDrawn
            && Number(millDrawDiscard.Groups["discard"].Value) is { } seqDiscarded)
            return [new MillSelfEffect(seqMilled), new DrawCardsEffect(seqDrawn), new DiscardEffect(seqDiscarded)];
        // "each opponent discards two cards unless they discard a nonland card." (Bandit's Talent).
        if (text.Equals("each opponent discards two cards unless they discard a nonland card", StringComparison.Ordinal))
            return [new OpponentDiscardUnlessEffect()];
        // "if that player has one or fewer cards in hand, they lose 2 life." (Bandit's Talent level 2).
        if (LoseLifeIfHandAtMost().Match(text) is { Success: true } lowHand
            && int.TryParse(lowHand.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var lifeLoss))
            return [new EventPlayerLoseLifeIfHandAtMostEffect(
                lowHand.Groups["hand"].Value is "one" ? 1 : int.Parse(lowHand.Groups["hand"].Value, NumberStyles.None, CultureInfo.InvariantCulture),
                lifeLoss)];
        // "reveal cards from the top of your library until you reveal an artifact card. Put that card
        // into your hand and the rest on the bottom of your library in a random order." (Artificer Class).
        if (RevealUntilKind().Match(text) is { Success: true } revealUntil)
            return [new RevealUntilKindToHandEffect(revealUntil.Groups["kind"].Value.Trim())];
        // "mill a card, then exile a card from your graveyard at random. You may play the exiled card this turn."
        if (text.Equals("mill a card, then exile a card from your graveyard at random. You may play the exiled card this turn",
                StringComparison.Ordinal))
            return [new MillExileRandomGraveyardEffect()];
        // "look at the top card of your library. You may reveal it if it's a land card. Create a 1/1 blue
        // Fish creature token if you revealed it this way. Then draw a card." (Fisher's Talent).
        if (text.Equals("look at the top card of your library. You may reveal it if it's a land card. Create a 1/1 blue Fish creature token if you revealed it this way. Then draw a card",
                StringComparison.Ordinal))
            return [new FisherUpkeepEffect()];
        // "exile the top card of your library. For as long as it remains exiled, it has "You may cast
        // this card from exile as long as you've cast another spell this turn."" (Monk Class level 3).
        if (text.Equals("exile the top card of your library. For as long as it remains exiled, it has \"You may cast this card from exile as long as you've cast another spell this turn",
                StringComparison.Ordinal))
            return [new MonkExileTopEffect()];
        // "exile the top card of that player's library face down. You may look at it for as long as it
        // remains exiled." (Rogue Class level 1).
        if (text.Equals("exile the top card of that player's library face down. You may look at it for as long as it remains exiled",
                StringComparison.Ordinal))
            return [new ExileTopOfEventLibraryFaceDownEffect()];
        // "each player creates a Food token" (Party Dude).
        if (text.Equals("each player creates a Food token", StringComparison.Ordinal))
            return [new EachPlayerFoodEffect()];
        // "search your library for a card, put it into your hand, shuffle, then discard a card at random."
        // (Cool but Rude level 3): the bounded search plus its random-discard tail as one body.
        if (text.Equals("search your library for a card, put it into your hand, shuffle, then discard a card at random",
                StringComparison.Ordinal)
            && LibrarySearchClause.Read("search your library for a card, put it into your hand, then shuffle") is { } anySearch)
            return [anySearch, new DiscardAtRandomEffect(1, null)];
        // "draw an additional card for each opponent who has one or fewer cards in hand." (Bandit's Talent level 3).
        if (DrawPerLowHandOpponent().Match(text) is { Success: true } drawLow)
            return [new DrawPerLowHandOpponentEffect(
                drawLow.Groups["hand"].Value is "one" ? 1 : int.Parse(drawLow.Groups["hand"].Value, NumberStyles.None, CultureInfo.InvariantCulture))];
        // "mill four cards, then you may return a non-Avatar creature card or a planeswalker card from your graveyard to your hand."
        // (Overlord of the Balemurk): mill first, then an optional graveyard choice.
        if (text.IndexOf(", then ", StringComparison.OrdinalIgnoreCase) is > 0 and var thenAt
            && MillMany().Match(text[..thenAt]) is { Success: true } millThenReturn
            && Number(millThenReturn.Groups["n"].Value) is { } millThenReturnCount
            && MayReturnNonAvatarOrPlaneswalker().IsMatch(text[(thenAt + ", then ".Length)..].Trim().TrimEnd('.')))
            return [new MillSelfEffect(millThenReturnCount), new OptionalGraveyardReturnEffect()];
        // "mill two cards, then you may return a creature card from your graveyard to your hand." (The Mending of Dominaria; its
        // first printing says "put the top two cards of your library into your graveyard"): mill, then an optional choice.
        if (Regex.Match(text, @"\A(?:mill (?<n>two|three) cards|put the top (?<n>two|three) cards of your library into your graveyard), then you may return a creature card from your graveyard to your hand\.?\z",
                RegexOptions.CultureInvariant | RegexOptions.IgnoreCase) is { Success: true } millCreature)
            return [new MillSelfEffect(millCreature.Groups["n"].Value.Equals("two", StringComparison.OrdinalIgnoreCase) ? 2 : 3),
                new OptionalGraveyardReturnEffect("creature")];
        // "mill four cards. Then return all land cards from your graveyard to the battlefield tapped." (Lumra, Bellow of the Woods).
        if (Regex.Match(text, @"\Amill (?<n>a|one|two|three|four|five|six|seven|\d+) cards?\. then return all land cards from your graveyard to the battlefield tapped\z",
                RegexOptions.CultureInvariant | RegexOptions.IgnoreCase) is { Success: true } millLands
            && Number(millLands.Groups["n"].Value) is { } millLandsCount)
            return [new MillSelfEffect(millLandsCount), new GraveyardReturnSweepEffect(GraveyardReturnSweep.OwnLandCardsTapped)];
        // "double the number of +1/+1 counters on each creature you control" (Kalonian Hydra).
        if (text.Equals("double the number of +1/+1 counters on each creature you control", StringComparison.OrdinalIgnoreCase))
            return [new DoubleCountersOnControlledCreaturesEffect(MagicCounters.PlusOnePlusOne)];
        // "double the number of +1/+1 counters on enchanted/equipped creature" (Hydra's Growth).
        if (Regex.Match(text, @"\Adouble the number of (?<kind>[+-]\d+/[+-]\d+|[a-z]+) counters? on (?<host>enchanted|equipped) creature\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) is { Success: true } doubledHost)
            return [new DoubleCountersOnHostEffect(CounterDoubling.Kind(doubledHost.Groups["kind"].Value))];
        // "double the number of +1/+1 counters on this creature" / "... on ~" / "... on ~'s name'.
        if (Regex.Match(text, @"\Adouble the number of (?<kind>[+-]\d+/[+-]\d+|[a-z]+) counters? on (?<who>[^,.]+)\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) is { Success: true } doubledSelf
            && (doubledSelf.Groups["who"].Value.Equals(cardName, StringComparison.OrdinalIgnoreCase)
                || doubledSelf.Groups["who"].Value is "~" or "this creature" or "this permanent" or "this artifact" or "this land"
                || cardName.Contains(',') && doubledSelf.Groups["who"].Value.Equals(cardName[..cardName.IndexOf(',')], StringComparison.OrdinalIgnoreCase)))
            return [new DoubleCountersOnSourceEffect(CounterDoubling.Kind(doubledSelf.Groups["kind"].Value))];
        // "defending player may draw a card" (Sibilant Spirit, Harbor Guardian): the whole body as one defending-player instruction.
        if (DefendingPlayer.Read(text, cardName) is { } wholeDefending) return [wholeDefending];
        if (text.Contains("may", StringComparison.Ordinal) || text.Contains(" if ", StringComparison.Ordinal)
            || text.Contains("target", StringComparison.Ordinal) || text.Contains(" for each ", StringComparison.Ordinal)) return null;
        // "each player discards their hand, then draws seven cards" is one wheel, not two clauses.
        if (text is "each player discards their hand, then draws seven cards" or "each player discards their hand and draws seven cards")
            return [new EachPlayerWheelEffect(7)];
        // Sensation Gorger's kinship tail: the four-card wheel.
        if (text is "each player discards their hand, then draws four cards" or "each player discards their hand and draws four cards")
            return [new EachPlayerWheelEffect(4)];
        if (text == "each player discards their hand") return [new EachPlayerWheelEffect(0)];
        if (HandWheelText.ReadSelf(text) is { } selfWheel) return [selfWheel];
        if (HandWheelText.ReadEachPlayerGreatest(text) is { } greatestWheel) return [greatestWheel];
        // "that player discards their hand" (Nicol Bolas): the event's player discards everything.
        if (text == "that player discards their hand") return [new EventPlayerDiscardHandEffect()];
        if (SourceSweep().Match(text) is { Success: true } sweep && IsSelf(sweep.Groups["who"].Value, cardName)
            && int.TryParse(sweep.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var sweepAmount) && sweepAmount > 0)
            return [new SourceDamageSweepEffect(sweepAmount, (sweep.Groups["other"].Success, sweep.Groups["fly"].Value) switch
            {
                (true, "") => SweepFilter.Other,
                (false, " without flying") => SweepFilter.WithoutFlying,
                (false, " with flying") => SweepFilter.WithFlying,
                (false, "") => SweepFilter.All,
                _ => (SweepFilter)(-1),
            }, sweep.Groups["players"].Success)];
        // "~ deals 2 damage to each creature your opponents control [and each opponent]": any creature description.
        if (SubjectSweep().Match(text) is { Success: true } subjectSweep && IsSelf(subjectSweep.Groups["who"].Value, cardName)
            && int.TryParse(subjectSweep.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var subjectAmount) && subjectAmount > 0
            && SubjectGroup.Subject(subjectSweep.Groups["subject"].Value) is ({ } swept, var sweptOther)
            && PermanentSubject.IsCreatureSubject(swept))
            return [new SubjectDamageSweepEffect(subjectAmount, swept, sweptOther,
                subjectSweep.Groups["players"].Success ? subjectSweep.Groups["players"].Value : null)];
        // "you choose which creatures block this combat and how those creatures block" (Odric).
        if (text == "you choose which creatures block this combat and how those creatures block")
            return [new OdricChooseBlockersEffect()];
        // A whole-body look-and-order ("..., then put them back in any order") is one instruction, not two clauses.
        if (LookOrder().Match(text) is { Success: true } lookAll)
            return [new LookAndOrderTopEffect(lookAll.Groups["n"].Value switch { "two" => 2, "three" => 3, _ => 4 })];
        // "prevent all combat damage that would be dealt to and dealt by it this turn" (Goblin Snowman):
        // the " and " is part of the one prevention instruction, not a clause boundary.
        if (Regex.Match(text, @"\Aprevent all combat damage that would be dealt to and dealt by (?<who>.+?) this turn\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase) is { Success: true } preventBoth
            && IsSelf(preventBoth.Groups["who"].Value, cardName))
            return [new PreventSourceCombatDamageToAndByEffect()];
        // "white and black Spirit" is one color pair, not two clauses.
        var (maskedText, quoted) = MaskQuotes(text);
        var clauses = ColorPair().Replace(maskedText, "${a}\u0001${b}").Split([", then ", " and "], StringSplitOptions.None)
            .Select(clause => UnmaskQuotes(clause.Replace("\u0001", " and ", StringComparison.Ordinal), quoted)).ToList();
        // "untap it and all Samurai you control" is split on " and " but is one instruction.
        for (var i = 0; i < clauses.Count - 1; i++)
        {
            if (clauses[i].Trim() is "untap it" or "untap this creature"
                && System.Text.RegularExpressions.Regex.IsMatch(clauses[i + 1].Trim(), @"\Aall [A-Za-z]+ you control\z"))
            {
                clauses[i] = clauses[i].Trim() + " and " + clauses[i + 1].Trim();
                clauses.RemoveAt(i + 1);
                i--;
            }
        }
        if (clauses.Count is 0 or > 3) return null;
        var effects = new List<IEffect>();
        foreach (var raw in clauses)
        {
            var clause = raw.Trim();
            if (clause.Contains('"') && QuotedToken(clause) is [CreateTokenEffect quotedToken])
                effects.Add(quotedToken);
            else if (Draw().Match(clause) is { Success: true } draw && Number(draw.Groups["n"].Value) is { } cards)
                effects.Add(new DrawCardsEffect(cards));
            else if (Gain().Match(clause) is { Success: true } gain && Number(gain.Groups["n"].Value) is { } up)
                effects.Add(new ChangeLifeEffect(up));
            else if (deathLki && DeathGainLife().Match(clause) is { Success: true } deathGain)
                effects.Add(new ChangeLifeEffect(DeathLki.Stat(deathGain.Groups["stat"].Value)));
            else if (deathLki && DeathControllerLosesLife().Match(clause) is { Success: true } deathLose)
                effects.Add(new EventPlayerLosesLifeByValueEffect(DeathLki.Stat(deathLose.Groups["stat"].Value)));
            else if (deathLki && DeathDrawCards().Match(clause) is { Success: true } deathDraw)
                effects.Add(new DrawCardsEffect(DeathLki.Stat(deathDraw.Groups["stat"].Value)));
            else if (deathLki && DeathDamageEach().Match(clause) is { Success: true } deathDamage)
                effects.Add(deathDamage.Groups["who"].Value == "each player"
                    ? new DeathObjectDamageEachPlayerEffect(DeathLki.Stat(deathDamage.Groups["stat"].Value))
                    : new DeathObjectDamageEachOpponentEffect(DeathLki.Stat(deathDamage.Groups["stat"].Value)));
            else if (Lose().Match(clause) is { Success: true } lose && Number(lose.Groups["n"].Value) is { } down)
                effects.Add(new ChangeLifeEffect(-down));
            else if (OpponentsLose().Match(clause) is { Success: true } drain && Number(drain.Groups["n"].Value) is { } loss)
                effects.Add(new ChangeLifeForEachEffect(-loss, opponentsOnly: true));
            else if (Damage().Match(clause) is { Success: true } hit && Number(hit.Groups["n"].Value) is { } damage
                     && IsSelf(hit.Groups["who"].Value, cardName))
                effects.Add(new DamagePlayerEffect(damage, hit.Groups["to"].Value == "you" ? null : "each opponent"));
            // "the player with the most life gains control of ~" (Ghazban Ogre): the catalogue
            // spells the name with an HTML entity (Ghazb&aacute;n), fold diacritics when comparing.
            else if (MostLifeGainsControl().Match(clause) is { Success: true } control
                     && IsSelfName(control.Groups["who"].Value, cardName))
                effects.Add(new GainControlByMostLifeEffect());
            // "~ gets +2/+2 until end of turn", "it gets +1/-1 until end of turn", "it gets -1/-1 until end of turn".
            else if (SelfPump().Match(clause) is { Success: true } pump && IsSelf(pump.Groups["who"].Value, cardName)
                     && int.TryParse(pump.Groups["p"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var power)
                     && int.TryParse(pump.Groups["t"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var toughness)
                     && (power != 0 || toughness != 0))
                effects.Add(new AttackSelfPumpEffect(power, toughness));
            else if (Scry().Match(clause) is { Success: true } scry)
                effects.Add(new EntryScryEffect(scry.Groups["n"].Value[0] - '0'));
            else if (ExileAllGraveyards().IsMatch(clause))
                effects.Add(new ExileAllGraveyardsEffect());
            // "suspect it" (Person of Interest's ETB) / "suspect enchanted creature" (the
            // suspect Auras' ETB): the subject becomes suspected.
            else if (clause == "suspect it")
                effects.Add(new SuspectSelfEffect());
            else if (clause == "suspect enchanted creature")
                effects.Add(new SuspectEnchantedEffect());
            else if (clause == "all suspected creatures are no longer suspected")
                effects.Add(new UnsuspectAllEffect());
            else if (CounterEachSubtype().Match(clause) is { Success: true } counterSubtype)
                // No canonical-type gate: Klingon (General Chang) is not in CreatureTypes.All,
                // and the anchored sentence shape is unambiguous either way.
                effects.Add(new CounterOnEachCreatureEffect(CounterEachScope.All, counterSubtype.Groups["subtype"].Value));
            else if (CounterEach().Match(clause) is { Success: true } counterEach)
                effects.Add(new CounterOnEachCreatureEffect((counterEach.Groups["pre"].Value, counterEach.Groups["with"].Success) switch
                {
                    ("other ", false) => CounterEachScope.Other,
                    ("attacking ", false) => CounterEachScope.Attacking,
                    ("", true) => CounterEachScope.WithCounter,
                    ("attacking ", true) => CounterEachScope.AttackingWithCounter,
                    ("", false) => CounterEachScope.All,
                    _ => (CounterEachScope)(-1),
                }));
            else if (EventPlayerDamage().Match(clause) is { Success: true } hurt && IsSelf(hurt.Groups["who"].Value, cardName)
                     && int.TryParse(hurt.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var hurtAmount) && hurtAmount > 0)
                effects.Add(new EventPlayerDamageEffect(hurtAmount));
            else if (EventPlayerLoses().Match(clause) is { Success: true } loses && Number(loses.Groups["n"].Value) is { } lost)
                effects.Add(new EventPlayerLosesLifeEffect(lost));
            else if (EventPlayerMills().Match(clause) is { Success: true } mills && Number(mills.Groups["n"].Value) is { } milled)
                effects.Add(new EventPlayerMillsEffect(milled));
            // "~ deals N damage to that land's controller" (Psychic Venom) and its loses/mill kin on the host.
            else if (HostDamage().Match(clause) is { Success: true } hostHit && IsSelf(hostHit.Groups["who"].Value, cardName)
                     && int.TryParse(hostHit.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var hostDamage) && hostDamage > 0)
                effects.Add(new AttachedHostDamageEffect(hostDamage));
            else if (HostLoses().Match(clause) is { Success: true } hostLoses && Number(hostLoses.Groups["n"].Value) is { } hostLost)
                effects.Add(new AttachedHostLosesLifeEffect(hostLost));
            else if (HostMills().Match(clause) is { Success: true } hostMills && Number(hostMills.Groups["n"].Value) is { } hostMilled)
                effects.Add(new AttachedHostMillEffect(hostMilled));
            // "each other creature that's attacking one of your opponents gets +1/+1 until end of turn" (Martial Impetus).
            else if (OtherAttackersBoost().Match(clause) is { Success: true } boost
                && int.TryParse(boost.Groups["p"].Value, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var boostPower)
                && int.TryParse(boost.Groups["t"].Value, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var boostToughness))
                effects.Add(new OtherAttackersBoostEffect(boostPower, boostToughness));
            // "shuffle your hand and graveyard into your library" (Midnight Clock), then the draw clause follows.
            else if (clause == "shuffle your hand and graveyard into your library")
                effects.Add(new ShuffleHandAndGraveyardEffect());
            // "Exile Midnight Clock." closing a trigger body: the source exiles itself.
            else if (clause.Equals($"exile {cardName}", StringComparison.Ordinal))
                effects.Add(new ExileSourceEffect());
            else if (SwitchPowerToughness.IsSelfClause(clause, cardName))
                effects.Add(new SwitchSourcePowerToughnessEffect());
            // "take an extra turn after this one" (CR 500.7): scheduled for the controller by the turn sequence.
            else if (clause is "take an extra turn after this one" or "you take an extra turn after this one")
                effects.Add(new SelfExtraTurnRecipe.ExtraTurnInstruction());
            // "you skip your next turn" / "you skip your next two turns" (CR 500.13, Wormfang Manta).
            else if (clause is "you skip your next turn" or "skip your next turn")
                effects.Add(new SkipNextTurnsEffect(1));
            else if (clause is "you skip your next two turns" or "skip your next two turns")
                effects.Add(new SkipNextTurnsEffect(2));
            else if (AdditionalCombat.IsClause(clause))
                effects.Add(new AdditionalCombatEffect());
            else if (clause == "untap all creatures that attacked this turn")
                effects.Add(new UntapAttackedCreaturesEffect());
            else if (clause == "untap all attacking creatures")
                effects.Add(new UntapAttackingCreaturesEffect());
            else if (clause == "untap all creatures you control")
                effects.Add(new UntapControlledCreaturesEffect());
            else if (System.Text.RegularExpressions.Regex.Match(clause, @"\Auntap (?:it|this creature) and all (?<subtype>[A-Za-z]+) you control\z", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Groups["subtype"] is { Success: true } untapSubtype)
                effects.Add(new UntapSourceAndControlledSubtypeCreaturesEffect(untapSubtype.Value));
            // "you lose life equal to that card's mana value" (Reanimate's tail beside its reanimation target).
            else if (clause == "you lose life equal to that card's mana value")
                effects.Add(new ChangeLifeEffect(new ScaledValue(new TargetManaValueAmount(0), -1)));
            else if (clause == "that player loses the game")
                effects.Add(new EventPlayerLosesGameEffect());
            // "this creature becomes prepared" / "~ becomes prepared" / "it becomes prepared" (CR 722.2a granters).
            else if (clause is "this creature becomes prepared" or "it becomes prepared"
                     || cardName.Length > 0 && (clause == cardName + " becomes prepared"
                         || cardName.Contains(',') && clause == cardName[..cardName.IndexOf(',')] + " becomes prepared"))
                effects.Add(new BecomePreparedEffect());
            else if (clause is "untap it and remove it from combat" or "remove it from combat"
                     || clause == $"untap {cardName} and remove it from combat" || clause == $"remove {cardName} from combat")
                effects.Add(new RemoveSourceFromCombatEffect(clause.StartsWith("untap", StringComparison.Ordinal)));
            else if (EventPlayerDraws().Match(clause) is { Success: true } draws && Number(draws.Groups["n"].Value) is { } theyDraw)
                effects.Add(new EventPlayerDrawEffect(theyDraw));
            else if (EventPlayerDiscards().Match(clause) is { Success: true } discards && Number(discards.Groups["n"].Value) is { } theyDiscard)
                effects.Add(new DiscardEffect(theyDiscard, DrawCardsEffect.EventPlayer));
            else if (clause == "that player exiles the top card of their library")
                effects.Add(new EventPlayerExilesTopEffect());
            else if (clause.StartsWith("that player exiles the top ", StringComparison.Ordinal) && clause.EndsWith(" cards of their library", StringComparison.Ordinal)
                     && Number(clause["that player exiles the top ".Length..^" cards of their library".Length]) is { } exileTopCount)
                effects.Add(new EventPlayerExilesTopEffect(exileTopCount));
            else if (SacrificedValue.Read(clause) is { } sacrificedValue)
                effects.Add(sacrificedValue);
            else if (DefendingPlayer.Read(clause, cardName) is { } defending)
                effects.Add(defending);
            else if (EndOfCombatActions.Read(clause, cardName) is { } endOfCombat)
                effects.Add(endOfCombat);
            else if (clause == ExileDiscardedCardFromGraveyardEffect.Clause)
                effects.Add(new ExileDiscardedCardFromGraveyardEffect());
            else if (TokenCopy.ReadSource(clause, cardName) is { } selfCopies)
                effects.Add(new CreateTokenCopyEffect(target: false, selfCopies));
            else if (EventPlayerSacrifices().Match(clause) is { Success: true } owed && Number(owed.Groups["n"].Value) is { } owedCount
                     && SacrificeKind(owed.Groups["kind"].Value, owedCount) is { } owedKind)
                effects.Add(new EventPlayerSacrificeEffect(owedCount, owedKind));
            else if (clause is "mill a card" or "mill two cards" or "mill three cards")
                effects.Add(new MillSelfEffect(clause switch { "mill a card" => 1, "mill two cards" => 2, _ => 3 }));
            // The older wording of the same instruction (The Mending of Dominaria's Dominaria printing).
            else if (clause is "put the top two cards of your library into your graveyard" or "put the top three cards of your library into your graveyard")
                effects.Add(new MillSelfEffect(clause.Contains("two", StringComparison.Ordinal) ? 2 : 3));
            // "you may return a creature card from your graveyard to your hand" (The Mending of Dominaria): chosen on resolution.
            else if (clause == "you may return a creature card from your graveyard to your hand")
                effects.Add(new OptionalGraveyardReturnEffect("creature"));
            // "return all land cards from your graveyard to the battlefield" (The Mending of Dominaria): untapped.
            else if (clause is "return all land cards from your graveyard to the battlefield"
                     or "put all land cards from your graveyard onto the battlefield")
                effects.Add(new GraveyardReturnSweepEffect(GraveyardReturnSweep.OwnLandCards));
            // The older wording of mill (CR 701.13b).
            else if (OldSelfMill().Match(clause) is { Success: true } oldMill
                     && Number(oldMill.Groups["n"].Success ? oldMill.Groups["n"].Value : "a") is { } oldMilled)
                effects.Add(new MillSelfEffect(oldMilled));
            // "discard a card" / "discard two cards" (the controller chooses; CR 701.8).
            else if (clause is "discard a card" or "discard two cards" or "discard three cards")
                effects.Add(new DiscardEffect(clause switch { "discard a card" => 1, "discard two cards" => 2, _ => 3 }));
            // "~ gains flying until end of turn": the source itself ("it" names the source in a self trigger's body).
            else if (SourceSelfBody.Read(cardName, (clause.StartsWith("it ", StringComparison.Ordinal)
                         ? "this creature" + clause[2..] : clause) + ".") is { } selfKeyword
                     and (GrantSourceKeywordEffect or LoseSourceKeywordEffect or BasePowerToughnessEffect or SourceTurnRestrictionEffect or NamedCounterOnSourceEffect or SourceCanAttackIgnoringDefenderEffect or TapSourceEffect))
                effects.Add(selfKeyword);
            else if (UntapLands().Match(clause) is { Success: true } untapLands && Number(untapLands.Groups["n"].Value) is { } lands)
                effects.Add(new UntapUpToLandsEffect(lands));
            else if (SacrificeOwn().Match(clause) is { Success: true } sacrificed && OwnPermanentKinds.IsKnown(sacrificed.Groups["kind"].Value)
                     && (!sacrificed.Groups["other"].Success || IsSelf(sacrificed.Groups["other"].Value, cardName)))
                effects.Add(new SacrificeOwnPermanentEffect(sacrificed.Groups["kind"].Value, sacrificed.Groups["other"].Success, 0, false, []));
            else if (ReturnOwn().Match(clause) is { Success: true } returned && OwnPermanentKinds.IsKnown(returned.Groups["kind"].Value))
                effects.Add(new ReturnOwnPermanentEffect(returned.Groups["kind"].Value, returned.Groups["another"].Success));
            else if (LookOrder().Match(clause) is { Success: true } look)
                effects.Add(new LookAndOrderTopEffect(look.Groups["n"].Value switch { "two" => 2, "three" => 3, _ => 4 }));
            else if (Bolster().Match(clause) is { Success: true } bolster)
                effects.Add(new BolsterEffect(bolster.Groups["n"].Value[0] - '0'));
            else if (clause is "it explores" or "this creature explores" || clause.EndsWith(" explores", StringComparison.Ordinal)
                     && IsSelf(clause[..^" explores".Length], cardName))
                effects.Add(new ExploreSourceEffect());
            else if (clause == "prevent all combat damage that would be dealt this turn")
                effects.Add(new PreventAllCombatDamageUntilEndOfTurnEffect());
            else if (clause == "shuffle your graveyard into your library")
                effects.Add(new ShuffleGraveyardIntoLibraryEffect());
            else if (clause is "return all land cards from your graveyard to the battlefield tapped"
                     or "put all land cards from your graveyard onto the battlefield tapped")
                effects.Add(new GraveyardReturnSweepEffect(GraveyardReturnSweep.OwnLandCardsTapped));
            else if ((clause.StartsWith("put ", StringComparison.Ordinal) && clause.EndsWith(" on top of its owner's library", StringComparison.Ordinal))
                     && IsSelf(clause["put ".Length..^" on top of its owner's library".Length], cardName))
                effects.Add(new SourceToLibraryTopEffect());
            else if (clause == "populate")
                effects.Add(new PopulateEffect());
            else if (Amass().Match(clause) is { Success: true } amass)
            {
                var type = amass.Groups["type"].Success ? amass.Groups["type"].Value : "Zombies";
                effects.Add(new AmassEffect(type.EndsWith("ves", StringComparison.Ordinal) ? type[..^3] + "f" : type.TrimEnd('s'),
                    int.Parse(amass.Groups["n"].Value, CultureInfo.InvariantCulture)));
            }
            else if (clause.StartsWith("you get {E}", StringComparison.Ordinal) && Energy.Count(clause["you get ".Length..]) is { } gotten)
                effects.Add(new GetEnergyEffect(gotten));
            else if (clause == "proliferate")
                effects.Add(new ProliferateEffect());
            // "that player gets two poison counters" (the event's player, CR 122.1f).
            else if (EventPlayerPoison().Match(clause) is { Success: true } poison && Number(poison.Groups["n"].Value) is { } poisoned)
                effects.Add(new EventPlayerPoisonEffect(poisoned));
            // Learn (CR 701.48a): the optional rummage, as the walk's clause-sentence reader reads it.
            else if (clause == "learn")
                effects.Add(new MayDiscardThenEffect([new DrawCardsEffect(1)]));
            // A delayed draw (DelayedDrawEffect; NextUpkeepCantripRecipe registers its trigger for the card printing it).
            else if (clause == "draw a card at the beginning of the next turn's upkeep")
                effects.Add(new DelayedDrawEffect());
            // "you may move any number of +1/+1 counters from ~ onto other creatures" (Forgotten Ancient).
            else if (MoveCountersFromSourceClause().Match(clause) is { Success: true } moveFrom && IsSelf(moveFrom.Groups["src"].Value, cardName))
                effects.Add(new MoveCountersFromSourceEffect());
            // "return an instant or sorcery card at random from your graveyard to your hand" (Charmbreaker Devils).
            else if (clause == "return an instant or sorcery card at random from your graveyard to your hand")
                effects.Add(new ReturnRandomGraveyardEffect());
            // "draw a card for each creature destroyed this way" (Decree of Pain's closing clause).
            else if (DrawDestroyedThisWay().Match(clause) is { Success: true })
                effects.Add(new DrawCardsEffect(new DestroyedThisWayValue()));
            // "then discard two cards unless you discard an artifact card" as one clause.
            else if (ThenDiscardUnless().Match(clause) is { Success: true } thenDiscard
                     && DiscardUnlessKindEffect.MatcherOf(thenDiscard.Groups["kind"].Value) is not null)
                effects.Add(new DiscardUnlessKindEffect(Number(thenDiscard.Groups["discard"].Value) ?? 2, thenDiscard.Groups["kind"].Value));
            // "incubate X, where X is that spell's mana value" / "where X is its power" as one clause.
            else if (clause == "incubate X, where X is that spell's mana value")
                effects.Add(new IncubateEffect(new EventSpellManaValue()));
            else if (clause == "incubate X, where X is its power")
                effects.Add(new IncubateEffect(new SourcePowerValue()));
            // "incubate N" (CR 701.55a): counters on your Incubator token, creating it when you have none.
            else if (IncubateClause().Match(clause) is { Success: true } incubate && int.TryParse(incubate.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var incubated))
            {
                effects.Add(new IncubateEffect(incubated));
                if (incubate.Groups["twice"].Success) effects.Add(new IncubateEffect(incubated));
            }
            // Manifest dread (CR 701.62a): one of the top two face down, the other into the graveyard.
            else if (clause == "manifest dread")
                effects.Add(new ManifestDreadEffect());
            // "manifest the top card(s) of your library[, then put N +1/+1 counters on it]".
            else if (ManifestTop().Match(clause) is { Success: true } manifestTop)
            {
                effects.Add(new ManifestTopEffect(manifestTop.Groups["n"].Value == "card" ? 1 : 2));
                if (manifestTop.Groups["c"].Success && Number(manifestTop.Groups["c"].Value) is { } manifestCounters)
                    effects.Add(new CounterOnManifestedEffect(manifestCounters));
            }
            // "add {R}{G}", "add {C}{C}{C}": a triggered ability that adds mana (not a mana ability, CR 605.1b); one effect per
            // color in printed order, the pool empties as usual.
            else if (FixedManaClause().Match(clause) is { Success: true } added)
                foreach (var group in added.Groups["s"].Captures.Select(capture => capture.Value).GroupBy(letter => letter))
                    effects.Add(new AddManaEffect(MagicColorsFromLetter(group.Key), group.Count()));
            else if (clause is "surveil 1" or "surveil 2" or "surveil 3")
                effects.Add(new SurveilEffect(clause[^1] - '0'));
            else if (EachPlayerLoses().Match(clause) is { Success: true } everyone && Number(everyone.Groups["n"].Value) is { } each)
                effects.Add(new LoseLifeEachPlayerEffect(each));
            else if (clause == "each player sacrifices a creature")
                effects.Add(new EachPlayerSacrificeEffect(1));
            else if (clause is "each opponent sacrifices a creature" or "each opponent sacrifices two creatures")
                effects.Add(new EachPlayerSacrificeEffect(clause.EndsWith("a creature", StringComparison.Ordinal) ? 1 : 2, opponentsOnly: true));
            // "each player sacrifices a creature or planeswalker", "each other player sacrifices a creature", "each opponent
            // sacrifices a nontoken creature", "each player sacrifices three lands": the kind read by PermanentSubject.
            else if (EachSacrifices().Match(clause) is { Success: true } edict && Number(edict.Groups["n"].Value) is { } edictCount
                     && SacrificeKind(edict.Groups["kind"].Value, edictCount) is { } edictKind)
                effects.Add(new EachPlayerSacrificeEffect(edictCount, edict.Groups["who"].Value == "each opponent", edictKind,
                    othersOnly: edict.Groups["who"].Value == "each other player"));
            else if (MillMany().Match(clause) is { Success: true } millMany && Number(millMany.Groups["n"].Value) is { } manyMilled)
                effects.Add(new MillSelfEffect(manyMilled));
            else if (MayReturnNonAvatarOrPlaneswalker().IsMatch(clause))
                effects.Add(new OptionalGraveyardReturnEffect());
            else if (PlayersMill().Match(clause) is { Success: true } playersMill
                     && Number(playersMill.Groups["n"].Success ? playersMill.Groups["n"].Value : playersMill.Groups["n2"].Success ? playersMill.Groups["n2"].Value : "a") is { } playersMilled)
                effects.Add(playersMill.Groups["who"].Value == "you" ? new MillSelfEffect(playersMilled)
                    : new PlayersMillEffect(playersMilled, playersMill.Groups["who"].Value));
            else if (clause is "it connives" or "this creature connives" || clause.EndsWith(" connives", StringComparison.Ordinal)
                     && IsSelf(clause[..^" connives".Length], cardName))
                effects.Add(new ConniveSourceEffect());
            else if (SelfCounter().Match(clause) is { Success: true } counter && IsSelf(counter.Groups["who"].Value, cardName))
                effects.Add(new PlusOneCounterOnSourceEffect());
            // "put two +1/+1 counters on ~" / "put a +1/+1 counter on enchanted (equipped) creature".
            else if (CountedCounter().Match(clause) is { Success: true } counted && Number(counted.Groups["n"].Value) is { } counterCount
                     && counterCount <= 10 && (IsSelf(counted.Groups["who"].Value, cardName)
                         || counted.Groups["who"].Value is "enchanted creature" or "equipped creature"))
            {
                if (counted.Groups["who"].Value is "enchanted creature" or "equipped creature") effects.Add(new HostCountersEffect(counterCount));
                else for (var made = 0; made < counterCount; made++) effects.Add(new PlusOneCounterOnSourceEffect());
            }
            else if (clause == "put a loyalty counter on each planeswalker you control")
                effects.Add(new LoyaltyOnEachPlaneswalkerEffect());
            else if (NamedCounterOn().Match(clause) is { Success: true } named && Number(named.Groups["n"].Value) is { } namedCount
                     && namedCount <= 5 && IsSelf(named.Groups["who"].Value, cardName))
                effects.Add(new NamedCounterOnSourceEffect(named.Groups["kind"].Value, namedCount));
            // "When Shield Sphere blocks, put a -0/-1 counter on it."
            else if (Regex.Match(clause, @"\Aput an? (?<kind>[+-]\d+/[+-]\d+) counters? on (?<who>.+)\z", RegexOptions.CultureInvariant) is { Success: true } statCounter
                     && IsSelf(statCounter.Groups["who"].Value, cardName))
                effects.Add(new NamedCounterOnSourceEffect(statCounter.Groups["kind"].Value, 1));
            // "Whenever ~ attacks, it doesn't untap during its controller's next untap step." (Lead Golem).
            else if (clause is "it doesn't untap during its controller's next untap step" or "this creature doesn't untap during its controller's next untap step")
                effects.Add(new SkipSourceNextUntapEffect());
            // "Whenever ~ blocks, prevent all combat damage that would be dealt to and dealt by it this turn." (Goblin Snowman).
            else if (clause is "prevent all combat damage that would be dealt to and dealt by it this turn"
                     || clause == $"prevent all combat damage that would be dealt to and dealt by {cardName.ToLowerInvariant()} this turn"
                     || clause.StartsWith("prevent all combat damage that would be dealt to and dealt by ", StringComparison.Ordinal)
                        && clause.EndsWith(" this turn", StringComparison.Ordinal)
                        && IsSelf(clause["prevent all combat damage that would be dealt to and dealt by ".Length..^" this turn".Length], cardName))
                effects.Add(new PreventSourceCombatDamageToAndByEffect());
            else if (SelfSacrifice().Match(clause) is { Success: true } sacrifice && IsSelf(sacrifice.Groups["who"].Value, cardName))
                effects.Add(new SacrificeSourceEffect());
            else if (SelfBounce().Match(clause) is { Success: true } bounce && IsSelf(bounce.Groups["who"].Value, cardName))
                effects.Add(new ReturnSourceToHandEffect());
            else if (clause == "tap enchanted creature")
                effects.Add(new TapEnchantedCreatureEffect());
            else if (clause == "untap the creature")
                effects.Add(new UntapEnchantedCreatureEffect());
            else if (TeamPump().Match(clause) is { Success: true } team
                     && (!team.Groups["p"].Success || int.TryParse(team.Groups["p"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _))
                     && (team.Groups["kw"].Success ? team.Groups["kw"].Value : team.Groups["kw2"].Success ? team.Groups["kw2"].Value : null) is var keyword
                     && (keyword is null ? [] : keyword.Replace(", and ", ", ", StringComparison.Ordinal).Replace(" and ", ", ", StringComparison.Ordinal)
                         .Split(", ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)) is { } teamKeywords
                     && teamKeywords.All(TeamKeywords.Contains))
                effects.Add(new ModifyControlledCreatureStatsEffect(
                    team.Groups["p"].Success ? int.Parse(team.Groups["p"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture) : 0,
                    team.Groups["t"].Success ? int.Parse(team.Groups["t"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture) : 0,
                    ControlledCreatureStatFilter.All, teamKeywords, excludeOriginal: team.Groups["other"].Success));
            else if (clause.StartsWith("untap ", StringComparison.Ordinal) && IsSelf(clause["untap ".Length..], cardName))
                effects.Add(new UntapSourceEffect());
            else if (ArtifactTokenClause().Match(clause) is { Success: true } artifactClause && Number(artifactClause.Groups["n"].Value) is { } artifactCount
                     && SpellInterpreter.ReadBody(char.ToUpperInvariant(clause[0]) + clause[1..] + ".") is { Targets.Count: 0, Effects: [CreateTokenEffect
                         { CounterType: null, CounterAmount: null, Amount: StaticValue { Value: var artifactMade } } artifactToken] }
                     && artifactMade == artifactCount && artifactToken.Tapped == clause.Contains(" tapped ", StringComparison.Ordinal))
                effects.Add(artifactToken);
            // CR 701.36a: investigate is creating a Clue token.
            else if (clause is "investigate" or "investigate twice"
                     && SpellInterpreter.ReadBody(clause == "investigate" ? "Create a Clue token." : "Create two Clue tokens.") is
                         { Targets.Count: 0, Effects: [CreateTokenEffect { Tapped: false, CounterType: null, CounterAmount: null } clues] })
                effects.Add(clues);
            // "transform ~": the source turns to its other face (transforming double-faced cards only).
            else if (clause.StartsWith("transform ", StringComparison.Ordinal) && IsSelf(clause["transform ".Length..], cardName))
                effects.Add(new TransformSelfEffect());
            else if (clause == "you become the monarch")
                effects.Add(new TakeDesignationEffect(RoyalDesignation.Monarch));
            else if (clause == "you take the initiative")
                effects.Add(new TakeDesignationEffect(RoyalDesignation.Initiative));
            else if (clause is "venture into the dungeon" or "venture into undercity")
                effects.Add(new VentureIntoDungeonEffect());
            // A plain creature token: its stats, colors and types come from the shared token reader, and nothing else may be
            // printed about it ("with flying", "It has ...") because the token would be made without it.
            else if (Regex.Match(clause, @"\A(?<who>.+?) deals that much damage to you\z", RegexOptions.CultureInvariant) is { Success: true } selfDamage
                     && IsSelf(selfDamage.Groups["who"].Value, cardName))
                effects.Add(new EventAmountDamageToControllerEffect());
            else if (clause == "you gain that much life")
                effects.Add(new GainEventAmountLifeEffect());
            else if (clause is "draw that many cards" or "you draw that many cards")
                effects.Add(new DrawEventAmountEffect());
            else if (clause is "you and that player each draw that many cards")
            {
                effects.Add(new DrawEventAmountEffect());
                effects.Add(new EventPlayerDrawEventAmountEffect());
            }
            else if (clause is "create that many Treasure tokens")
                effects.Add(new EventAmountCreateTreasureTokensEffect());
            else if (EventAmountTokens.Read(clause) is { } manyTokens)
                effects.Add(manyTokens);
            else if (clause is "investigate that many times")
                effects.Add(new EventAmountInvestigateEffect());
            else if (System.Text.RegularExpressions.Regex.Match(clause, @"\Ait deals (?<n>a|one|two|three|four|five|six|seven|eight|nine|ten|\d+) damage to each creature that player controls\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant | System.Text.RegularExpressions.RegexOptions.IgnoreCase) is { Success: true } epcd && Number(epcd.Groups["n"].Value) is { } epcdN)
                effects.Add(new EventPlayerCreaturesDamageEffect(epcdN));
            else if (clause.StartsWith("put that many +1/+1 counters on ", StringComparison.Ordinal)
                     && IsSelf(clause["put that many +1/+1 counters on ".Length..], cardName))
                effects.Add(new SourceEventAmountCountersEffect());
            else if (clause is "each player draws a card" or "each player draws two cards")
                effects.Add(new DrawEachPlayerEffect(clause.EndsWith("a card", StringComparison.Ordinal) ? 1 : 2));
            else if (TokenClause().Match(clause) is { Success: true } token
                     && !token.Groups["kind"].Value.Contains(" with ", StringComparison.Ordinal)
                     && Number(token.Groups["n"].Value) is { } made
                     && SpellInterpreter.ReadBody(clause + ".") is { Targets.Count: 0, Effects: [CreateTokenEffect
                         { CounterType: null, CounterAmount: null, Amount: StaticValue { Value: var amount } } created] }
                     && amount == made && created.Tapped == (token.Groups["tapped"].Success || token.Groups["tapped2"].Success || token.Groups["attacking"].Success)
                     && created.Attacking == token.Groups["attacking"].Success)
                effects.Add(created);
            else if (SubjectGroup.Read(clause) is { } group)
                effects.Add(group);
            // "creatures you control get +1/+1 and gain trample until end of turn" / "destroy all artifacts and ...": the
            // whole body may be one group instruction the " and " split cut apart.
            else return SubjectGroup.Read(text) is { } wholeGroup ? [wholeGroup] : null;
        }
        return WithTrailingScry(effects);
    }

    /// <summary>
    /// "..., then scry 2" / "... Scry 1.": a scry after other instructions is asked as the program's last resolution
    /// choice (<see cref="ScryChoiceEffect"/>); a scry that is the whole body keeps its own entry question.
    /// </summary>
    internal static List<IEffect> WithTrailingScry(List<IEffect> effects)
    {
        if (effects.Count > 1 && effects[^1] is EntryScryEffect { ForActivation: false } scry
            && effects.Take(effects.Count - 1).All(effect => !IsQuestion(effect)))
            effects[^1] = new ScryChoiceEffect(scry.Count);
        return effects;
    }

    [GeneratedRegex(@"\Aadd (?:\{(?<s>[WUBRGC])\})+\z", RegexOptions.CultureInvariant)]
    private static partial Regex FixedManaClause();

    [GeneratedRegex(@"\A(?:that player|they) gets? (?<n>a|one|two|three|\d+) poison counters?\z", RegexOptions.CultureInvariant)]
    private static partial Regex EventPlayerPoison();

    private static IReadOnlyList<string>? ParseGrantableKeywords(string list)
    {
        var keywords = new List<string>();
        foreach (var part in list.Split(','))
            foreach (var piece in part.Split(new[] { " and " }, StringSplitOptions.RemoveEmptyEntries))
            {
                var word = piece.Trim().TrimEnd('.').Trim();
                if (word.StartsWith("and ", StringComparison.OrdinalIgnoreCase)) word = word["and ".Length..].Trim();
                if (word.Length == 0) continue;
                if (OracleInterpreter.ReadKeywords.KeywordFor(word) is not { } keyword || !SourceSelfBody.IsGrantable(keyword)
                    || keywords.Contains(keyword, StringComparer.OrdinalIgnoreCase)) return null;
                keywords.Add(keyword);
            }
        return keywords.Count > 0 ? keywords : null;
    }

    private static MagicColors MagicColorsFromLetter(string letter) => letter switch
    {
        "W" => MagicColors.White, "U" => MagicColors.Blue, "B" => MagicColors.Black, "R" => MagicColors.Red, "G" => MagicColors.Green,
        _ => MagicColors.Colorless,
    };

    internal static bool IsQuestion(IEffect effect) => effect is EntryScryEffect or SurveilEffect or ProliferateEffect
        or ResolutionChoiceEffect or OptionalPaymentEffect or OptionalTriggerEffect or EachPlayerSacrificeEffect or EventPlayerSacrificeEffect;

    /// <summary>False when the body says "it" but the event before it is about some other object.</summary>
    internal static bool ItIsTheSource(string head, string cardName, string body) =>
        !System.Text.RegularExpressions.Regex.IsMatch(body, @"\bit\b|\bits\b") || PronounIsInternal(body)
        || head.EndsWith(" " + cardName, StringComparison.Ordinal) || head.EndsWith(" this creature", StringComparison.Ordinal)
        || head.EndsWith(" this enchantment", StringComparison.Ordinal) || head.EndsWith(" this artifact", StringComparison.Ordinal);

    /// <summary>A whole-body reading whose "it" is the card it looks at (TopCardSort, TopCardsPickEffect), not an event object.</summary>
    [System.Text.RegularExpressions.GeneratedRegex(@"\Acreate (?<token>a .+? token(?: with [^,]+?)?),? (?:then|and) attach (?<who>.+?) to it\.?\z",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex TokenThenAttach();

    internal static bool PronounIsInternal(string body) =>
        TopCardSort.Read(body) is not null || TopCardsPickEffect.Read(body.Trim().TrimEnd('.')) is not null
        // "[you may] search your library for a card ..., put it onto the battlefield": the "it" is the fetched card.
        || LibrarySearchClause.Read(body.Trim().TrimEnd('.')) is not null
        || NamedLibrarySearch.Read(body.Trim().TrimEnd('.') + ".", "") is not null;

    /// <summary>
    /// A scry asks its question through <see cref="EntryScryRequest"/>, which binds the question to an ability whose whole
    /// program is that one scry. A scry beside other clauses ("you gain 2 life and scry 1", "scry 1, then scry 2") could be
    /// asked but never answered, so such a body is not performed at all.
    /// </summary>
    internal static bool HasUnanswerableScry(IReadOnlyList<IEffect> effects) =>
        effects.Count > 1 && ResolutionChoice.Trailing(effects) is null && effects.Any(effect => effect is EntryScryEffect or SurveilEffect or ProliferateEffect or ResolutionChoiceEffect
            or OptionalPaymentEffect);

    private static bool IsSelf(string who, string cardName) =>
        who.Equals(cardName, StringComparison.OrdinalIgnoreCase) || who is "it" or "him" or "her" or "he" or "she" or "they" or "this creature" or "this enchantment" or "this artifact" or "this Vehicle" or "this Equipment" or "this Class"
        // "you may sacrifice a creature. If you do, Brawl-Bash Ogre gets +2/+2": the follow-up readers lower-case the first word.
        || who.Length > 1 && char.IsLower(who[0]) && who != "it" && IsSelf(char.ToUpperInvariant(who[0]) + who[1..], cardName)
        // A legendary card is named by the part of its name before the comma ("Yorvo" for Yorvo, Lord of Garenbrig).
        || cardName.Contains(',') && who.Equals(cardName[..cardName.IndexOf(',')], StringComparison.OrdinalIgnoreCase);

    /// <summary>IsSelf plus a diacritic-folded comparison (catalogue text folds "Ghazb&aacute;n"
    /// to "Ghazbán" while the card name stays ASCII).</summary>
    private static bool IsSelfName(string who, string cardName) =>
        IsSelf(who, cardName)
        || StripDiacritics(PrintedEntities.Fold(who)) == StripDiacritics(cardName)
        || cardName.Contains(',') && StripDiacritics(PrintedEntities.Fold(who)) == StripDiacritics(cardName[..cardName.IndexOf(',')]);

    private static string StripDiacritics(string text)
    {
        var decomposed = text.Normalize(NormalizationForm.FormD);
        return new string(decomposed
            .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            .ToArray()).Normalize(NormalizationForm.FormC);
    }

    /// <summary>Whether the registered effects are exactly what the printed body says, in order.</summary>
    internal static bool Matches(string body, string cardName, IReadOnlyList<IEffect> actual, bool deathLki = false)
    {
        if (Read(body, cardName, deathLki) is not { } expected || expected.Count != actual.Count) return false;
        var same = true;
        for (var i = 0; i < expected.Count && same; i++)
            if (!Same(expected[i], actual[i])) same = false;
        return same || SpellBodyFallbackMatches(body, cardName, actual);
    }

    /// <summary>
    /// A body read through the untargeted spell-body fallbacks (WholeUntargetedSpellBody, or UntargetedSpellBody after an
    /// intervening if): the spell reader's effects carry their parameters in their ids, so the re-read matches by type and id.
    /// </summary>
    private static bool SpellBodyFallbackMatches(string body, string cardName, IReadOnlyList<IEffect> actual)
    {
        var text = EnergyReminder().Replace(ExactActivationBody.WithoutReminder(body.Trim()), "");
        IReadOnlyList<IEffect>? fallback = WholeUntargetedSpellBody(body, cardName);
        if (fallback is null && text.StartsWith("if ", StringComparison.Ordinal) && text.EndsWith('.')
            && text.IndexOf(", ", StringComparison.Ordinal) is > 3 and var comma
            && InterveningIfGate.Read(text[3..comma], cardName) is { } gate
            && UntargetedSpellBody(text[(comma + 2)..^1], cardName) is { } gated)
            fallback = [gate, .. gated];
        return fallback is not null && fallback.Count == actual.Count
            && fallback.Zip(actual).All(pair => pair.First.GetType() == pair.Second.GetType() && pair.First.Id == pair.Second.Id);
    }

    private static bool Same(IEffect expected, IEffect actual) => (expected, actual) switch
            {
                (DrawCardsEffect e, DrawCardsEffect a) => a.Who is null
                    && (a.Value is StaticValue { Value: var n } && n == e.Count
                        || a.Value is not StaticValue && e.Value is not StaticValue && a.Value.GetType() == e.Value.GetType()),
                (ChangeLifeEffect e, ChangeLifeEffect a) => a.Who is null && e.Who is null
                    && (a.Value is StaticValue { Value: var v } && v == e.Amount
                        || a.Value is not StaticValue && e.Value is not StaticValue && a.Value.GetType() == e.Value.GetType()),
                (EventPlayerLosesLifeByValueEffect e, EventPlayerLosesLifeByValueEffect a) => a.Value.GetType() == e.Value.GetType(),
                (DeathObjectDamageEachOpponentEffect e, DeathObjectDamageEachOpponentEffect a) => a.Amount.GetType() == e.Amount.GetType(),
                (DeathObjectDamageEachPlayerEffect e, DeathObjectDamageEachPlayerEffect a) => a.Amount.GetType() == e.Amount.GetType(),
                (ChangeLifeForEachEffect e, ChangeLifeForEachEffect a) => a.OpponentsOnly == e.OpponentsOnly && a.Amount == e.Amount,
                (DamagePlayerEffect e, DamagePlayerEffect a) => a.Amount == e.Amount && a.Who == e.Who,
                (DamageEachOpponentEffect e, DamageEachOpponentEffect a) => a.Amount == e.Amount,
                (DamageEachPlayerEffect e, DamageEachPlayerEffect a) => a.Amount == e.Amount,
                (OdricChooseBlockersEffect, OdricChooseBlockersEffect) => true,
                (ToughnessXBounceEffect e, ToughnessXBounceEffect a) => a.Subject == e.Subject && a.Count == e.Count,
                (DistributeCastXAmongCommandersEffect, DistributeCastXAmongCommandersEffect) => true,
                (ExileOpponentsTopCastAnyColorEffect, ExileOpponentsTopCastAnyColorEffect) => true,
                (ModifyControlledCreatureStatsByValueEffect e, ModifyControlledCreatureStatsByValueEffect a) => a.Value.GetType() == e.Value.GetType(),
                (OpusCastEffect e, OpusCastEffect a) => a.Power == e.Power && a.Toughness == e.Toughness && a.PayoffKind == e.PayoffKind,
                (AttackSelfPumpEffect e, AttackSelfPumpEffect a) => a.Power == e.Power && a.Toughness == e.Toughness,
                (BasePowerToughnessEffect e, BasePowerToughnessEffect a) => a.Power == e.Power && a.Toughness == e.Toughness && a.Target == e.Target,
                (SourceCanAttackIgnoringDefenderEffect, SourceCanAttackIgnoringDefenderEffect) => true,
                (LoseSourceKeywordEffect e, LoseSourceKeywordEffect a) => a.Keyword == e.Keyword && a.Persistent == e.Persistent,
                (TargetCanAttackIgnoringDefenderEffect, TargetCanAttackIgnoringDefenderEffect) => true,
                (CreateTokenEffect e, CreateTokenEffect a) when e.Amount is not StaticValue && a.Amount is not StaticValue
                    => a.TokenDefinitionId == e.TokenDefinitionId && a.Tapped == e.Tapped && a.Attacking == e.Attacking
                    && a.CounterType is null && a.CounterAmount is null && a.Amount.GetType() == e.Amount.GetType(),
                (CreateTokenEffect e, CreateTokenEffect a) => a.TokenDefinitionId == e.TokenDefinitionId && a.Tapped == e.Tapped && a.Attacking == e.Attacking
                    && a.CounterType is null && a.CounterAmount is null
                    && a.Amount is StaticValue { Value: var made } && e.Amount is StaticValue { Value: var wanted } && made == wanted,
                // The remaining clause effects carry every parameter in their id ("entry-scry:2", "lose-life-each-player:1").
                (EntryScryEffect or GraveyardReturnSweepEffect or LoseLifeEachPlayerEffect or EachPlayerSacrificeEffect or EventPlayerSacrificeEffect or PlusOneCounterOnSourceEffect or EventObjectCounterEffect or EventObjectUntapEffect or EventObjectControllerLoseLifeEffect
                    or SacrificeSourceEffect or SacrificeUnlessCastColorEffect or BecomeArtifactCreatureSelfEffect or SacrificeEffect or ReturnSourceToHandEffect or TapEnchantedCreatureEffect or UntapEnchantedCreatureEffect or TapSourceEffect or AttachedHostEffect or DoubleSourcePowerUntilEndOfTurnEffect or ExileAllGraveyardsEffect
                    or ModifyControlledCreatureStatsEffect or UntapSourceEffect or DrawEachPlayerEffect
                    or GainEventAmountLifeEffect or DrawEventAmountEffect or SourceEventAmountCountersEffect or EventAmountCreateTreasureTokensEffect or EventAmountCreateTokensEffect or EventAmountInvestigateEffect or EventAmountDamageToControllerEffect or SurveilEffect or ProliferateEffect or ResolutionChoiceEffect
                    or CounterOnEachCreatureEffect or MillSelfEffect or ShuffleGraveyardIntoLibraryEffect or PlayersMillEffect or SourceDamageSweepEffect or EachPlayerWheelEffect
                    or EventPlayerDamageEffect or EventPlayerLosesLifeEffect or EventPlayerDiscardHandEffect or EventPlayerLosesGameEffect or EventSpellGrantKeywordEffect or EventPlayerMillsEffect or EventPlayerPoisonEffect or EventPlayerCreaturesDamageEffect or DelayedDrawEffect
                    or MayDiscardThenEffect or TransformSelfEffect
                    or DiscardEffect or GrantSourceKeywordEffect or SourceTurnRestrictionEffect or NamedCounterOnSourceEffect or SkipSourceNextUntapEffect or PreventSourceCombatDamageToAndByEffect or LoyaltyOnEachPlaneswalkerEffect or DeathsThisTurnCountersEffect or TeferisPuzzleBoxEffect or ReturnKickedUpToEffect
                    or SubjectGroupEffect or TopCardsPickEffect or SubjectDamageSweepEffect or RevealTakeAllEffect or TopCardSortEffect
                    or EntryLibrarySearchEffect or InterveningIfGate or GetEnergyEffect or CountedSelfPumpEffect
                    or DamageEachOpponentForEachEffect
                    or CountedGainOrDrawEffect or RemoveCounterOrSacrificeEffect or EitherOrEffect or DrainEachEffect or ImpulseExileEffect or EventPlayerImpulseEffect
                    or CountedProgramEffect or AnimateSelfEffect or ReturnSourceFromGraveyardEffect or ReturnDiedAsEnchantmentEffect or ReflexiveTriggerEffect
                    or HostCountersEffect or EventPlayerExilesTopEffect or CreateTokenCopyEffect or FlickerEffect or EndOfCombatSourceEffect or SourceToLibraryTopEffect or DefendingPlayerEffect or DefendingPlayerMayDrawEffect or HandWheelEffect or DoubleCountersOnSourceEffect or DoubleCountersOnControlledCreaturesEffect or DoubleCountersOnHostEffect or EventPlayerRetainedManaEffect
                    or CastSpellDealsDamageEffect or LoseLifeLostThisTurnEffect or AttachEquipmentPairChoiceEffect
                    or OpponentDiscardUnlessEffect or EventPlayerLoseLifeIfHandAtMostEffect or DrawPerLowHandOpponentEffect
                    or GainControlByMostLifeEffect or SuspectSelfEffect or SuspectEnchantedEffect or UnsuspectAllEffect
                    or MillExileRandomGraveyardEffect or RevealUntilKindToHandEffect or FisherUpkeepEffect or SylvanLibraryEffect
                    or DiscardAtRandomEffect or MonkExileTopEffect or ExileTopOfEventLibraryFaceDownEffect or ExileDiscardedCardFromGraveyardEffect
                    or EachPlayerFoodEffect or OtherAttackersTargetPumpEffect or DelayedReturnSelfSkipDrawEffect
                    or TokenInsteadByLandNamesEffect or TreasuresIfSourcePowerEffect or ReturnLinkedExileEffect or DamageEachOpponentByOwnCountEffect or SweepCountersOnSourceEffect or RandomGraveyardCardEffect or DestroyEachTypeManaValueAtMostEffect or RevealTopToHandLoseLifeEffect or RevealTopToHandOpponentsLoseLifeEffect or CreateTokenThenAttachSourceEffect or SacrificedValueEffect or EventPlayerDrawEffect or RemoveSourceFromCombatEffect or AdditionalCombatEffect or UntapAttackedCreaturesEffect or UntapAttackingCreaturesEffect or UntapControlledCreaturesEffect or UntapSourceAndControlledSubtypeCreaturesEffect or SwitchSourcePowerToughnessEffect or CopyEventSpellEffect or SelfExtraTurnRecipe.ExtraTurnInstruction or SkipNextTurnsEffect or KarooReturnOrSacrificeEffect or LoseHalfLifeEffect or WinGameEffect or LoseGameEffect or RevealTopLifeEffect or RiderCounterChoiceEffect or RiderReturnChoiceEffect or LoseLifeUnlessAttackedEffect or CrewedVehicleGrantEffect or CalamityCopyChoiceEffect or FortuneChoiceEffect or GitrogSacrificeChoiceEffect or GrantFlashbackAllEffect or PerpetualDamageChoiceEffect or BecomePreparedEffect or ConditionalClauseEffect or ExileFromGraveyardBecomePreparedEffect or ManifestTopEffect or ManifestDreadEffect or ManifestMayEffect or ManifestFromHandEffect or CounterOnManifestedEffect or AttachSourceToManifestedEffect or IncubateEffect or DiscardUnlessKindEffect or AttachedHostDamageEffect or AttachedHostLosesLifeEffect or AttachedHostMillEffect or DestroyAttachedHostEffect or InspiringCallEffect or ReturnRandomGraveyardEffect or MoveCountersFromSourceEffect or MoveCountersToTargetEffect or MoveCountersNowEffect or PutFromHandAttackingEffect or EtaliExileCastEffect or ShuffleHandAndGraveyardEffect or ExileSourceEffect or ExileAndReturnTransformedEffect or OtherAttackersBoostEffect or DestroyTargetGainLifeEffect or TragicSlipEffect or DispatchEffect or ScuteSwarmLandfallEffect or EnteredLandSubtypeCountersEffect or CreateTokenWithHasteEffect or AssignNoCombatDamageEffect or GetEmblemEffect or DevotionDrainEffect or PutCreatureFromHandEffect or ReturnUpToOneCreatureFromGraveyardEffect or UntapAllLandsYouControlEffect or DestroyUpToOneEachEffect or PutCounterOnCreatureYouControlEffect or WarPeaceEffect or TargetPlayerSearchBasicLandTappedEffect or MarkReturnOnDeathEffect or GainControlOfSourceByEventPlayerEffect or DestroyEachDamagedBySourceEffect or RevealUntilLandMillEffect or SacrificeAllButChosenCreaturesEffect or PowerSurgeDamageEffect or DestroyChosenCreatureEffect or SourceDamageToControllerUnlessEnteredEffect or DemonicHordesUpkeepEffect or TapSelfUnlessPayLifeUpkeepEffect or LoseLifeUnlessOpponentLowEffect, var a)
                    => a.GetType() == expected.GetType() && a.Id == expected.Id,
                (TakeDesignationEffect e, TakeDesignationEffect a) => e == a,
                (AddCounterToSelfEffect e, AddCounterToSelfEffect a) => a.CounterType == e.CounterType && a.Count == e.Count,
                (AddManaEffect e, AddManaEffect a) => a.Color == e.Color && a.Amount == e.Amount,
                (PayLifeThenEffect e, PayLifeThenEffect a) => e.Amount == a.Amount && e.Inner.Count == a.Inner.Count
                    && e.Inner.Zip(a.Inner).All(pair => Same(pair.First, pair.Second)),
                (PayEnergyThenEffect e, PayEnergyThenEffect a) => e.Amount == a.Amount && e.Inner.Count == a.Inner.Count
                    && e.Inner.Zip(a.Inner).All(pair => Same(pair.First, pair.Second)),
                (OptionalTriggerEffect e, OptionalTriggerEffect a) => e.Inner.Count == a.Inner.Count
                    && e.Inner.Zip(a.Inner).All(pair => Same(pair.First, pair.Second)),
                (OptionalPaymentEffect e, OptionalPaymentEffect a) => e.CostText == a.CostText && e.Unless == a.Unless && e.EventPayer == a.EventPayer && e.SourcePowerCost == a.SourcePowerCost && e.Cumulative == a.Cumulative && e.CapAtEventAmount == a.CapAtEventAmount && e.Inner.Count == a.Inner.Count
                    && e.Inner.Zip(a.Inner).All(pair => Same(pair.First, pair.Second)),
                (RetainedManaEffect e, RetainedManaEffect a) => e.Inner.Count == a.Inner.Count
                    && e.Inner.Zip(a.Inner).All(pair => Same(pair.First, pair.Second)),
                _ => false,
            };

    /// <summary>The body after the first occurrence of an event marker such as " dies, ".</summary>
    internal static string? BodyAfter(string text, string marker)
    {
        var at = text.IndexOf(marker, StringComparison.Ordinal);
        return at < 0 ? null : text[(at + marker.Length)..].Trim();
    }
}
