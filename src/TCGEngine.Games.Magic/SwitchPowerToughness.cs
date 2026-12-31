// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Switch ~'s power and toughness until end of turn." / "Switch target creature's power and toughness until end of turn."
/// (CR 701.18, 613.4d): a turn-bound mark on the creature; an odd number of marks this turn swaps the two values after every
/// other change (MagicRules.PowerOf / ToughnessOf).
/// </summary>
internal static class SwitchPowerToughness
{
    internal const string Kind = "magic.switch-power-toughness";

    internal static bool IsSwitched(MatchState state, CardInstance card) =>
        card.TurnBound.Count != 0 && card.TurnBound.Count(effect => effect.Kind == Kind && effect.ExpiresOnTurn == state.TurnNumber) % 2 == 1;

    internal static void Switch(MatchState state, CardInstance card) =>
        card.TurnBound.Add(new TurnBoundEffect(Kind, null, state.TurnNumber));

    internal static bool IsSelfClause(string clause, string cardName) =>
        clause == $"switch {cardName}'s power and toughness until end of turn"
        || cardName.Contains(',') && clause == $"switch {cardName[..cardName.IndexOf(',')]}'s power and toughness until end of turn"
        || clause is "switch this creature's power and toughness until end of turn" or "switch its power and toughness until end of turn";
}

internal sealed class SwitchSourcePowerToughnessEffect : EffectComponent
{
    public override string Id => "switch-pt:source";
    public override string Describe() => "switch this creature's power and toughness until end of turn";
    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source) SwitchPowerToughness.Switch(ctx.State, source);
    }
}

internal sealed class SwitchTargetPowerToughnessEffect : EffectComponent
{
    public override string Id => "switch-pt:target";
    public override string Describe() => "switch target creature's power and toughness until end of turn";
    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is { Zone.Kind: ZoneKind.Battlefield } target) SwitchPowerToughness.Switch(ctx.State, target);
    }
}
