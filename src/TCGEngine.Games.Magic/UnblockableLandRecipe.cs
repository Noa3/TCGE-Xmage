// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class UnblockableLandRecipe
{
    internal const string Suffix = ":grant_evasion";
    private const string Passage = "Rogue's Passage", Tunnel = "Access Tunnel";
    private static readonly ITargetSpec AnyCreature = CreatureTarget("target creature", null);
    private static readonly ITargetSpec SmallCreature = CreatureTarget("target creature with power 3 or less", 3);

    internal static bool Knows(string name) => name is Passage or Tunnel;

    internal static ITargetSpec CreatureTarget(string label, int? maxPower) => new TargetSpec(label, (state, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
        && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
        && (maxPower is null || MagicRules.PowerOf(state, card) <= maxPower.Value));

    private static bool ReadFields(string name, IReadOnlyList<string> types, string text, out string[] fields)
    {
        fields = text.Split('$', StringSplitOptions.TrimEntries);
        if (types is not [MagicCardTypes.Land] || fields is not [var mana, var evasion]) return false;
        return name switch
        {
            Passage => mana == "{T}: Add {C}." && evasion == "{4}, {T}: Target creature can't be blocked this turn."
                || mana == "{tap}: Add {C}." && evasion is "{4}, {tap}: Target creature can't be blocked this turn."
                    or "{4}, {tap}: Target creature is unblockable this turn.",
            Tunnel => mana == "{T}: Add {C}." && evasion == "{3}, {T}: Target creature with power 3 or less can't be blocked this turn.",
            _ => false,
        };
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !ReadFields(card.Name, card.Types, card.OracleText, out var fields)) return new([], [card.OracleText], []);
        var tunnel = card.Name == Tunnel;
        return new([
            new ActivatedAbility(card.Id + ":tap_mana", "Add colorless mana", [new TapCost()], [],
                [new AddManaEffect(MagicColors.Colorless)], fields[0], isManaAbility: true),
            new ActivatedAbility(card.Id + Suffix, "Make a creature unblockable this turn",
                [new ResourceCost(MagicResources.Mana, tunnel ? 3 : 4), new TapCost()],
                [tunnel ? SmallCreature : AnyCreature], [new CannotBeBlockedThisTurnEffect()], fields[1]),
        ], [], []);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition card)
    {
        if (card.PrintedManaCost != string.Empty || card.ManaValue != 0 || card.Costs.Count != 0 || card.ManaColors.Count != 0
            || card.Keywords.Count != 0 || card.Stats.Power != 0 || card.Stats.Toughness != 0 || card.Stats.Extra.Count != 0
            || card.RulesText != card.OracleText || !ReadFields(card.Name, card.Types, card.OracleText, out var fields)
            || pool.CostsEntryOf(card.Id).Count != 0 || pool.TargetsEntryOf(card.Id).Count != 0 || pool.GetTargetSpecs(card).Count != 0
            || pool.SpellEntryOf(card.Id) is not null || MagicCardPool.StaticEffectsOf(card).Count != 0
            || pool.GetAbilities(card) is not [ActivatedAbility mana, ActivatedAbility evasion]) return false;
        var tunnel = card.Name == Tunnel;
        return mana.Id == card.Id + ":tap_mana" && mana.Text == fields[0] && mana.IsManaAbility && mana.CanActivateOnSelf
            && mana.Activation.Count == 0 && mana.Costs is [TapCost] && mana.Targets.Count == 0
            && mana.Effects is [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }]
            && evasion.Id == card.Id + Suffix && evasion.Text == fields[1] && !evasion.IsManaAbility && evasion.CanActivateOnSelf
            && evasion.Activation.Count == 0 && evasion.Targets is [var target] && ReferenceEquals(target, tunnel ? SmallCreature : AnyCreature)
            && evasion.Costs is [ResourceCost { ResourceType: MagicResources.Mana } cost, TapCost] && cost.Amount == (tunnel ? 3 : 4)
            && evasion.Effects is [CannotBeBlockedThisTurnEffect];
    }
}

/// <summary>A blocking restriction on the resolved target, not a keyword or a change to existing blocks.</summary>
internal sealed class CannotBeBlockedThisTurnEffect : EffectComponent
{
    internal const string Kind = "magic.cannot-be-blocked-this-turn";
    public override string Id => "cannot_block_this_target_until_eot";
    public override string Describe() => "target creature can't be blocked this turn";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var restriction = new TurnBoundEffect(Kind, null, context.State.TurnNumber);
        if (!target.TurnBound.Contains(restriction)) target.TurnBound.Add(restriction);
        context.Log("The target creature can't be blocked this turn.");
    }
}

/// <summary>"Until your next turn, target creature can't be blocked." (Sly Instigator).</summary>
public sealed class CannotBeBlockedUntilNextTurnEffect : EffectComponent
{
    public override string Id => "cannot_block_this_target_until_next_turn";
    public override string Describe() => "target creature can't be blocked until your next turn";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var expires = DelayedTurns.NextTurnNumberOf(context.State, context.Controller) - 1;
        var restriction = new TurnBoundEffect(CannotBeBlockedThisTurnEffect.Kind, null, expires);
        if (!target.TurnBound.Contains(restriction)) target.TurnBound.Add(restriction);
        context.Log("The target creature can't be blocked until your next turn.");
    }
}

/// <summary>"Target creature you control can't be blocked by creatures with power 2 or less
/// this turn." (Ghirapur Guide): stamps the target with the coven low-power restriction that
/// MagicRules.Evasion checks.</summary>
internal sealed class GrantLowPowerUnblockableEffect : EffectComponent
{
    public override string Id => "grant-low-power-unblockable";
    public override string Describe() => "target creature you control can't be blocked by creatures with power 2 or less this turn";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var restriction = new TurnBoundEffect(CovenTrigger.LowPowerUnblockableKind, null, context.State.TurnNumber);
        if (!target.TurnBound.Contains(restriction)) target.TurnBound.Add(restriction);
        context.Log("The target creature can't be blocked by creatures with power 2 or less this turn.");
    }
}
