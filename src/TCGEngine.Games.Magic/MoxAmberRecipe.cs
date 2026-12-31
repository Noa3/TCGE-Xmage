// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The complete zero-cost legendary artifact and its board-dependent mana ability.</summary>
internal static class MoxAmberRecipe
{
    internal const string Name = "Mox Amber";
    private const string Suffix = ":legendary_mana";
    private const string Text = "{T}: Add one mana of any color among legendary creatures and planeswalkers you control.";

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Types is not ["Legendary", MagicCardTypes.Artifact] || card.ManaCost != "{0}"
            || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null || card.OracleText != Text)
            return new([], [card.OracleText], []);
        return new([
            new ActivatedAbility(card.Id + Suffix, "Tap for mana", [new TapCost()], [],
                [new AddLegendaryPermanentManaEffect()], Text, isManaAbility: true),
        ], [], []);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition card) =>
        card.Name == Name && card.Types is ["Legendary", MagicCardTypes.Artifact]
        && card.PrintedManaCost == "{0}" && card.ManaValue == 0 && card.Costs.Count == 0 && card.ManaColors.Count == 0
        && card.Keywords.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && card.OracleText == Text && card.RulesText == Text && pool.GetManaCost(card).TotalRequired == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.CostsEntryOf(card.Id).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [ActivatedAbility mana] && mana.Id == card.Id + Suffix && mana.Text == Text
        && mana is { IsManaAbility: true, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
            Costs: [TapCost], Effects: [AddLegendaryPermanentManaEffect] };
}

/// <summary>Mana from the current colors of controlled legendary creatures and legendary planeswalkers.</summary>
internal sealed class AddLegendaryPermanentManaEffect : EffectComponent
{
    public override string Id => "mana_legendary_permanent_color";
    public override string Describe() => "add one mana of a color among your legendary creatures and planeswalkers";

    internal static IReadOnlyList<MagicColors> Colors(MatchState state, PlayerId controller)
    {
        var symbols = new HashSet<string>(StringComparer.Ordinal);
        foreach (var card in state.Battlefields)
        {
            if (card.Controller != controller || !MagicRules.HasCurrentSupertype(state, card.Id, "Legendary")) continue;
            if (!MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
                && !MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Planeswalker)) continue;
            foreach (var symbol in MagicRules.CurrentColorSymbols(state, card.Id))
                symbols.Add(MagicKeywords.ProtectionColors.SymbolToName(symbol));
        }

        return AddAnyManaEffect.AllColours.Where(color => symbols.Contains(
            MagicKeywords.ProtectionColors.SymbolToName(color.Letter().ToString()))).ToArray();
    }

    public override void Resolve(EffectContext ctx)
    {
        var mode = ctx.ChosenModeOrEmpty(0);
        // With no qualifying colors the ability can be activated, but produces no mana.
        foreach (var color in Colors(ctx.State, ctx.Controller))
        {
            if (!mode.Equals(color.ToString(), StringComparison.OrdinalIgnoreCase)
                && !mode.Equals(color.Letter().ToString(), StringComparison.OrdinalIgnoreCase)) continue;
            MagicMana.AddProduced(ctx.State, ctx.Controller, ctx.Resolution.Source, color, 1, ctx.Runtime);
            ctx.Log($"{ctx.Controller} adds {{{color.Letter()}}} mana.");
            return;
        }
    }
}
