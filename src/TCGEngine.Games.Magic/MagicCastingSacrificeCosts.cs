// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Selected permanent sacrifice is casting payment, not targeting or a resolving effect.</summary>
internal static class MagicCastingSacrificeCosts
{
    internal static bool Knows(CardDefinition definition) => AdditionalSacrificeDrawRecipe.Knows(definition.Name)
        || SacrificeManaValueDrawRecipe.Knows(definition.Name) || AdditionalSacrificeDamageRecipe.Knows(definition.Name)
        || CastingSacrificeCost.Read(definition) is not null;
    internal static bool Supports(CardDefinition definition, ActivatedAbility ability) => AdditionalSacrificeDrawRecipe.Supports(definition, ability)
        || SacrificeManaValueDrawRecipe.Supports(definition, ability) || AdditionalSacrificeDamageRecipe.Supports(definition, ability)
        || CastingSacrificeCost.Supports(definition, ability);
    internal static bool AcceptsTypes(CardDefinition definition, IReadOnlyList<string> types) =>
        AdditionalSacrificeDrawRecipe.AcceptsSacrificeTypes(definition.Name, types)
        || SacrificeManaValueDrawRecipe.AcceptsSacrificeTypes(definition.Name, types) || AdditionalSacrificeDamageRecipe.AcceptsSacrificeTypes(definition.Name, types)
        || CastingSacrificeCost.Read(definition) is { } read && read.Requirement.Accepts(types);
    internal static bool IsVictim(MatchState state, PlayerId payer, CardInstanceId id, CardDefinition spell) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
        && card.Controller == payer && AcceptsTypes(spell, MagicRules.CurrentTypeSymbols(state, id));
    internal static string? Error(MatchState state, PlayerId payer, CardInstanceId source, ICardAbility? ability, IReadOnlyList<CardInstanceId>? chosen)
    {
        if (chosen is null) return "Casting cost selections cannot be null.";
        if (ability is not ActivatedAbility spell || !Supports(state.Cards.GetDefinition(source), spell)
            || spell.Costs is not [MagicManaCost, SacrificeCost { Count: 1 or 2 } sacrifice]) return "This complete sacrifice casting cost is not supported.";
        if (chosen.Count != sacrifice.Count || chosen.Contains(source) || chosen.Distinct().Count() != chosen.Count)
            return "Choose the exact required number of distinct permanents to sacrifice as a casting cost.";
        var definition = state.Cards.GetDefinition(source);
        var name = definition.Name;
        if (!chosen.All(id => IsVictim(state, payer, id, definition)))
            return "Every sacrificed cost object must have a permitted current type and be under your control on the battlefield.";
        return SacrificeManaValueDrawRecipe.Knows(name) && chosen.Any(id => MagicPermanentManaValue.Of(state, state.Cards.Get(id)) is < 0 or > int.MaxValue)
            ? "The selected sacrifice mana value is outside the supported numeric range." : null;
    }
    internal static IEnumerable<PlayCardAction> Choices(MatchState state, ICardAbility? ability, PlayCardAction action)
    {
        if (ability is not ActivatedAbility spell || !Supports(state.Cards.GetDefinition(action.Card), spell)
            || spell.Costs is not [MagicManaCost, SacrificeCost { Count: 1 or 2 } sacrifice]) yield break;
        var spellDefinition = state.Cards.GetDefinition(action.Card);
        var cards = state.Battlefields.Where(card => card.Id != action.Card && IsVictim(state, action.Player, card.Id, spellDefinition)).Select(card => card.Id).ToArray();
        for (var first = 0; first < cards.Length; first++)
            if (sacrifice.Count == 1) yield return action with { ChosenCostCards = [cards[first]] };
            else for (var second = first + 1; second < cards.Length; second++) yield return action with { ChosenCostCards = [cards[first], cards[second]] };
    }
}

