// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.ObjectModel;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private static readonly string[] FundingManaTypes = Enum.GetValues<MagicColors>().Select(color => color.ResourceKey()).ToArray();

    public IReadOnlyList<PlayerId>? GetOpponentsForView(MatchState state, PlayerId viewer)
    {
        if (!state.TryGetPlayer(viewer, out _)) return null;
        // Team membership must be complete and unambiguous. Never turn malformed team seating
        // into a free-for-all or accidentally classify an ally as an opponent.
        if (Seating == Seating.Teams || Teams.Count != 0)
        {
            var members = Teams.SelectMany(team => team).ToArray();
            if (members.Length != state.Players.Count || members.Distinct().Count() != members.Length
                || state.Players.Any(player => !members.Contains(player.Id))) return null;
        }
        return OpponentsOf(state, viewer);
    }

    public bool? GetTapCostAvailabilityForView(MatchState state, CardInstance card, PlayerId viewer)
    {
        if (card.Zone.Kind != ZoneKind.Battlefield || card.Controller != viewer || card.IsFaceDown
            || !state.TryGetPlayer(viewer, out var player) || player.HasLost) return null;
        return !card.IsTapped && (!HasCurrentType(state, card.Id, MagicCardTypes.Creature)
            || !card.HasSummoningSickness || HasHaste(state, card));
    }

    public ResourceFundingCost? GetResourceCostForView(MatchState state, CardInstance card, PlayerId viewer)
    {
        if (card.Owner != viewer || !state.TryGetPlayer(viewer, out var player) || player.HasLost
            || card.IsFaceDown || (card.Zone != ZoneId.Of(ZoneKind.Hand, viewer) && !CanCastCommanderFromCommandZone(card, viewer)))
            return null;
        var definition = state.Cards.GetDefinition(card.Id);
        // The existing funding carrier describes one cost, not alternative face-bound casts.
        // Do not publish the combined non-stack characteristics as a price for casting both faces.
        // Manual mana actions and the exact, payable face offers remain available.
        if (definition.Name.Contains(" // ", StringComparison.Ordinal)) return null;
        if (IsLand(definition) || SpellCostFor(state, card, definition, viewer, null, out var cost) is not null) return null;
        return DescribeFundingCost(cost);
    }

    private static ResourceFundingCost DescribeFundingCost(MagicMana.ManaCost cost)
    {
        var specific = cost.Colors.GroupBy(color => color.ResourceKey()).ToDictionary(group => group.Key, group => group.Count());
        return new(cost.Value, new ReadOnlyDictionary<string, int>(specific), Array.AsReadOnly(FundingManaTypes));
    }

    /// <summary>
    /// Prices the activations of a permanent the viewer controls in play.
    /// </summary>
    /// <remarks>
    /// A card's casting cost is the only funding datum a hand can offer, so an equipment's equip
    /// price was unreachable from anywhere the planner reads. The engine refuses to offer an
    /// activation the seat cannot pay, and a planner that cannot see the price can never save
    /// toward it - which is why a bot with an equipment in play never attached anything. Only the
    /// controller is told, and only about a permanent they already see face up.
    /// </remarks>
    public IReadOnlyList<ActivationFundingCost>? GetActivationCostsForView(MatchState state, CardInstance card,
        PlayerId viewer)
    {
        if (card.Controller != viewer || !state.TryGetPlayer(viewer, out var player) || player.HasLost
            || card.IsFaceDown || card.Zone.Kind != ZoneKind.Battlefield || card.AttachedTo is not null)
            return null;
        List<ActivationFundingCost>? priced = null;
        foreach (var ability in GetCurrentActivatedAbilities(state, card))
        {
            if (ability.IsManaAbility) continue;
            // Only a pure mana price is fundable. An ability that additionally taps, sacrifices or
            // discards would be paid for with resources this plan never accounted for.
            if (ability.Costs is not [MagicManaCost mana]) continue;
            var specific = mana.Cost.Colors
                .GroupBy(color => color.ResourceKey()).ToDictionary(group => group.Key, group => group.Count());
            priced ??= [];
            priced.Add(new(ability.Id, new(mana.Cost.Value,
                new ReadOnlyDictionary<string, int>(specific), Array.AsReadOnly(FundingManaTypes))));
        }
        return priced;
    }

    private IReadOnlyDictionary<string, int>? FixedResourceGain(MatchState state, ActivatedAbility ability, ActivateAbilityAction action)
    {
        // Plans cover only one tap with no targets or additional costs/effects. Complex abilities
        // remain playable manually, but are not misrepresented as free automatic mana sources.
        if (!ability.IsManaAbility || ability.Targets.Count != 0 || ability.Costs is not [TapCost]) return null;
        // This tap also queues damage. Do not advertise it as a risk-free funding source.
        if (state.Cards.TryGet(action.Card) is { } source && HasPrintedAbilities(source) && state.Cards.GetDefinition(source.Id).Name == "City of Brass") return null;
        var effects = ability.Effects is [CompositeEffect composite] ? composite.Effects : ability.Effects;
        var gains = new Dictionary<string, int>();
        if (effects.Count > 0 && effects.All(effect => effect is AddManaEffect { Amount: > 0 }))
        {
            foreach (var group in effects.Cast<AddManaEffect>().GroupBy(effect => effect.Color))
            {
                var amount = group.Sum(effect => (long)effect.Amount);
                if (amount > int.MaxValue) return null;
                gains[group.Key.ResourceKey()] = (int)amount;
            }
        }
        else if (ability.Effects is [AddUrzaTronManaEffect tron] && action.ChosenModes.Count == 0)
            gains[MagicColors.Colorless.ResourceKey()] = tron.Amount(state, action.Player);
        else if (ability.Effects is [AddManaPerLocusEffect] && action.ChosenModes.Count == 0
            && CountBattlefieldLoci.Count(state) is > 0 and var locusMana)
            gains[MagicColors.Colorless.ResourceKey()] = locusMana;
        else if (ability.Effects is [AddDistinctManaPairEffect] && AddDistinctManaPairEffect.TryPair(action.ChosenModes, out var pair))
        {
            gains[pair.First.ResourceKey()] = 1;
            gains[pair.Second.ResourceKey()] = 1;
        }
        else if (ability.Effects.Count == 1 && action.ChosenModes.Count == 1
            && Enum.TryParse<MagicColors>(action.ChosenModes[0], out var chosen) && Enum.IsDefined(chosen))
        {
            var choices = ability.Effects[0] switch {
                AddAnyManaEffect any => any.Choices,
                AddManaOfEitherEffect dual => new[] { dual.First, dual.Second },
                AddCommanderIdentityManaEffect => CommanderManaIdentity.Colors(state, action.Player),
                AddLegendaryPermanentManaEffect => AddLegendaryPermanentManaEffect.Colors(state, action.Player),
                AddChosenColorManaEffect chosenColor => AddChosenColorManaEffect.Colors(state, action.Card, chosenColor.Printed),
                AddOpponentLandManaEffect => OpponentLandManaColors(state, action.Player,
                    player => ((IGameRules)this).OpponentsOf(state, player)),
                AddControlledLandManaTypeEffect => ControlledLandManaTypes(state, action.Player,
                    player => ((IGameRules)this).OpponentsOf(state, player)),
                _ => null
            };
            if (choices is null || !choices.Contains(chosen)) return null;
            var amount = ability.Effects[0] is AddAnyManaEffect anyMana ? anyMana.Amount : 1;
            if (amount <= 0) return null;
            gains[chosen.ResourceKey()] = amount;
        }
        else return null;
        return new ReadOnlyDictionary<string, int>(gains);
    }
}
