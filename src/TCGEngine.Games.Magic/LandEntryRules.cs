// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Literal self-only permanent entry metadata, not conditional or global replacement ordering.</summary>
internal static class LandEntryRules
{
    public static bool IsTappedClause(string name, IReadOnlyList<string> types, string text)
    {
        if (!MagicLossProtection.HasPermanentType(types)) return false;
        var clause = text.Trim();
        return clause.Equals(name + " enters the battlefield tapped.", StringComparison.OrdinalIgnoreCase)
            || clause.Equals(name + " enters the battlefield tapped", StringComparison.OrdinalIgnoreCase)
            || clause.Equals(name + " enters tapped.", StringComparison.OrdinalIgnoreCase)
            // The untap restriction of the same sentence is DoesNotUntapSentence's (MagicRules.UntapAll).
            || clause.Equals(name + " enters the battlefield tapped and doesn't untap during your untap step.", StringComparison.OrdinalIgnoreCase)
            || types.Contains("Land", StringComparer.OrdinalIgnoreCase)
                && (clause.Equals("This land enters tapped.", StringComparison.OrdinalIgnoreCase)
                    || clause.Equals("This land enters the battlefield tapped.", StringComparison.OrdinalIgnoreCase))
            || types.Contains("Artifact", StringComparer.OrdinalIgnoreCase)
                && (clause.Equals("This artifact enters tapped.", StringComparison.OrdinalIgnoreCase)
                    || clause.Equals("This artifact enters the battlefield tapped.", StringComparison.OrdinalIgnoreCase));
    }