public sealed partial class MagicRules
{
    private static IReadOnlyList<CardInstanceId> CastingSacrifices(UnpaidSpellCost spell) => spell.SacrificeCard is not { } first ? []
        : spell.SecondSacrificeCard is { } second ? [first, second] : [first];
    private string? SpellCastingCardCostError(MatchState state, UnpaidSpellCost spell)
    {
        // Convoke, improvise and delve were announced with the cast and reduced the price asked: the announced cards must still
        // pay it (untapped, still in the graveyard) when the price is paid.
        if (state.Stack.FirstOrDefault(entry => entry.Id == spell.Entry) is { } announced
            && Convoke.StaleError(state, spell.Payer, spell.Card, announced.Resolution.ChosenModes) is { } stale)
            return stale;
        var source = state.Cards.TryGet(spell.Card);
        if (spell.SacrificeCard is null && spell.SecondSacrificeCard is null && (source is null || !MagicCastingSacrificeCosts.Knows(state.Cards.GetDefinition(spell.Card))))
            return SpellDiscardPaymentError(state, spell);
        if (spell.SacrificeUnavailable) return "A selected sacrifice cost object left the battlefield; cancel this cast and choose again.";
        return source is null ? "The sacrifice casting cost lost its source spell."
            : MagicCastingSacrificeCosts.Error(state, spell.Payer, spell.Card, _pool.SpellEntryOf(source.DefinitionId), CastingSacrifices(spell));
    }
    private void PayCastingCardCosts(MatchState state, CardInstanceId source, CardDefinition definition, IReadOnlyList<CardInstanceId> cards, IEffectRuntime runtime)
    {
        // Exile casts: the selected graveyard card is exiled as the additional cost.
        if (state.Stack.LastOrDefault(entry => entry.SourceCard == source) is { } exileEntry
            && ExileCastCost.IsChosen(exileEntry.Resolution.ChosenModes))
        {
            foreach (var id in cards)
                if (state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard } exiled)
                {
                    ExileCastCost.Capture(state, exileEntry.Resolution, exiled);
                    runtime.MoveCard(id, ZoneId.Of(ZoneKind.Exile, exiled.Owner));
                }
            return;
        }
        // Gift casts: the selected hand card enters face down as a 2/2 creature; the spell is tagged promised.
        if (state.Stack.LastOrDefault(entry => entry.SourceCard == source) is { } giftEntry
            && GiftCost.IsChosen(giftEntry.Resolution.ChosenModes))
        {
            foreach (var id in cards)
                if (state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Hand } gifted)
                {
                    gifted.IsFaceDown = true;
                    runtime.MoveCard(id, ZoneId.Battlefield);
                }
            state.Cards.Get(source).Tags.Add(GiftCost.Tag);
            return;
        }
        // Pitch casts: the selected hand card is exiled as the cost.
        if (state.Stack.LastOrDefault(entry => entry.SourceCard == source) is { } pitchEntry
            && PitchCast.IsChosen(pitchEntry.Resolution.ChosenModes))
        {
            foreach (var id in cards)
                if (state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Hand } pitched)
                    runtime.MoveCard(id, ZoneId.Of(ZoneKind.Exile, pitched.Owner));
            return;
        }
        // Flare casts: the selected creature is sacrificed as the cost.
        if (state.Stack.LastOrDefault(entry => entry.SourceCard == source) is { } flareEntry
            && Flare.IsChosen(flareEntry.Resolution.ChosenModes))
        {
            Sacrifices.Together(runtime, cards.Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }).ToArray());
            return;
        }
        // Dread Return: a flashback cast's selected creatures are sacrificed as its cost.
        if (Flashback.SacrificeCountOf(definition) is { } sacrificeCount and > 0 && cards.Count == sacrificeCount
            && Flashback.GrantedCost(state, state.Cards.Get(source), definition, _pool) is null)
        {
            var victims = cards.Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }).ToArray();
            if (victims.Length > 0) Sacrifices.Together(runtime, victims);
            return;
        }
        // Escape: the selected cards are the other graveyard cards it exiles, not a discard or sacrifice.
        if (PayEscapeExile(state, source, cards, runtime)) return;
        // Jump-start: the selected card is its discard.
        if (PayJumpStartDiscard(state, source, cards, runtime)) return;
        // Casualty: the selected creature is sacrificed and the spell is marked for its copy.
        if (PayCasualtySacrifice(state, source, cards, runtime)) return;
        if (PayConspireTap(state, source, cards, runtime)) return;
        if (PayTeamworkTap(state, source, cards, runtime)) return;
        // Discard-or-pay: the discard shape discards the chosen hand card as the additional cost.
        if (state.Stack.LastOrDefault(entry => entry.SourceCard == source) is { } discardOrPayEntry
            && DiscardOrPay.IsDiscardChosen(discardOrPayEntry.Resolution.ChosenModes))
        {
            MagicCastingDiscardCosts.Pay(state, cards, runtime);
            return;
        }
        // Sacrifice additional cost: the chosen permanents are sacrificed (or the discard shape's card discarded).
        if (state.Stack.LastOrDefault(entry => entry.SourceCard == source) is { } castSacrificeEntry
            && CastSacrifice.IsSacrificeChosen(castSacrificeEntry.Resolution.ChosenModes))
        {
            Sacrifices.Together(runtime, cards.Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }).ToArray());
            return;
        }
        if (state.Stack.LastOrDefault(entry => entry.SourceCard == source) is { } castSacrificeDiscardEntry
            && CastSacrifice.IsDiscardChosen(castSacrificeDiscardEntry.Resolution.ChosenModes))
        {
            MagicCastingDiscardCosts.Pay(state, cards, runtime);
            return;
        }
        // Return additional cost: the chosen permanents return to their owner's hand.
        if (state.Stack.LastOrDefault(entry => entry.SourceCard == source) is { } castReturnEntry
            && CastReturn.IsChosen(castReturnEntry.Resolution.ChosenModes))
        {
            foreach (var id in cards)
                if (state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } returned)
                    runtime.MoveCard(id, ZoneId.Of(ZoneKind.Hand, returned.Owner));
            return;
        }
        // Tap additional cost: the chosen artifact is tapped.
        if (state.Stack.LastOrDefault(entry => entry.SourceCard == source) is { } castTapEntry
            && CastTapOrPay.IsTapChosen(castTapEntry.Resolution.ChosenModes))
        {
            foreach (var id in cards)
                if (state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } tapped)
                    runtime.Tap(id);
            return;
        }
        // Blight additional cost: the chosen permanent receives the printed -1/-1 counters.
        if (state.Stack.LastOrDefault(entry => entry.SourceCard == source) is { } castBlightEntry
            && CastTapOrPay.IsBlightChosen(castBlightEntry.Resolution.ChosenModes)
            && CastTapOrPay.Of(definition) is { } blightInfo)
        {
            foreach (var id in cards)
                if (state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield })
                    for (var i = 0; i < blightInfo.Counters; i++)
                        runtime.AddCounter(id, MagicCounters.MinusOneMinusOne, 1);
            return;
        }
        // Reveal additional cost: the chosen card is revealed (and stays in hand); its mana value is captured.
        if (state.Stack.LastOrDefault(entry => entry.SourceCard == source) is { } revealEntry
            && RevealCastCost.IsChosen(revealEntry.Resolution.ChosenModes))
        {
            foreach (var id in cards)
                if (state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Hand } revealed)
                {
                    RevealCastCost.Capture(state, revealEntry.Resolution, revealed);
                    runtime.Log($"Revealing {state.Cards.GetDefinition(id).Name} as an additional cost.");
                }
            return;
        }
        // Vicious Offering's kicker: the chosen creature is sacrificed.
        if (state.Stack.LastOrDefault(entry => entry.SourceCard == source) is { } viciousEntry
            && Kicker.IsKicked(viciousEntry.Resolution.ChosenModes) && ViciousOffering.Of(definition))
        {
            Sacrifices.Together(runtime, cards.Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }).ToArray());
            return;
        }
        if (PaySneakReturn(state, source, cards, runtime)) return;
        if (PayEmergeSacrifice(state, source, cards, runtime)) return;
        if (PayBargainSacrifice(state, source, cards, runtime)) return;
        if (!MagicCastingSacrificeCosts.Knows(definition))
        {
            // CR 404.3: one discard cost can put both cards in the same owner's graveyard.
            // Record actual arrivals now; the normal decision gate asks before priority resumes.
            var arrivals = cards.Count > 1 ? cards.Select(id => (id, state.Cards.Get(id).Owner)).ToArray() : [];
            MagicCastingDiscardCosts.Pay(state, cards, runtime);
            if (arrivals.Length > 0)
                RecordGraveyardArrivals(state, arrivals);
            return;
        }
        // "Draw cards equal to the sacrificed creature's power" (CR 608.2h): the generic casting sacrifice keeps the victim's
        // last known values under the spell's resolution, as an activated ability's sacrifice cost does (SacrificedValue).
        if (cards.Count == 1 && CastingSacrificeCost.Read(definition) is not null && _pool.SpellEntryOf(definition.Id) is { } program
            && SacrificedValue.Uses(program))
        {
            var spell = state.Stack.Single(item => item.SourceCard == source && item.Kind == StackItemKind.Spell);
            SacrificedValue.Capture(state, spell.Resolution, state.Cards.Get(cards[0]));
        }
        using var eggBatch = cards.Count > 1 ? BeginEggLandBatch(state) : null;
        using var soulNetBatch = cards.Count > 1 ? BeginSoulNetBatch(state) : null;
        CaptureCastingSacrificeValue(state, source, definition, cards);
        foreach (var id in cards)
        {
            var card = state.Cards.Get(id); var controller = card.Controller; var concealed = card.IsFaceDown;
            Sacrifices.One(runtime, id);
            if (!concealed)
                _waitingTriggers.AddRange(_triggers.CollectSelfDeath(state, runtime, id, controller, "A permanent was sacrificed as a casting cost."));
            runtime.Log("A permanent was sacrificed as an additional casting cost.");
        }
    }
    private void InvalidateCastingSacrificeCosts(CardInstanceId card, ZoneId from, ZoneId to)
    {
        if (from.Kind != ZoneKind.Battlefield || to.Kind == ZoneKind.Battlefield || _unpaidSpells.Count == 0) return;
        foreach (var (question, spell) in _unpaidSpells.ToArray())
            if (spell.SacrificeCard == card || spell.SecondSacrificeCard == card) _unpaidSpells[question] = spell with { SacrificeUnavailable = true };
    }
}
