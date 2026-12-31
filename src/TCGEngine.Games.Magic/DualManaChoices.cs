// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Explicit modes for supported mana effects; no generic modal-program inference.</summary>
internal static class DualManaChoices
{
    private static IReadOnlyList<MagicColors>? Colors(MatchState state, PlayerId player, ActivatedAbility ability,
        Func<PlayerId, IReadOnlyList<PlayerId>>? opponents, CardInstanceId? source = null) => MiningAndChargeLandRecipe.IsMiningMana(ability)
        ? AddAnyManaEffect.AllColours : ability.IsManaAbility
        && ability.Targets.Count == 0 && ability.Effects.Count == 1
        ? ability.Effects[0] switch
        {
            AddManaOfEitherEffect dual => new[] { dual.First, dual.Second },
            AddIceAgeDepletionManaEffect depletion => new[] { depletion.First, depletion.Second },
            AddNextUntapRestrictedManaEffect skip => new[] { skip.First, skip.Second },
            AddChosenTypeManaEffect => AddAnyManaEffect.AllColours,
            TreasureManaEffect => AddAnyManaEffect.AllColours,
            ScaledChosenColorManaEffect => AddAnyManaEffect.AllColours,
            AddAnyManaEffect any => any.Choices,
            PainManaEffect pain when pain.Choices.Count > 1 => pain.Choices,
            AddCommanderIdentityManaEffect => CommanderManaIdentity.Colors(state, player),
            AddLegendaryPermanentManaEffect => AddLegendaryPermanentManaEffect.Colors(state, player),
            AddChosenColorManaEffect chosen => AddChosenColorManaEffect.Colors(state, source, chosen.Printed),
            AddOpponentLandManaEffect => MagicRules.OpponentLandManaColors(state, player,
                opponents ?? (id => state.OpponentsOf(id).Where(other => !other.HasLost).Select(other => other.Id).ToArray())),
            AddControlledLandManaTypeEffect => MagicRules.ControlledLandManaTypes(state, player,
                opponents ?? (id => state.OpponentsOf(id).Where(other => !other.HasLost).Select(other => other.Id).ToArray())),
            _ => null
        } : null;

    public static IEnumerable<ActivateAbilityAction> Expand(MatchState state, ActivatedAbility ability, ActivateAbilityAction action,
        Func<PlayerId, IReadOnlyList<PlayerId>>? opponents = null)
    {
        ability = RestrictedManaEffect.Unwrap(ability);
        if (ability.IsManaAbility && ability.Costs is [HybridFilterCost hybrid, TapCost])
        {
            foreach (var choice in hybrid.Expand(action)) yield return choice;
            yield break;
        }
        if (!ability.IsManaAbility && ability.Costs is [MagicManaCost, HybridActivationCost hybridPayment])
        {
            foreach (var choice in hybridPayment.Expand(action)) yield return choice;
            yield break;
        }
        if (UsesDistinctPair(ability))
        {
            foreach (var pair in AddDistinctManaPairEffect.Choices)
                yield return action with { ChosenModes = new[] { pair } };
            yield break;
        }
        if (Colors(state, action.Player, ability, opponents, action.Card) is not { Count: > 0 } colors) { yield return action; yield break; }
        foreach (var color in colors.Distinct())
            yield return action with { ChosenModes = new[] { color.ToString() } };
    }

    public static string? DisplaySymbol(MatchState state, ActivatedAbility ability, ActivateAbilityAction action,
        Func<PlayerId, IReadOnlyList<PlayerId>>? opponents = null)
    {
        return ability.Costs is [TapCost] or [SacrificeCreatureActivationCost]
            ? ChoiceSymbol(state, ability, action, opponents) : null;
    }

    public static string? ChoiceSymbol(MatchState state, ActivatedAbility ability, ActivateAbilityAction action,
        Func<PlayerId, IReadOnlyList<PlayerId>>? opponents = null)
    {
        ability = RestrictedManaEffect.Unwrap(ability);
        if (UsesDistinctPair(ability))
            return AddDistinctManaPairEffect.TryPair(action.ChosenModes, out _) ? action.ChosenModes[0] : null;
        if (Colors(state, action.Player, ability, opponents, action.Card) is not { } colors || action.ChosenModes.Count != 1) return null;
        var amount = ability.Effects[0] switch
        {
            AddAnyManaEffect any => any.Amount,
            TreasureManaEffect treasure => treasure.Amount,
            _ => 1,
        };
        if (amount is < 1 or > 6) return null;
        foreach (var color in colors)
            if (action.ChosenModes[0] == color.ToString()) return string.Concat(Enumerable.Repeat("{" + color.Letter() + "}", amount));
        return null;
    }

