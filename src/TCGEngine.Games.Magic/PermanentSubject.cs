// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// A printed permanent description as a predicate over the current game: "nonartifact, nonblack creature", "creature with
/// flying", "creature with power 2 or less", "tapped artifact creature an opponent controls", "attacking or blocking
/// creature", "green or white creature", "non-Elf creature". Every word must be understood; an unknown word refuses the
/// whole subject rather than widening the target set (a filter that quietly loses "nonblack" targets black creatures).
/// Characteristics are read as they currently are (CR 109.3, 613), so a face-down creature is a colorless, typeless 2/2.
/// </summary>
public static partial class PermanentSubject
{
    public delegate bool Test(MatchState state, CardInstance card, PlayerId chooser);

    private static readonly string[] Colors = ["white", "blue", "black", "red", "green"];

    internal static readonly string[] OutlawTypes = ["Assassin", "Mercenary", "Pirate", "Rogue", "Warlock"];

    private static readonly HashSet<string> Types = new(StringComparer.Ordinal)
    {
        "creature", "artifact", "enchantment", "land", "planeswalker", "battle",
    };

    private static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
    {
        MagicKeywords.Flying, MagicKeywords.FirstStrike, MagicKeywords.DoubleStrike, MagicKeywords.Deathtouch,
        MagicKeywords.Lifelink, MagicKeywords.Trample, MagicKeywords.Vigilance, MagicKeywords.Haste, MagicKeywords.Defender,
        MagicKeywords.Reach, MagicKeywords.Menace, MagicKeywords.Hexproof, MagicKeywords.Indestructible, MagicKeywords.Shroud,
    };

    // Subtypes that are not creature types: a description ending in one of them is not a creature description.
    private static readonly HashSet<string> NonCreatureSubtypes = new(StringComparer.Ordinal)
    {
        "Aura", "Equipment", "Vehicle", "Treasure", "Clue", "Food", "Blood", "Saga", "Shrine", "Forest", "Island", "Swamp",
        "Mountain", "Plains", "Gate", "Desert", "Lair", "Locus", "Fortification", "Curse", "Cartouche", "Class", "Room", "Case",
        "Powerstone", "Map", "Gold", "Incubator", "Rune", "Background", "Attraction", "Contraption", "Cave", "Sphere", "Mine",
        "Tower", "Power-Plant", "Urza's",
    };

    private static bool IsCreatureTypeNoun(string word) => CreatureTypeNoun(word) is not null;

    private static readonly HashSet<string> KnownCreatureTypes = new(CreatureTypes.All, StringComparer.Ordinal);

    // "Goblin", "Goblins", "Elves", "Wolves", "Fairies" -> the creature type (CR 205.3m), or null.
    internal static string? CreatureTypeNoun(string word)
    {
        if (word.Length < 2 || !char.IsUpper(word[0]) || NonCreatureSubtypes.Contains(word)) return null;
        if (KnownCreatureTypes.Contains(word)) return word;
        foreach (var (plural, single) in new[] { ("ves", "f"), ("ies", "y"), ("es", ""), ("s", "") })
            if (word.EndsWith(plural, StringComparison.Ordinal) && word[..^plural.Length] + single is var candidate
                && KnownCreatureTypes.Contains(candidate))
                return candidate;
        return null;
    }

    [GeneratedRegex(@"\A(?<rest>.+?) with (?<stat>power|toughness|mana value|converted mana cost) (?<n>\d+)(?: or (?<dir>less|greater))?\z", RegexOptions.CultureInvariant)]
    private static partial Regex StatSuffix();

    // "creature without flying that's attacking you" (Ice Floe): the attacker aimed at the chooser.
    [GeneratedRegex(@"\A(?<rest>.+?) that's attacking you\z", RegexOptions.CultureInvariant)]
    private static partial Regex AttackingYouSuffix();

    private static bool AttackingYou(MatchState state, CardInstance card, PlayerId chooser) =>
        card.IsAttacking && (state.PhaseContext is MagicCombatContext combat
            ? combat.DefenderOf(card.Id) == chooser
            : card.AttackingPlayer != chooser);

