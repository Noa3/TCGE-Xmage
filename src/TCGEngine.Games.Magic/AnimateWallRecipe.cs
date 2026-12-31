// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class AnimateWallRecipe
{
    internal const string Name = "Animate Wall";
    private const string Text = "Enchant Wall$Enchanted Wall can attack as though it didn't have defender.";
    private const string Cost = "{W}";
    private static readonly MagicMana.ManaCost Price = new(0, Array.AsReadOnly(new[] { MagicColors.White }));
    internal static readonly TargetSpec WallTarget = new("target Wall", (state, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } && MagicRules.HasCurrentSubtype(state, id, "Wall"));

    // Every printing carries the same short text; the LEA #185 slot keeps its legacy definition id.
    internal static bool HandlesOracle(XmageCard card) => card.Name == Name;

    internal static OracleInterpreter.Result ReadOracle(XmageCard card) =>
        card.ManaCost == Cost && card.Types is [MagicCardTypes.Enchantment, "Aura"] && card.OracleText == Text
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
            ? new([], [], []) : new([], [card.OracleText], []);

    internal static bool Matches(CardDefinition card) => card.Name == Name
        && card.PrintedManaCost == Cost && card.ManaValue == 0 && card.ManaColors is ["White" or "W"]
        && card.Types is [MagicCardTypes.Enchantment, "Aura"] && card.OracleText == Text && card.RulesText == Text
        && card.Keywords.Count == 0 && card.Stats.Power == 0 && card.Stats.Toughness == 0 && card.Stats.Extra.Count == 0;

    internal static ICardAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + Name,
            [new MagicManaCost(Price)], [WallTarget], [new AttachAuraEffect()], Text)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && card.Abilities.Count == 0 && pool.GetAbilities(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && IsPrice(pool.GetManaCost(card))
        && pool.TargetsEntryOf(card.Id) is [var registered] && ReferenceEquals(registered, WallTarget)
        && pool.GetTargetSpecs(card) is [var current] && ReferenceEquals(current, WallTarget)
        && pool.SpellEntryOf(card.Id) is ActivatedAbility
        {
            IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Costs: [MagicManaCost cost], Targets: [var target], Effects: [AttachAuraEffect],
        } spell && ReferenceEquals(target, WallTarget) && IsPrice(cost.Cost)
        && spell.Id == card.Id + ":spell" && spell.Text == Text;

    private static bool IsPrice(MagicMana.ManaCost price) => price.Value == 0 && price.Colors is [MagicColors.White];

    internal static bool LetsAttack(MatchState state, CardInstanceId host) =>
        AttachedAuraBonus.AttachedTo(state, host).Any(aura => !aura.IsFaceDown
            && Matches(state.Cards.GetDefinition(aura.Id)) && AuraAttachment.HasLegalHost(state, aura));
}