    public static string? Error(MatchState state, PlayerId player, ActivatedAbility ability, IReadOnlyList<string>? modes,
        Func<PlayerId, IReadOnlyList<PlayerId>>? opponents = null, CardInstanceId? source = null)
    {
        ability = RestrictedManaEffect.Unwrap(ability);
        if (UsesDistinctPair(ability))
            return AddDistinctManaPairEffect.TryPair(modes, out _) ? null : "Choose one offered pair of different mana colors.";
        if (ability.Effects is [AddCommanderIdentityManaEffect] && !CommanderManaIdentity.IsKnown(state, player))
            return "Verified Commander color identity metadata is unavailable.";
        if (ability.Effects is [PainManaEffect fixedPain] && fixedPain.First == fixedPain.Second)
            return modes is { Count: 0 } ? null : "This fixed mana ability has no color choice.";
        var colors = Colors(state, player, ability, opponents, source);
        if (ability.Effects is [AddChosenColorManaEffect])
        {
            if (colors is not { Count: > 0 }) return "No color has been chosen for this permanent yet.";
            if (modes is not { Count: 1 }) return "Choose exactly one offered mana color.";
        }
        if (ability.Effects is [AddOpponentLandManaEffect])
        {
            if (colors is null) return "Opponent land mana production is not verified.";
            if (colors.Count == 0) return modes is { Count: 0 } ? null : "Opposing lands could produce no colored mana.";
            if (modes is not { Count: 1 }) return "Choose exactly one available opposing-land mana color.";
        }
        if (ability.Effects is [AddControlledLandManaTypeEffect])
        {
            if (colors is null) return "Controlled land mana production is not verified.";
            if (colors.Count == 0) return modes is { Count: 0 } ? null : "Controlled lands could produce no mana type.";
            if (modes is not { Count: 1 }) return "Choose exactly one available controlled-land mana type.";
        }
        if (ability.Effects is [AddLegendaryPermanentManaEffect])
        {
            if (colors is null) return "This legendary-permanent mana program is not supported.";
            if (colors.Count == 0) return modes is { Count: 0 } ? null : "Your legendary creatures and planeswalkers supply no color.";
            if (modes is not { Count: 1 }) return "Choose exactly one available legendary-permanent color.";
        }
        if (colors is null) return null;
        if (ability.Effects is [PainManaEffect] && modes is not { Count: 1 })
            return "Choose exactly one printed painland color.";
        if (ability.Effects is [AddIceAgeDepletionManaEffect] && modes is not { Count: 1 })
            return "Choose exactly one printed depletion-land color.";
        if (ability.Effects is [AddNextUntapRestrictedManaEffect] && modes is not { Count: 1 })
            return "Choose exactly one printed next-untap mana color.";
        // Old single-mana actions/replays retain their printed-first fallback. New quantity
        // effects have no such history and must not silently substitute a player's choice.
        if (modes is { Count: 0 } && ability.Effects[0] is not AddAnyManaEffect { Amount: > 1 }) return null;
        if (modes is not { Count: 1 } || modes[0] is null) return "Choose exactly one printed mana color.";
        var chosen = modes[0];
        return colors.Any(color =>
            chosen.Equals(color.ToString(), StringComparison.OrdinalIgnoreCase)
            || chosen.Equals(color.Letter().ToString(), StringComparison.OrdinalIgnoreCase))
            || ability.Effects[0] is AddManaOfEitherEffect dual && chosen.Equals(dual.ChoiceKey, StringComparison.OrdinalIgnoreCase)
                ? null : "That color is not offered by this mana ability.";
    }

    private static bool UsesDistinctPair(ActivatedAbility ability) =>
        ability is { IsManaAbility: true, Targets.Count: 0, Effects: [AddDistinctManaPairEffect] };
}
