// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Affinity for artifacts" (CR 702.41) and self cost-changing sentences ("This spell costs {N} less to cast ...",
/// "~ costs {X} less to cast, where X is ..."): counted while the total cost is determined (CR 601.2f), through
/// MagicRules.SelfCostReductionOf.
/// </summary>
internal static partial class SelfCostCounting
{
    [GeneratedRegex(@"\A(?:Affinity for (?<affinity>[A-Za-z]+)(?: ?(?:<i>)?\(This spell costs \{1\} less to cast for each [A-Za-z ]+ you control\.\)(?:</i>)?)?|(?<who>This spell|[^.]+?) costs? \{(?<n>[1-9])\} (?<dir>less|more) to cast (?:for each (?<each>[A-Za-z0-9 ,'+/-]+?)|if (?<cond>[^.]+)|as long as (?<cond>[^.]+)|during (?<during>[^.]+))\.)\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    // "If there are ten or more creature cards total in all graveyards, Avatar of Woe costs {6} less to cast."
    [GeneratedRegex(@"\AIf (?<cond>[^.]+), (?<who>.+?) costs? \{(?<n>[1-9])\} (?<dir>less|more) to cast\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex LeadingIfSentence();

    // "If your life total is less than your starting life total, this spell costs {X} less to cast, where X is the difference."
    [GeneratedRegex(@"\AIf (?<cond>[^.]+), (?<who>.+?) costs? \{X\} less to cast, where X is the difference\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex DifferenceSentence();

    // "This spell costs {X} less to cast, where X is the total power of creatures you control."
    [GeneratedRegex(@"\A(?<who>.+?) costs? \{X\} less to cast, where X is (?<what>.+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex WhereXSentence();

    // "the total power of creatures you control", "the greatest mana value among Elementals you control", ...
    [GeneratedRegex(@"\Athe (?<agg>total|greatest) (?<stat>power|toughness|mana value|converted mana cost) (?:of|among) (?<subject>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex AggregateSentence();

    // "the greatest number of artifacts an opponent controls"
    [GeneratedRegex(@"\Athe greatest number of (?<subject>.+?) an opponent controls\z", RegexOptions.CultureInvariant)]
    private static partial Regex GreatestOpponentSentence();

    [GeneratedRegex(@"\Ait targets (?<what>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex TargetCondition();

    // "creature card with mana value 3 or less": a card target in any zone, not a permanent description.
    [GeneratedRegex(@"\A(?<kind>noncreature|nonland|artifact|creature|enchantment|land|instant|sorcery|planeswalker|permanent) card(?: with (?<stat>mana value|converted mana cost|power|toughness) (?<n>\d+) or (?<dir>less|greater))?\z", RegexOptions.CultureInvariant)]
    private static partial Regex CardTargetSentence();

    private static readonly string[] BasicLandTypes = ["Plains", "Island", "Swamp", "Mountain", "Forest"];

    private static readonly string[] PartyTypes = ["Cleric", "Rogue", "Warrior", "Wizard"];

    private static readonly string[] ColorWords = ["white", "blue", "black", "red", "green"];

    /// <summary>Your party size: how many party types are among creatures you control (CR 700.8).</summary>
    internal static int PartyCount(MatchState state, PlayerId player) =>
        PartyTypes.Count(type => state.Battlefields.Any(card => card.Controller == player
            && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
            && MagicRules.HasCurrentSubtype(state, card.Id, type)));

    internal sealed record Reduction(int Amount, Func<MatchState, PlayerId, int> Count)
    {
        /// <summary>A count that needs the spell itself (its controller, its name): ForEachCount and condition readers.</summary>
        internal Func<MatchState, CardInstance, int>? OfCard { get; init; }

        /// <summary>A condition on the spell's chosen targets ("if it targets a tapped creature"), checked after targets are
        /// chosen (CR 601.2c before 601.2f); without the cast's targets it does not apply.</summary>
        internal Func<MatchState, PlayerId, IReadOnlyList<CardInstanceId>, int>? OfTargets { get; init; }

        /// <summary>A condition on this turn's history ("if a creature died this turn"), kept by the match's rules.</summary>
        internal Func<MagicRules, MatchState, CardInstance, bool>? OfTurn { get; init; }

        /// <summary>A count kept by the rules instance ("the amount of life you gained this turn").</summary>
        internal Func<MagicRules, MatchState, PlayerId, int>? OfRules { get; init; }

        /// <summary>A condition on the spell's chosen stack targets ("if it targets a creature spell").</summary>
        internal Func<MatchState, PlayerId, IReadOnlyList<StackItemId>, int>? OfStackTargets { get; init; }

        /// <summary>A condition on the cast's announced choices ("if it's bargained").</summary>
        internal Func<IReadOnlyList<string>?, int>? OfChoices { get; init; }
    }

    // "Metalcraft - Stoic Rebuttal costs ..." names the card after its ability word.
    private static string StripAbilityPrefix(string who)
    {
        var dash = who.LastIndexOf(" - ", StringComparison.Ordinal);
        return dash >= 0 ? who[(dash + 3)..] : who;
    }

    private static bool WhoIsSelf(string who, string name) =>
        who.Equals("This spell", StringComparison.OrdinalIgnoreCase) || who == name
        || (name.Contains(',') && who == name[..name.IndexOf(',')]);

    internal static Reduction? Read(string name, string line)
    {
        line = AbilityWords.Strip(line.Trim());
        if (DifferenceSentence().Match(line) is { Success: true } difference)
        {
            if (!WhoIsSelf(StripAbilityPrefix(difference.Groups["who"].Value), name)) return null;
            // The difference is only defined by the condition that the life total is below its starting value.
            if (difference.Groups["cond"].Value is not "your life total is less than your starting life total") return null;
            return new Reduction(1, (state, player) => Math.Max(0, state.Player(player).StartingLife - state.Player(player).Life));
        }
        if (WhereXSentence().Match(line) is { Success: true } whereX)
        {
            if (!WhoIsSelf(StripAbilityPrefix(whereX.Groups["who"].Value), name)) return null;
            return WhereX(whereX.Groups["what"].Value);
        }
        if (LeadingIfSentence().Match(line) is { Success: true } leading)
        {
            var who = StripAbilityPrefix(leading.Groups["who"].Value);
            if (!WhoIsSelf(who, name)) return null;
            var sign = leading.Groups["dir"].Value == "more" ? -1 : 1;
            var leadAmount = sign * (leading.Groups["n"].Value[0] - '0');
            return ConditionReduction(name, leading.Groups["cond"].Value, leadAmount);
        }
        if (Sentence().Match(line) is not { Success: true } match) return null;
        if (match.Groups["who"].Success && !WhoIsSelf(StripAbilityPrefix(match.Groups["who"].Value), name)) return null;
        if (match.Groups["affinity"].Success)
            return Controlled(match.Groups["affinity"].Value) is { } owned ? new(1, owned) : null;
        var amount = (match.Groups["dir"].Value == "more" ? -1 : 1) * (match.Groups["n"].Value[0] - '0');
        if (match.Groups["cond"].Success)
            return ConditionReduction(name, match.Groups["cond"].Value, amount);
        if (match.Groups["during"].Success)
        {
            var when = match.Groups["during"].Value;
            if (when == "your turn")
                return new(amount, (state, player) => state.IsActivePlayer(player) ? 1 : 0);
            if (when == "your end step")
                return new(amount, (state, player) => state.IsActivePlayer(player) && state.Phase == nameof(MagicPhase.End) ? 1 : 0);
            return null;
        }
        var each = match.Groups["each"].Value;
        // "for each card you've drawn this turn" (Inspired Fire): the resource mirror of the
        // second-draw count, evaluated for the casting player while the cost is determined.
        if (each == "card you've drawn this turn")
            return new(amount, (state, player) => state.Player(player).Resources[InterveningIfGate.CardsDrawnTurnKey]);
        // Party (CR 700.8): the number of party types among creatures you control.
        if (each == "creature in your party")
            return new(amount, (state, player) => PartyCount(state, player));
        if (each.EndsWith(" you control", StringComparison.Ordinal))
            return Controlled(each[..^" you control".Length]) is { } owned ? new(amount, owned)
                : ForEachCount.Read(each, name) is { } subject ? new(amount, (_, _) => 0)
                    { OfCard = (state, card) => subject(state, card) } : null;
        if (each == "attacking creature")
            return new(amount, (state, _) => state.Battlefields.Count(card => card.IsAttacking));
        if (each.EndsWith(" in your graveyard", StringComparison.Ordinal))
        {
            var kinds = each[..^" in your graveyard".Length] switch
            {
                "instant and sorcery card" or "instant or sorcery card" or "instant and/or sorcery card"
                    => new[] { MagicCardTypes.Instant, MagicCardTypes.Sorcery },
                "land card" => [MagicCardTypes.Land],
                "creature card" => [MagicCardTypes.Creature],
                "artifact card" => [MagicCardTypes.Artifact],
                "card" => [],
                _ => null,
            };
            if (kinds is not null)
                return new(amount, (state, player) => state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order
                    .Count(id => kinds.Length == 0 || kinds.Any(kind => state.Cards.GetDefinition(id).HasType(kind))));
            // Other lists handled by the shared card-kind reader ("artifact and/or creature card in your
            // graveyard", "noncreature, nonland card in your graveyard") fall through below.
        }
        // "creature on the battlefield" is the spell program's SelfCostReductionEffect (Blasphemous Act), not counted twice.
        if (each == "creature on the battlefield") return null;
        // Any other permanent description the shared for-each reader knows ("permanent you control with oil
        // counters on it", "creature you control with power 4 or greater").
        return ForEachCount.Read(each, name) is { } generic ? new(amount, (_, _) => 0)
            { OfCard = (state, card) => generic(state, card) } : null;
    }

    private static Reduction? ConditionReduction(string name, string condition, int amount)
    {
        if (condition.StartsWith("it targets ", StringComparison.Ordinal)) return TargetReduction(condition, amount);
        if (condition == "it's bargained")
            return new(amount, (_, _) => 0) { OfChoices = choices => Bargain.IsChosen(choices) ? 1 : 0 };
        // Cast-history conditions that include the spell being cast: the spell is not on the stack's cast
        // history yet when the total cost is determined (CR 601.2f precedes 601.2i), so "another" counts past casts.
        if (condition is "you've cast another spell this turn")
            return new(amount, (_, _) => 0)
            {
                OfCard = (state, card) => SpellCastCounts.OfPlayer(state, card.Controller, false, state.TurnNumber) > 0 ? 1 : 0,
            };
        if (condition is "you've cast another instant or sorcery spell this turn")
            return new(amount, (_, _) => 0)
            {
                OfCard = (state, card) => SpellCastCounts.InstantOrSorceryOfPlayer(state, card.Controller, state.TurnNumber) > 0 ? 1 : 0,
            };
        if (condition is "you've cast a noncreature spell this turn" or "you cast a noncreature spell this turn")
            return new(amount, (_, _) => 0)
            {
                OfCard = (state, card) => SpellCastCounts.OfPlayer(state, card.Controller, true, state.TurnNumber) > 0 ? 1 : 0,
            };
        if (condition is "you've cast an instant or sorcery spell this turn" or "you cast an instant or sorcery spell this turn")
            return new(amount, (_, _) => 0)
            {
                OfCard = (state, card) => SpellCastCounts.InstantOrSorceryOfPlayer(state, card.Controller, state.TurnNumber) > 0 ? 1 : 0,
            };
        if (condition is "you've cast a spell this turn" or "you cast a spell this turn")
            return new(amount, (_, _) => 0)
            {
                OfCard = (state, card) => SpellCastCounts.OfPlayer(state, card.Controller, false, state.TurnNumber) > 0 ? 1 : 0,
            };
        if (InterveningIfGate.ReadStateCondition(condition, name) is { } holds)
            return new(amount, (_, _) => 0) { OfCard = (state, card) => holds(state, card) ? 1 : 0 };
        // State-only conditions that mention "this turn" (drawn cards, resource-backed counts): the public
        // state condition path refuses those, but their resource mirrors are snapshot-safe at casting time.
        if (StaticCreatureGrants.ReadCondition(condition, name) is { } stateHolds)
            return new(amount, (_, _) => 0) { OfCard = (state, card) => stateHolds(state, card) ? 1 : 0 };
        if (MagicRules.ReadTurnCondition(condition) is { } happened)
            return new(amount, (_, _) => 0) { OfTurn = happened };
        return null;
    }

    private static Reduction? TargetReduction(string condition, int amount)
    {
        if (TargetCondition().Match(condition) is not { Success: true } target) return null;
        var what = target.Groups["what"].Value.Trim();
        if (what.StartsWith("a ", StringComparison.Ordinal)) what = what[2..];
        else if (what.StartsWith("an ", StringComparison.Ordinal)) what = what[3..];
        if (what.EndsWith(" spell", StringComparison.Ordinal))
        {
            if (SpellDescription(what[..^" spell".Length]) is not { } spellTest) return null;
            return new(amount, (_, _) => 0)
            {
                OfStackTargets = (state, _, stackTargets) => stackTargets.Any(id =>
                    state.Stack.FirstOrDefault(entry => entry.Id == id) is { Kind: StackItemKind.Spell } entry
                    && spellTest(state, entry.SourceCard)) ? 1 : 0,
            };
        }
        if (CardTargetSentence().Match(what) is { Success: true } cardTarget)
        {
            var kind = cardTarget.Groups["kind"].Value;
            var stat = cardTarget.Groups["stat"].Success ? cardTarget.Groups["stat"].Value : null;
            var bound = cardTarget.Groups["n"].Success
                ? int.Parse(cardTarget.Groups["n"].Value, CultureInfo.InvariantCulture) : (int?)null;
            var less = cardTarget.Groups["dir"].Value == "less";
            Func<MatchState, CardDefinition, bool> kindTest = kind switch
            {
                "noncreature" => (state, def) => !def.HasType(MagicCardTypes.Creature),
                "nonland" => (state, def) => !def.HasType(MagicCardTypes.Land),
                "permanent" => (state, def) => MagicCardTypes.IsPermanent(def.Types),
                _ => (state, def) => def.HasType(char.ToUpperInvariant(kind[0]) + kind[1..]),
            };
            Func<MatchState, CardDefinition, int>? value = stat switch
            {
                null => null,
                "mana value" or "converted mana cost" => (_, def) => (int)MagicPermanentManaValue.OfDefinition(def),
                "power" => (_, def) => def.Stats.Power,
                _ => (_, def) => def.Stats.Toughness,
            };
            return new(amount, (_, _) => 0)
            {
                OfTargets = (state, _, chosen) => chosen.Any(id => state.Cards.TryGet(id) is { } card
                    && kindTest(state, state.Cards.GetDefinition(card.Id))
                    && (bound is null || (less ? value!(state, state.Cards.GetDefinition(card.Id)) <= bound
                        : value!(state, state.Cards.GetDefinition(card.Id)) >= bound))) ? 1 : 0,
            };
        }
        // "spell or ability that targets..." is a stack-target relationship, not a card description.
        if (what.Contains(" or ability", StringComparison.Ordinal) || PermanentSubject.Read(what) is not { } test) return null;
        return new(amount, (_, _) => 0)
        {
            OfTargets = (state, player, chosen) => chosen.Any(id => state.Cards.TryGet(id) is { } card
                && test(state, card, player)) ? 1 : 0,
        };
    }

    private static Func<MatchState, CardInstanceId, bool>? SpellDescription(string description)
    {
        var alternatives = description.Split(" or ", StringSplitOptions.TrimEntries);
        if (alternatives.Length > 1)
        {
            var parts = alternatives.Select(SpellDescription).ToArray();
            if (parts.Any(part => part is null)) return null;
            return (state, id) => parts.Any(part => part!(state, id));
        }
        var text = description.Trim();
        if (text == "noncreature") return (state, id) => !MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature);
        if (text == "nonland") return (state, id) => !MagicRules.HasCurrentType(state, id, MagicCardTypes.Land);
        if (text == "colorless") return (state, id) => !ColorWords.Any(color => MagicRules.HasCurrentColor(state, id, color));
        if (text == "multicolored") return (state, id) => ColorWords.Count(color => MagicRules.HasCurrentColor(state, id, color)) > 1;
        if (text == "monocolored") return (state, id) => ColorWords.Count(color => MagicRules.HasCurrentColor(state, id, color)) == 1;
        if (ColorWords.Contains(text)) return (state, id) => MagicRules.HasCurrentColor(state, id, text);
        const string permanent = "permanent";
        if (text == permanent) return (state, id) => state.Cards.TryGet(id) is { } card
            && MagicCardTypes.IsPermanent(state.Cards.GetDefinition(card.Id).Types);
        if (text is "artifact" or "creature" or "enchantment" or "instant" or "land" or "planeswalker" or "sorcery" or "battle"
            or "kindred" or "tribal")
        {
            var type = char.ToUpperInvariant(text[0]) + text[1..];
            return (state, id) => MagicRules.HasCurrentType(state, id, type);
        }
        return null;
    }

    private static bool PermanentTest(string subject, out PermanentSubject.Test test)
    {
        var normalized = ForEachCount.SingularSubject(subject.Trim()) ?? subject.Trim();
        if (PermanentSubject.Read(normalized) is { } parsed)
        {
            test = parsed;
            return true;
        }
        test = null!;
        return false;
    }

    private static Reduction? WhereX(string what)
    {
        what = what.Trim();
        if (what.StartsWith("your devotion to ", StringComparison.Ordinal))
        {
            var color = what["your devotion to ".Length..];
            if (!ColorWords.Contains(color)) return null;
            return new Reduction(1, (state, player) => DevotionDrainEffect.DevotionOf(state, player, color));
        }
        if (what == "the number of differently named lands you control")
            return new Reduction(1, (state, player) => state.Battlefields
                .Where(card => card.Controller == player && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land))
                .Select(card => state.Cards.GetDefinition(card.Id).Name).Distinct(StringComparer.Ordinal).Count());
        if (what == "the amount of life you gained this turn")
            return new Reduction(1, (_, _) => 0)
            {
                OfRules = (rules, _, player) => (int)Math.Clamp(rules.LifeGainedThisTurn(player), 0, int.MaxValue),
            };
        if (GreatestOpponentSentence().Match(what) is { Success: true } opponent
            && PermanentTest(opponent.Groups["subject"].Value, out var opponentTest))
            return new Reduction(1, (state, player) =>
            {
                var maximum = 0;
                foreach (var seat in state.Players.Where(seat => seat.Id != player && !seat.HasLost))
                    maximum = Math.Max(maximum, state.Battlefields.Count(card => card.Controller == seat.Id
                        && opponentTest(state, card, seat.Id)));
                return maximum;
            });
        if (AggregateSentence().Match(what) is not { Success: true } aggregate) return null;
        var stat = aggregate.Groups["stat"].Value;
        var subject = aggregate.Groups["subject"].Value;
        string? excluded = null;
        var notNamed = subject.IndexOf(" not named ", StringComparison.Ordinal);
        if (notNamed > 0)
        {
            excluded = subject[(notNamed + " not named ".Length)..];
            subject = subject[..notNamed];
        }
        if (!PermanentTest(subject, out var test)) return null;
        var total = aggregate.Groups["agg"].Value == "total";
        Func<MatchState, CardInstance, int> value = stat switch
        {
            "power" => (state, card) => Math.Max(0, MagicRules.PowerOf(state, card)),
            "toughness" => (state, card) => Math.Max(0, MagicRules.ToughnessOf(state, card)),
            _ => (state, card) => card.IsFaceDown ? 0 : (int)Math.Max(0, MagicPermanentManaValue.Of(state, card)),
        };
        return new Reduction(1, (state, player) =>
        {
            var values = state.Battlefields
                .Where(card => card.Controller == player && test(state, card, player)
                    && (excluded is null || !string.Equals(state.Cards.GetDefinition(card.Id).Name, excluded, StringComparison.Ordinal)))
                .Select(card => value(state, card)).ToArray();
            return total ? values.Sum() : values.DefaultIfEmpty(0).Max();
        });
    }

    /// <summary>"artifacts", "artifact", "creatures", "Islands", "Slivers", "Equipment": permanents the caster controls.</summary>
    private static Func<MatchState, PlayerId, int>? Controlled(string what)
    {
        var singular = what is "Plains" or "Equipment" ? what : what.EndsWith('s') ? what[..^1] : what;
        Func<MatchState, CardInstanceId, bool>? kind = singular switch
        {
            "artifact" => (state, id) => MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact),
            "creature" => (state, id) => MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature),
            "enchantment" => (state, id) => MagicRules.HasCurrentType(state, id, MagicCardTypes.Enchantment),
            "land" => (state, id) => MagicRules.HasCurrentType(state, id, MagicCardTypes.Land),
            _ when BasicLandTypes.Contains(singular) || singular is "Sliver" or "Equipment" or "Clown" or "Goblin" or "Elf" or "Zombie"
                => (state, id) => MagicRules.HasCurrentSubtype(state, id, singular),
            _ => null,
        };
        return kind is null ? null : (state, player) => state.Battlefields.Count(card => card.Controller == player && kind(state, card.Id));
    }

    internal static IReadOnlyList<Reduction> Of(CardDefinition definition) =>
        !definition.OracleText.Contains("cost", StringComparison.OrdinalIgnoreCase)
        && !definition.OracleText.Contains("Affinity for ", StringComparison.Ordinal)
            ? [] : definition.OracleText.Split('$').Select(line => Read(definition.Name, line)).OfType<Reduction>().ToArray();

    internal static long For(MatchState state, CardDefinition spell, PlayerId player, CardInstance? card = null,
        IReadOnlyList<CardInstanceId>? targets = null, MagicRules? rules = null,
        IReadOnlyList<StackItemId>? stackTargets = null, IReadOnlyList<string>? choices = null) =>
        Of(spell).Sum(reduction => (long)reduction.Amount
            * (reduction.OfTurn is { } ofTurn ? rules is null || card is null ? 0 : ofTurn(rules, state, card) ? 1 : 0
                : reduction.OfChoices is { } ofChoices ? ofChoices(choices)
                : reduction.OfStackTargets is { } ofStackTargets ? stackTargets is null ? 0 : ofStackTargets(state, player, stackTargets)
                : reduction.OfTargets is { } ofTargets ? targets is null ? 0 : ofTargets(state, player, targets)
                : reduction.OfCard is { } ofCard ? card is null ? 0 : ofCard(state, card)
                : reduction.OfRules is { } ofRules ? rules is null ? 0 : ofRules(rules, state, player)
                : reduction.Count(state, player)));
}
