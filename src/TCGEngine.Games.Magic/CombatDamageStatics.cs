// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Board-wide combat-damage statics: "Each creature [you control] assigns combat damage equal to its toughness rather than its power."
/// (Doran, Assault Formation, Bedrock Tortoise) and "Creatures you control can attack as though they didn't have defender."
/// (High Alert, Felothar). Both are read from face-up permanents on the battlefield when combat damage or an attack declaration
/// asks; the predicates live in MagicRules.CombatDamagePower and DefenderPreventsAttacking.
/// </summary>
internal static partial class CombatDamageStatics
{
    internal sealed record Rule(bool UsesToughness, bool AttackIgnoresDefender, bool ControlledOnly,
        bool RequiresToughnessGreater, bool RequiresDefender, bool YourTurnOnly, bool SelfOnly,
        Func<MatchState, CardInstance, bool>? Condition = null, bool AttachedHostOnly = false);

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Rule[]> Cache = new(StringComparer.Ordinal);

    [GeneratedRegex(@"\A(?:(?:As long as it's|During) your turn, )?each creature(?: you control)?(?: with (?:defender|toughness greater than its power))? assigns combat damage equal to its toughness rather than its power( and can attack as though it didn't have defender)?\.\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ToughnessRule();

    private static readonly string[] AttackHeads =
    [
        "Creatures you control can attack as though they didn't have defender.",
        "Each creature you control with defender can attack as though it didn't have defender.",
    ];

    internal static Rule[] RulesOf(CardDefinition definition) =>
        Cache.GetOrAdd(definition.Name + "\u0001" + definition.OracleText, _ => definition.OracleText.Split('$')
            .Select(line => ReadLine(line.Trim(), definition.Name)).OfType<Rule>().ToArray());

    internal static bool Has(CardDefinition definition) =>
        MagicCardTypes.IsPermanent(definition.Types) && RulesOf(definition).Length > 0;

    internal static bool IsLine(string line, string name) => ReadLine(line.Trim(), name) is not null;

    [GeneratedRegex(@"\AAs long as (?<cond>.+?), (?<who>.+?) can attack as though it didn't have defender\.\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AttackConditionalLeading();

    [GeneratedRegex(@"\A(?<who>.+?) can attack as though it didn't have defender as long as (?<cond>.+)\.\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AttackConditionalTrailing();

    [GeneratedRegex(@"\A(?<who>.+?)'s power is (?<n>\d+) or greater\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SelfPowerAtLeast();

    [GeneratedRegex(@"\A(?<who>.+?) has (?<n>\w+) or more (?<kind>\+1/\+1|[a-z]+) counters? on it\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SelfCountersAtLeast();

    private static Rule? ReadLine(string line, string name)
    {
        // Belligerent Brontodon prints "combats damage"; it is the same static with a typographical slip.
        line = AbilityWords.Strip(line.Trim());
        var text = line.Replace("assigns combats damage", "assigns combat damage", StringComparison.OrdinalIgnoreCase);
        if (ToughnessRule().Match(text) is { Success: true } match)
        {
            var controlled = text.Contains("creature you control", StringComparison.OrdinalIgnoreCase);
            return new Rule(UsesToughness: true, AttackIgnoresDefender: match.Groups[1].Success, ControlledOnly: controlled,
                RequiresToughnessGreater: text.Contains("toughness greater than its power", StringComparison.OrdinalIgnoreCase),
                RequiresDefender: text.Contains("with defender", StringComparison.OrdinalIgnoreCase),
                YourTurnOnly: text.Contains("your turn,", StringComparison.OrdinalIgnoreCase), SelfOnly: false);
        }
        // "~ assigns combat damage equal to its toughness rather than its power." (Streetwise Negotiator).
        if (text.EndsWith("assigns combat damage equal to its toughness rather than its power.", StringComparison.OrdinalIgnoreCase))
        {
            var who = text[..^" assigns combat damage equal to its toughness rather than its power.".Length].Trim();
            if (IsSelf(who, name)) return new Rule(true, false, false, false, false, false, true);
        }
        if (AttackHeads.Contains(text, StringComparer.OrdinalIgnoreCase))
            return new Rule(false, true, ControlledOnly: true, RequiresDefender: text.StartsWith("Each creature", StringComparison.OrdinalIgnoreCase),
                RequiresToughnessGreater: false, YourTurnOnly: false, SelfOnly: false);
        if (text.EndsWith(" can attack as though it didn't have defender.", StringComparison.OrdinalIgnoreCase))
        {
            var who = text[..^" can attack as though it didn't have defender.".Length].Trim();
            if (IsSelf(who, name)) return new Rule(false, true, false, false, false, false, true);
        }
        if (AttackConditionalLeading().Match(text) is { Success: true } leading
            && (IsSelf(leading.Groups["who"].Value.Trim(), name) || leading.Groups["who"].Value.Trim().Equals("it", StringComparison.OrdinalIgnoreCase))
            && ReadAttackCondition(leading.Groups["cond"].Value, name) is { } leadingCondition)
            return new Rule(false, true, false, false, false, false, true, leadingCondition);
        if (AttackConditionalTrailing().Match(text) is { Success: true } trailing
            && IsSelf(trailing.Groups["who"].Value.Trim(), name)
            && ReadAttackCondition(trailing.Groups["cond"].Value, name) is { } trailingCondition)
            return new Rule(false, true, false, false, false, false, true, trailingCondition);
        if (text.StartsWith("During your turn, ", StringComparison.OrdinalIgnoreCase)
            && text["During your turn, ".Length..] is var during
            && during.EndsWith(" can attack as though it didn't have defender.", StringComparison.OrdinalIgnoreCase)
            && IsSelf(during[..^" can attack as though it didn't have defender.".Length].Trim(), name))
            return new Rule(false, true, false, false, false, true, true);
        // Warmonger's Chariot: "As long as equipped creature has defender, it can attack as though it didn't have defender."
        if (text.Equals("As long as equipped creature has defender, it can attack as though it didn't have defender.", StringComparison.OrdinalIgnoreCase))
            return new Rule(false, true, false, false, true, false, false, null, AttachedHostOnly: true);
        return null;
    }

    private static Func<MatchState, CardInstance, bool>? ReadAttackCondition(string condition, string name)
    {
        condition = condition.Trim();
        if (StaticCreatureGrants.ReadCondition(condition, name) is { } known) return known;
        if (InterveningIfGate.ReadStateCondition(condition, name) is { } stateCondition) return stateCondition;
        var self = condition.StartsWith(name + " ", StringComparison.Ordinal) ? "~" + condition[name.Length..]
            : condition.StartsWith("this creature ", StringComparison.Ordinal) ? "~" + condition["this creature".Length..]
            : condition;
        if (self is "~ is enchanted or equipped")
            return (state, source) => state.Battlefields.Any(permanent => permanent.AttachedTo == source.Id
                && (MagicRules.HasCurrentType(state, permanent.Id, "Aura") || MagicRules.HasCurrentType(state, permanent.Id, "Equipment")));
        if (self == "~ has a counter on it")
            return (_, source) => source.Counters.Any(counter => counter.Amount > 0);
        if (self == "~ has a +1/+1 counter on it")
            return (_, source) => source.CounterTotal(MagicCounters.PlusOnePlusOne) > 0;
        if (condition == "you've cast an instant or sorcery spell this turn")
            return (state, source) => SpellCastCounts.InstantOrSorceryOfPlayer(state, source.Controller, state.TurnNumber) > 0;
        if (SelfPowerAtLeast().Match(condition) is { Success: true } power && IsSelf(power.Groups["who"].Value.Trim(), name)
            && int.TryParse(power.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var floor))
            return (state, source) => MagicRules.PowerOf(state, source) >= floor;
        if (SelfCountersAtLeast().Match(condition) is { Success: true } counters && IsSelf(counters.Groups["who"].Value.Trim(), name))
        {
            int? amount = counters.Groups["n"].Value switch
            {
                "a" or "an" or "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "seven" => 7,
                "eight" => 8, "nine" => 9, "ten" => 10, var digits when int.TryParse(digits, out var parsed) => parsed, _ => null,
            };
            if (amount is { } count)
            {
                var kind = counters.Groups["kind"].Value;
                return (_, source) => source.CounterTotal(kind) >= count;
            }
        }
        if (condition is "there are two or more counters among creatures you control")
            return (state, source) => state.Battlefields.Where(card => card.Controller == source.Controller
                && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)).Sum(card => card.Counters.Sum(counter => counter.Amount)) >= 2;
        if (condition is "there is a Lesson card in your graveyard")
            return (state, source) => state.Zone(ZoneId.Of(ZoneKind.Graveyard, source.Controller)).Order
                .Any(id => state.Cards.GetDefinition(id).Types.Contains("Lesson", StringComparer.OrdinalIgnoreCase));
        return null;
    }

    private static bool IsSelf(string who, string name) =>
        who.Equals(name, StringComparison.OrdinalIgnoreCase) || who.Equals("this creature", StringComparison.OrdinalIgnoreCase)
        || name.Contains(',') && who.Equals(name[..name.IndexOf(',')], StringComparison.OrdinalIgnoreCase);

    private static bool Applies(Rule rule, MatchState state, CardInstance source, CardInstance creature, bool attack)
    {
        if (attack ? !rule.AttackIgnoresDefender : !rule.UsesToughness) return false;
        if (rule.SelfOnly && source.Id != creature.Id) return false;
        if (rule.AttachedHostOnly && source.AttachedTo != creature.Id) return false;
        if (rule.Condition is { } condition && !condition(state, source)) return false;
        if (rule.ControlledOnly && source.Controller != creature.Controller) return false;
        if (rule.YourTurnOnly && state.ActivePlayer != source.Controller) return false;
        if (rule.RequiresDefender && !MagicRules.HasBlockingKeyword(state, creature, MagicKeywords.Defender)) return false;
        if (rule.RequiresToughnessGreater && MagicRules.ToughnessOf(state, creature) <= MagicRules.PowerOf(state, creature)) return false;
        return true;
    }

    internal static bool UsesToughness(MatchState state, CardInstance creature)
    {
        if (creature.IsFaceDown || creature.Zone.Kind != ZoneKind.Battlefield) return false;
        foreach (var source in state.Battlefields)
        {
            if (source.IsFaceDown) continue;
            foreach (var rule in RulesOf(state.Cards.GetDefinition(source.Id)))
                if (rule.UsesToughness && Applies(rule, state, source, creature, attack: false)) return true;
        }
        return false;
    }

    internal static bool CanAttackIgnoringDefender(MatchState state, CardInstance creature)
    {
        if (creature.IsFaceDown || creature.Zone.Kind != ZoneKind.Battlefield) return false;
        if (AttackIgnoringDefenderPermission.Active(creature)) return true;
        foreach (var source in state.Battlefields)
        {
            if (source.IsFaceDown) continue;
            foreach (var rule in RulesOf(state.Cards.GetDefinition(source.Id)))
                if (rule.AttackIgnoresDefender && Applies(rule, state, source, creature, attack: true)) return true;
        }
        return false;
    }
}