    [GeneratedRegex(@"\A(?<rest>.+?) (?<with>with|without) (?<kw>[a-z ]+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex KeywordSuffix();

    // "creature that was / has been dealt damage this turn", "creature with a -1/-1 counter on it",
    // "permanent that's black or red", "creature that entered the battlefield this turn",
    // "creature that's one or more colors".
    [GeneratedRegex(@"\A(?<rest>.+?) (?:that (?:was|has been) (?<damaged>dealt damage this turn)|that (?<entered>entered the battlefield this turn)|with (?:a|an|one or more) (?:(?<counter>[+-]\d/[+-]\d|[a-z]+) )?(?<anycounter>counters? on it)|(?<colored>that's one or more colors)|that's (?<that>[a-z]+(?: or [a-z]+)?))\z", RegexOptions.CultureInvariant)]
    private static partial Regex StateSuffix();

    private static Test? StateTest(Match match)
    {
        if (match.Groups["entered"].Success) return (state, card, _) => card.TurnEnteredPlay == state.TurnNumber;
        if (match.Groups["colored"].Success) return (state, card, _) => Colors.Any(color => IsColored(state, card, color));
        if (match.Groups["damaged"].Success) return (_, card, _) => card.HasTurnBound(MagicTurnDamage.Kind);
        // "with a counter on it": any kind of counter.
        if (match.Groups["anycounter"].Success && !match.Groups["counter"].Success)
            return (_, card, _) => card.Counters.Any(counter => counter.Amount > 0);
        if (match.Groups["counter"].Success)
        {
            var counter = match.Groups["counter"].Value;
            return (_, card, _) => card.CounterTotal(counter) > 0;
        }
        var words = match.Groups["that"].Value.Split(" or ");
        var tests = words.Select(Qualifier).ToArray();
        if (tests.Any(test => test is null)) return null;
        return (state, card, chooser) => tests.Any(test => test!(state, card, chooser));
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Test?> Cache = new(StringComparer.Ordinal);

    /// <summary>The predicate of the whole subject, or null when any word is not understood.</summary>
    public static Test? Read(string subject) => Cache.GetOrAdd(subject, Parse);

    /// <summary>
    /// The same subject asked of an object that has just left the battlefield (look-back, CR 603.10a): the characteristics it has
    /// now in its new zone stand for the last ones it had as a permanent. Used by leaves-the-battlefield watchers only.
    /// </summary>
    internal static Test? ReadLookBack(string subject) => LookBackCache.GetOrAdd(subject, text => Parse(text, lookBack: true));

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Test?> LookBackCache = new(StringComparer.Ordinal);

    /// <summary>Whether every permanent the subject admits is a creature (for creature-only instructions).</summary>
    internal static bool IsCreatureSubject(string subject) => Read(subject) is not null && CreatureNoun(subject);

    // Whether a disjunction part ends in its noun ("enchanted creature", "artifact", "Vehicle"):
    // the guard that keeps shared-noun forms ("attacking", "green") out of the alternation reading.
    private static bool EndsWithNoun(string part)
    {
        var last = part.Split(' ', StringSplitOptions.RemoveEmptyEntries)[^1].TrimEnd(',');
        return Types.Contains(last) || last == "permanent" || last == "token"
            || CreatureTypeNoun(last) is not null || NonCreatureSubtypes.Contains(last)
            || last is "Plains" or "Island" or "Islands" or "Swamp" or "Swamps" or "Mountain" or "Mountains" or "Forest" or "Forests";
    }

    private static bool CreatureNoun(string subject)
    {
        var text = StripController(subject).Text;
        while (StatSuffix().Match(text) is { Success: true } stat) text = stat.Groups["rest"].Value;
        while (KeywordSuffix().Match(text) is { Success: true } kw && Keywords.Contains(kw.Groups["kw"].Value)) text = kw.Groups["rest"].Value;
        while (StateSuffix().Match(text) is { Success: true } state) text = state.Groups["rest"].Value;
        // "Zombie token": the token word trails the creature-type noun.
        if (text.EndsWith(" token", StringComparison.Ordinal)) text = text[..^" token".Length];
        var last = text.Split(' ')[^1];
        return text.EndsWith("creature", StringComparison.Ordinal) && !text.EndsWith(" or creature", StringComparison.Ordinal)
            || IsCreatureTypeNoun(last) && !text.Contains(" or ", StringComparison.Ordinal);
    }

    // "creature you control with a +1/+1 counter on it": the controller phrase moves behind the qualifier it precedes.
    [GeneratedRegex(@"\A(?<base>.+?) (?<ctrl>you control|you don't control|an opponent controls|your opponents control|your opponent controls) (?<suffix>(?:with|without|that) .+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex InnerController();

    private static string ControllerLast(string subject) =>
        InnerController().Match(subject) is { Success: true } inner
            ? $"{inner.Groups["base"].Value} {inner.Groups["suffix"].Value} {inner.Groups["ctrl"].Value}" : subject;

    private static (string Text, Test? Controller) StripController(string subject)
    {
        subject = ControllerLast(subject);
        foreach (var (suffix, test) in new (string, Test)[]
                 {
                     (" you control", (_, card, chooser) => card.Controller == chooser),
                     (" you don't control", (_, card, chooser) => card.Controller != chooser),
                     (" an opponent controls", (state, card, chooser) => card.Controller != chooser
                         && state.OpponentsOf(chooser, null).Any(player => player.Id == card.Controller)),
                     (" your opponents control", (state, card, chooser) => card.Controller != chooser
                         && state.OpponentsOf(chooser, null).Any(player => player.Id == card.Controller)),
                     (" your opponent controls", (state, card, chooser) => card.Controller != chooser
                         && state.OpponentsOf(chooser, null).Any(player => player.Id == card.Controller)),
                     // In a combat trigger: the player the attack is aimed at (DefendingPlayer.Of).
                     (" defending player controls", (state, card, _) => DefendingPlayer.Of(state) is { } defending && card.Controller == defending),
                 })
            if (subject.EndsWith(suffix, StringComparison.Ordinal))
                return (subject[..^suffix.Length], test);
        return (subject, null);
    }

    private static Test? Parse(string subject) => Parse(subject, lookBack: false);

    private static Test? Parse(string subject, bool lookBack)
    {
        var tests = new List<Test>();
        var (text, controller) = StripController(subject.Trim());
        if (controller is not null) tests.Add(controller);

        // A disjunction of whole subjects ("enchanted creature or enchantment creature"): every part
        // ends in a noun and parses on its own. Comma lists and shared-noun forms ("attacking or
        // blocking creature", "green or white creature") keep their existing readings below.
        if (!text.Contains(',', StringComparison.Ordinal) && text.Contains(" or ", StringComparison.Ordinal))
        {
            var parts = text.Split(" or ", StringSplitOptions.None);
            if (parts.Length > 1 && parts.All(part => EndsWithNoun(part.Trim()))
                && parts.Select(part => Parse(part.Trim(), lookBack)).ToArray() is { } parsed
                && parsed.All(test => test is not null))
            {
                var alternatives = parsed.Select(test => test!).ToArray();
                var any = lookBack
                    ? (Test)((state, card, chooser) => alternatives.Any(test => test(state, card, chooser)))
                    : (Test)((state, card, chooser) => card.Zone.Kind == ZoneKind.Battlefield
                        && alternatives.Any(test => test(state, card, chooser)));
                tests.Add(any);
                var combined = tests.ToArray();
                return (state, card, chooser) => combined.All(test => test(state, card, chooser));
            }
        }

        // Suffix qualifiers: "with power 2 or less", "with flying", "without flying".
        while (true)
        {
            if (StatSuffix().Match(text) is { Success: true } stat)
            {
                if (!int.TryParse(stat.Groups["n"].Value, CultureInfo.InvariantCulture, out var n)) return null;
                var less = stat.Groups["dir"].Value == "less";
                var greater = stat.Groups["dir"].Value == "greater";
                Func<MatchState, CardInstance, int> value = stat.Groups["stat"].Value switch
                {
                    "power" => MagicRules.PowerOf,
                    "toughness" => MagicRules.ToughnessOf,
                    _ => (state, card) => card.IsFaceDown ? 0 : (int)MagicPermanentManaValue.Of(state, card),
                };
                tests.Add((state, card, _) => less ? value(state, card) <= n : greater ? value(state, card) >= n : value(state, card) == n);
                text = stat.Groups["rest"].Value;
                continue;
            }
            if (AttackingYouSuffix().Match(text) is { Success: true } attackingYou)
            {
                tests.Add((state, card, chooser) => AttackingYou(state, card, chooser));
                text = attackingYou.Groups["rest"].Value;
                continue;
            }
            if (StateSuffix().Match(text) is { Success: true } stateSuffix)
            {
                if (StateTest(stateSuffix) is not { } stateTest) return null;
                tests.Add(stateTest);
                text = stateSuffix.Groups["rest"].Value;
                continue;
            }
            if (KeywordSuffix().Match(text) is { Success: true } kw && Keywords.Contains(kw.Groups["kw"].Value))
            {
                var keyword = kw.Groups["kw"].Value;
                var without = kw.Groups["with"].Value == "without";
                tests.Add((state, card, _) => MagicRules.HasBlockingKeyword(state, card, keyword) != without);
                text = kw.Groups["rest"].Value;
                continue;
            }
            break;
        }

        // The noun: one card type, a union "artifact or creature", "permanent", or a type pair "artifact creature".
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return null;
        var end = words.Length;
        var nouns = new List<string>();
        if (words[^1] == "permanent") { end--; }
        else if (words[^1] == "token") { tests.Add((_, card, _) => card.IsToken); end--; }
        // "attacking Human", "Goblin you control": a creature type as the noun (a creature or Kindred card with that type).
        // "Forests", "Island": a basic land type as the noun.
        else if (words[^1] switch
                 {
                     "Plains" => "Plains", "Island" or "Islands" => "Island", "Swamp" or "Swamps" => "Swamp",
                     "Mountain" or "Mountains" => "Mountain", "Forest" or "Forests" => "Forest", _ => null,
                 } is { } landType)
        {
            tests.Add((state, card, _) => MagicRules.HasCurrentSubtype(state, card.Id, landType));
            end--;
        }
        else if (CreatureTypeNoun(words[^1]) is { } noun)
        {
            tests.Add((state, card, _) => MagicRules.HasCurrentSubtype(state, card.Id, noun));
            end--;
        }
        // "creature or Vehicle": a card type unioned with a noncreature subtype as the last noun.
        else if (words.Length >= 3 && words[^2] == "or" && Types.Contains(words[^3].TrimEnd(','))
            && NonCreatureSubtypes.Contains(words[^1]))
        {
            var leftType = words[^3].TrimEnd(',');
            var subtype = words[^1];
            // Artifact subtypes are type symbols, not creature types: HasCurrentSubtype only knows
            // creature types, so the subtype half reads the current type symbols directly.
            tests.Add((state, card, _) => HasType(state, card, leftType)
                || MagicRules.HasCurrentType(state, card.Id, subtype));
            end -= 3;
        }
        // A bare noncreature subtype as the whole noun ("Mount or Vehicle" above, "a Vehicle"):
        // the subtype symbol itself, read like the union branch reads it.
        else if (words.Length == 1 && NonCreatureSubtypes.Contains(words[^1]))
        {
            tests.Add((state, card, _) => MagicRules.HasCurrentType(state, card.Id, words[^1]));
            end--;
        }
        else
        {
            if (!Types.Contains(words[^1])) return null;
            nouns.Add(words[^1]);
            end--;
            if (end >= 2 && words[end - 1] == "or" && Types.Contains(words[end - 2].TrimEnd(',')))
            {
                var union = new List<string> { words[end - 2].TrimEnd(','), nouns[0] };
                end -= 2;
                // "artifact, enchantment, or land": every comma-listed type before the "or" belongs to the union.
                if (words[end].EndsWith(',')) // the word just taken was comma-listed, so earlier ones may be too
                    while (end >= 1 && words[end - 1].EndsWith(',') && Types.Contains(words[end - 1].TrimEnd(',')))
                    {
                        union.Insert(0, words[end - 1].TrimEnd(','));
                        end--;
                    }
                tests.Add((state, card, _) => union.Any(noun => HasType(state, card, noun)));
                nouns.Clear();
            }
        }
        foreach (var noun in nouns.ToArray()) tests.Add((state, card, _) => HasType(state, card, noun));

        // Prefix qualifiers, comma- or space-separated: colors, "non"-negations, states, supertypes, subtypes, type pairs.
        var prefix = words[..end];
        for (var i = 0; i < prefix.Length; i++)
        {
            var word = prefix[i].TrimEnd(',');
            // "green or white", "attacking or blocking", "blue and/or black": an alternative of two qualifiers.
            if (i + 2 < prefix.Length && prefix[i + 1] is "or" or "and/or")
            {
                if (Qualifier(word) is { } left && Qualifier(prefix[i + 2].TrimEnd(',')) is { } right)
                {
                    tests.Add((state, card, chooser) => left(state, card, chooser) || right(state, card, chooser));
                    i += 2;
                    continue;
                }
                return null;
            }
            if (Qualifier(word) is not { } test) return null;
            tests.Add(test);
        }

        var all = tests.ToArray();
        return lookBack ? (state, card, chooser) => all.All(test => test(state, card, chooser))
            : (state, card, chooser) => card.Zone.Kind == ZoneKind.Battlefield && all.All(test => test(state, card, chooser));
    }

    private static bool HasType(MatchState state, CardInstance card, string type) =>
        type == "creature" ? card.IsFaceDown || MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
        : !card.IsFaceDown && MagicRules.HasCurrentType(state, card.Id, char.ToUpperInvariant(type[0]) + type[1..]);

    private static bool IsColored(MatchState state, CardInstance card, string color) =>
        !card.IsFaceDown && MagicRules.HasCurrentColor(state, card.Id, color);

    private static bool IsBlocking(MatchState state, CardInstance card) =>
        state.Battlefields.Any(attacker => state.Cards.Get(attacker.Id).BlockedBy.Contains(card.Id));

    private static Test? Qualifier(string word)
    {
        if (Colors.Contains(word)) return (state, card, _) => IsColored(state, card, word);
        if (Types.Contains(word)) return (state, card, _) => HasType(state, card, word);
        switch (word)
        {
            case "tapped": return (_, card, _) => card.IsTapped;
            case "untapped": return (_, card, _) => !card.IsTapped;
            case "attacking": return (_, card, _) => card.IsAttacking;
            case "blocking": return (state, card, _) => IsBlocking(state, card);
            case "token": return (_, card, _) => card.IsToken;
            case "nontoken": return (_, card, _) => !card.IsToken;
            case "legendary": return (state, card, _) => !card.IsFaceDown && state.Cards.GetDefinition(card.Id).HasType("Legendary");
            case "nonlegendary": return (state, card, _) => card.IsFaceDown || !state.Cards.GetDefinition(card.Id).HasType("Legendary");
            case "colorless": return (state, card, _) => !Colors.Any(color => IsColored(state, card, color));
            case "multicolored": return (state, card, _) => Colors.Count(color => IsColored(state, card, color)) > 1;
            case "monocolored": return (state, card, _) => Colors.Count(color => IsColored(state, card, color)) == 1;
            case "snow": return (state, card, _) => !card.IsFaceDown && MagicRules.HasCurrentSupertype(state, card.Id, "Snow");
            case "nonsnow": return (state, card, _) => card.IsFaceDown || !MagicRules.HasCurrentSupertype(state, card.Id, "Snow");
            // Historic: artifact, legendary, or Saga.
            case "historic": return (state, card, _) => !card.IsFaceDown
                && (MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Artifact)
                    || state.Cards.GetDefinition(card.Id).HasType("Legendary")
                    || MagicRules.HasCurrentSubtype(state, card.Id, "Saga")
                    || state.Cards.GetDefinition(card.Id).HasType("Saga"));
            case "nonbasic": return (state, card, _) => card.IsFaceDown || !state.Cards.GetDefinition(card.Id).HasType("Basic");
            case "basic": return (state, card, _) => !card.IsFaceDown && state.Cards.GetDefinition(card.Id).HasType("Basic");
            // "enchanted permanent": an Aura attached to it.
            case "enchanted": return (state, card, _) => state.Battlefields.Any(aura => aura.Id != card.Id
                && aura.AttachedTo == card.Id && !aura.IsFaceDown && state.Cards.GetDefinition(aura.Id).HasType("Aura"));
            // CR 702.167 outlaw umbrella: Assassin, Mercenary, Pirate, Rogue, Warlock.
            case "outlaw": return (state, card, _) => OutlawTypes.Any(type => MagicRules.HasCurrentSubtype(state, card.Id, type));
            case "non-outlaw": return (state, card, _) => !OutlawTypes.Any(type => MagicRules.HasCurrentSubtype(state, card.Id, type));
        }
        if (word.StartsWith("non-", StringComparison.Ordinal) && word.Length > 4 && char.IsUpper(word[4]))
        {
            var subtype = word[4..];
            return (state, card, _) => !MagicRules.HasCurrentSubtype(state, card.Id, subtype);
        }
        if (word.StartsWith("non", StringComparison.Ordinal) && word.Length > 3)
        {
            var negated = word[3..];
            if (Colors.Contains(negated)) return (state, card, _) => !IsColored(state, card, negated);
            if (Types.Contains(negated)) return (state, card, _) => !HasType(state, card, negated);
            return null;
        }
        // A capitalised creature or artifact type ("Goblin creature", "Equipment artifact",
        // "Assembly-Worker creature": hyphenated type names are one word).
        if (word.Length > 1 && char.IsUpper(word[0]) && word.All(character => char.IsLetter(character) || character == '-'))
            return (state, card, _) => MagicRules.HasCurrentSubtype(state, card.Id, word);
        return null;
    }
}