    public static bool EntersTapped(CardDefinition definition) =>
        PlainTappedCreatureRecipe.HasAnonymousEntry(definition)
        || definition.OracleText.Split(new[] { '$', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Any(clause => IsTappedClause(definition.Name, definition.Types, clause));

    /// <summary>
    /// "~ enters [the battlefield] tapped unless you control a Plains" / "This land enters tapped unless you control a legendary
    /// creature" (CR 614.1c): the condition read by InterveningIfGate.ReadStateCondition, checked for the entering permanent
    /// under its prospective controller; null when the clause is not such a sentence.
    /// </summary>
    internal static Func<MatchState, CardInstance, bool>? TappedUnless(string name, IReadOnlyList<string> types, string text)
    {
        if (!MagicLossProtection.HasPermanentType(types)) return null;
        var clause = text.Trim();
        foreach (var subject in new[] { name, "This land", "This artifact", "This creature" })
            foreach (var verb in new[] { " enters the battlefield tapped unless ", " enters tapped unless " })
                if (clause.StartsWith(subject + verb, StringComparison.Ordinal) && clause.EndsWith('.')
                    && clause[(subject.Length + verb.Length)..^1] is var condition
                    && condition != "you have two or more opponents"
                    && InterveningIfGate.ReadStateCondition(condition, name) is { } holds)
                    return holds;
        return null;
    }

    public static Func<MatchState, CardInstance, bool>? TappedUnless(CardDefinition definition) =>
        definition.OracleText.Split(new[] { '$', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(clause => TappedUnless(definition.Name, definition.Types, clause)).FirstOrDefault(holds => holds is not null);

    private static readonly Regex TappedIfClause = new(
        @"\AIf you control (?<n>two|three|four|five|six|seven|eight|nine|ten|\d+) (?:or more )?(?<other>other )?lands, (?<who>.+?) enters the battlefield tapped\.\z",
        RegexOptions.CultureInvariant);

    /// <summary>
    /// "If you control two or more other lands, ~ enters the battlefield tapped." (the Adventures in the
    /// Forgotten Realms creature-land cycle): the inverse of <see cref="TappedUnless"/>, checked for the
    /// entering permanent under its prospective controller; null when the clause is not such a sentence.
    /// </summary>
    internal static Func<MatchState, CardInstance, bool>? TappedIf(string name, IReadOnlyList<string> types, string text)
    {
        if (!MagicLossProtection.HasPermanentType(types)) return null;
        var match = TappedIfClause.Match(text.Trim());
        if (!match.Success) return null;
        var who = match.Groups["who"].Value;
        var isLand = types.Contains(MagicCardTypes.Land, StringComparer.OrdinalIgnoreCase);
        if (!(who == name || isLand && who == "This land"
                || name.Contains(',') && who == name[..name.IndexOf(',')])) return null;
        var needed = match.Groups["n"].Value switch
        {
            "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6,
            "seven" => 7, "eight" => 8, "nine" => 9, "ten" => 10,
            var digits when int.TryParse(digits, out var n) => n,
            _ => 0,
        };
        if (needed < 1) return null;
        var other = match.Groups["other"].Success;
        return (state, entering) =>
        {
            var lands = 0;
            foreach (var card in state.Battlefields)
            {
                if (card.Controller != entering.Controller) continue;
                if (other && card.Id == entering.Id) continue;
                if (state.Cards.GetDefinition(card.Id).HasType(MagicCardTypes.Land)) lands++;
            }
            return lands >= needed;
        };
    }

    public static Func<MatchState, CardInstance, bool>? TappedIf(CardDefinition definition) =>
        definition.OracleText.Split(new[] { '$', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(clause => TappedIf(definition.Name, definition.Types, clause)).FirstOrDefault(holds => holds is not null);

    public static bool EntersTappedUnlessTwoOpponents(CardDefinition definition) =>
        definition.HasType(MagicCardTypes.Land)
        && definition.OracleText.Split(new[] { '$', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Any(clause => clause.Trim().Equals(definition.Name + " enters the battlefield tapped unless you have two or more opponents.", StringComparison.OrdinalIgnoreCase)
                || clause.Trim().Equals("This land enters tapped unless you have two or more opponents.", StringComparison.OrdinalIgnoreCase));
}

public sealed partial class MagicRules
{
    private bool IsDepletionLand(MatchState state, CardInstanceId id) =>
        state.Cards.TryGet(id) is { IsFaceDown: false }
        && DepletionLandRecipe.Accept(_pool, state.Cards.GetDefinition(id));

    private bool IsVividLand(MatchState state, CardInstanceId id) =>
        state.Cards.TryGet(id) is { IsFaceDown: false }
        && VividLandRecipe.Accept(_pool, state.Cards.GetDefinition(id));

    // An empty result still discards the prior object's counters (CR 122.2), before entry
    // observers run. Entry counters are on the new object, not added by a trigger.
    public IReadOnlyList<(string Type, int Amount)> BattlefieldEntryCounters(MatchState state, CardInstanceId id, ZoneId from)
    {
        var printed = WithThroneCounters(id, IsDepletionLand(state, id) ? [(DepletionLandRecipe.CounterType, 2)]
            : IsVividLand(state, id) ? [(VividLandRecipe.CounterType, 2)]
            : PrintedEntryCounters(state, id, from));
        // Benalish Knight-Counselor's boon: a creature cast that spent it enters with the counter too.
        if (state.Cards.TryGet(id) is { IsFaceDown: false } booned && booned.Tags.Remove(EnlistBoon.SpentTag))
            printed = [.. printed, (MagicCounters.PlusOnePlusOne, 1)];
        var group = GroupEntryCounters(state, id);
        return group.Count == 0 ? printed : [.. printed, .. group];
    }

    // "(Legendary )creatures you control enter the battlefield with an additional +1/+1 counter on them."
    // (Bard Class): every face-up permanent the entering card's controller controls that prints the
    // sentence adds its counters, including the entering card's own printed sentence.
    private IReadOnlyList<(string Type, int Amount)> GroupEntryCounters(MatchState state, CardInstanceId id)
    {
        if (state.Cards.TryGet(id) is not { IsFaceDown: false } entering) return [];
        var definition = state.Cards.GetDefinition(id);
        if (!definition.HasType(MagicCardTypes.Creature)) return [];
        var result = new List<(string Type, int Amount)>();
        var seen = new HashSet<CardInstanceId>();
        foreach (var source in state.Battlefields.Where(card => card.Controller == entering.Controller && !card.IsFaceDown)
                     .Concat(new[] { entering }))
        {
            if (!seen.Add(source.Id)) continue;
            var text = state.Cards.GetDefinition(source.Id).OracleText;
            foreach (var line in text.Split('$'))
            {
                if (PrintedEntryCounterSentence.ReadGroupEntry(line) is not { } group) continue;
                if (group.Legendary && !definition.HasType("Legendary")) continue;
                if (group.Other && source.Id == entering.Id) continue;
                if (group.CardType == MagicCardTypes.Creature && !definition.HasType(MagicCardTypes.Creature)) continue;
                if (group.NonHuman && CountSubtypePermanents.HasSubtype(definition, "Human")) continue;
                if (group.Subtypes.Count > 0 && !group.Subtypes.Any(subtype => CountSubtypePermanents.HasSubtype(definition, subtype))) continue;
                if (ClassEnchantment.Of(text) is not null
                    && source.CounterTotal(LevelUp.Counter) < ClassEnchantment.RequiredCounters(state.Cards.GetDefinition(source.Id), line))
                    continue;
                result.Add((group.Kind, group.Amount));
            }
        }
        // Dearly Departed: "As long as ~ is in your graveyard, each Human creature you
        // control enters the battlefield with an additional +1/+1 counter on it." The
        // source is a card in the entering controller's graveyard, not a permanent.
        foreach (var source in state.Zone(ZoneId.Of(ZoneKind.Graveyard, entering.Controller)).Order
                     .Select(state.Cards.Get).Where(card => !card.IsFaceDown && !card.IsToken))
        {
            var graveDefinition = state.Cards.GetDefinition(source.Id);
            foreach (var line in graveDefinition.OracleText.Split('$'))
            {
                if (PrintedEntryCounterSentence.ReadGraveyardGroupEntry(line, graveDefinition.Name) is not { } graveGroup) continue;
                if (!CountSubtypePermanents.HasSubtype(definition, graveGroup.Subtype)) continue;
                result.Add((graveGroup.Type, graveGroup.Amount));
            }
        }
        return result;
    }

    private IReadOnlyList<(string Type, int Amount)> PrintedEntryCounters(MatchState state, CardInstanceId id, ZoneId from)
    {
        if (state.Cards.TryGet(id) is not { IsFaceDown: false } card) return [];
        var definition = state.Cards.GetDefinition(id);
        // CR 714.3a: a Saga enters with a lore counter.
        if (Saga.IsSaga(definition) && Saga.FinalChapter(definition) > 0) return [(Saga.Lore, 1)];
        // Read the prospective controller's turn history before the permanent enters.
        if (_raidAttackers.Contains(card.Controller) && RaidEntryRecipe.EntersWithCounter(_pool, definition))
            return [(MagicCounters.PlusOnePlusOne, 1)];
        if (DeathCounterDrawRecipe.EntersWithOil(_pool, definition)) return [(MagicCounters.Oil, 1)];
        if (BloodthirstOf(definition) is { } bloodthirst)
            return AnOpponentWasDealtDamageThisTurn(state, card.Controller) ? [(MagicCounters.PlusOnePlusOne, bloodthirst)] : [];
        if (CastSpentEntryCounters.Counters(card, definition, from) is { Count: > 0 } castSpent) return castSpent;
        if (PrintedEntryCounterSentence.DeathCountEntryOf(definition) is { } deathCount)
        {
            var deaths = state.Player(card.Controller).Resources[InterveningIfGate.CreatureDeathCountKey];
            return deaths > 0 ? [(deathCount.Type, deathCount.Per * deaths)] : [];
        }
        if (PrintedEntryCounterSentence.GraveyardCountEntryOf(definition) is { } graveyardCount) return PrintedEntryCounterSentence.GraveyardCountCounters(state, card, graveyardCount);
        if (PrintedEntryCounterSentence.Of(definition) is { Count: > 0 } printed) return printed;
        // "If ~ was kicked, it enters the battlefield with N +1/+1 counters on it." (the spell's kicked tag, CR 702.33d)
        if (card.Tags.Contains(Kicker.Tag) && Kicker.EntryCountersOf(definition) is > 0 and var kicked)
            return [(MagicCounters.PlusOnePlusOne, kicked)];
        // "~ escapes with two +1/+1 counters on it." (CR 702.138c)
        if (card.Tags.Contains(Escape.Tag) && Escape.EntryCountersOf(definition) is > 0 and var escaped)
            return [(MagicCounters.PlusOnePlusOne, escaped)];
        // "~ enters the battlefield with a +1/+1 (charge) counter on it for each time it was kicked." (Multikicker)
        if (Multikicker.TimesOf(card) is > 0 and var multikicked && Multikicker.EntryCounterKindOf(definition) is { } multikickKind)
            return [(multikickKind, multikicked)];
        if (!MiningAndChargeLandRecipe.Knows(definition.Name) || !MiningAndChargeLandRecipe.Accept(_pool, definition)) return [];
        return definition.Name == MiningAndChargeLandRecipe.Mine
            ? [(MiningAndChargeLandRecipe.MiningCounter, 3)] : [(VividLandRecipe.CounterType, 1)];
    }

    public bool ShouldEnterTapped(MatchState state, CardInstanceId id, ZoneId from, ZoneId to) =>
        from.Kind != ZoneKind.Battlefield && to.Kind == ZoneKind.Battlefield
        && state.Cards.TryGet(id) is { IsFaceDown: false } card
        && (EntryLibrarySearchRequest.EntersTapped(state, id, from, to)
            || SchemeEntersTapped(id)
            || IsDepletionLand(state, id)
            || IsVividLand(state, id)
            || LandEntryRules.EntersTapped(state.Cards.GetDefinition(card.Id))
            || LandCountDualRecipe.EntersTapped(state, card)
            || BattleLandRecipe.EntersTapped(state, card)
            || TurbulentLandRecipe.EntersTapped(this, state, card)
            || PlaneswalkerDualLandRecipe.EntersTapped(state, card)
            || PaidLootLandRecipe.EntersTapped(state, card)
            || CreatureCounterLandRecipe.EntersTapped(state, card)
            || EntryTokenLandRecipe.EntersTapped(state, card, state.Cards.GetDefinition(card.Id))
            || IdyllicGrangeRecipe.EntersTapped(state, card, state.Cards.GetDefinition(card.Id))
            || UntappedGraveyardTopLandRecipe.EntersTapped(state, card, state.Cards.GetDefinition(card.Id))
            || DuskmournLifeLandRecipe.EntersTapped(state, card)
            || CheckLandRecipe.EntersTapped(state, card)
            || LandEntryRules.TappedUnless(state.Cards.GetDefinition(card.Id)) is { } unless && !unless(state, card)
            || LandEntryRules.TappedIf(state.Cards.GetDefinition(card.Id)) is { } tappedIf && tappedIf(state, card)
            || Hideaway.EntersTapped(state.Cards.GetDefinition(card.Id)) && state.Cards.GetDefinition(card.Id).HasType(MagicCardTypes.Land)
            || LandEntryRules.EntersTappedUnlessTwoOpponents(state.Cards.GetDefinition(card.Id))
                && OpponentsOf(state, card.Controller).Count < 2
            // "Creatures your opponents control enter tapped." on an opponent's permanent.
            || OpponentEntryTapped.Applies(state, card));
}
