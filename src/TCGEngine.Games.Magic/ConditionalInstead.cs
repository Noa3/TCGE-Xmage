// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Target creature gets -1/-1 until end of turn. Morbid - That creature gets -13/-13 until end of turn
/// instead if a creature died this turn." (Tragic Slip): the morbid amount replaces the base amount when
/// a creature died this turn, a fact recorded on every player's resources by MagicRules.
/// </summary>
internal sealed class TragicSlipEffect : EffectComponent
{
    internal const string CreatureDiedTurnKey = "magic.creature-died-turn";

    internal static bool CreatureDiedThisTurn(MatchState state) =>
        state.Players.Any(player => player.Resources[CreatureDiedTurnKey] == state.TurnNumber);

    public override string Id => "tragic-slip";
    public override string Describe() => "target creature gets -1/-1 until end of turn (-13/-13 if a creature died this turn)";

    public override void Resolve(EffectContext ctx)
    {
        var amount = CreatureDiedThisTurn(ctx.State) ? -13 : -1;
        new ModifyStatsEffect(amount, amount, "until end of turn").Resolve(ctx);
    }
}

/// <summary>
/// "Target creature gets -2/-2 until end of turn. Landfall — If you had a land enter the
/// battlefield under your control this turn, that creature gets -4/-4 until end of turn instead."
/// (Tomb Hex): the landfall amount replaces the base amount, a fact recorded on the controller's
/// resources by MagicRules.RecordZoneFacts.
/// </summary>
internal sealed class TombHexEffect : EffectComponent
{
    internal const string LandEnteredTurnKey = "magic.land-entered-turn";

    public override string Id => "tomb-hex";
    public override string Describe() => "target creature gets -2/-2 until end of turn (-4/-4 if a land entered under your control this turn)";

    public override void Resolve(EffectContext ctx)
    {
        var landfall = ctx.State.Player(ctx.Controller).Resources[LandEnteredTurnKey] == ctx.State.TurnNumber;
        var amount = landfall ? -4 : -2;
        new ModifyStatsEffect(amount, amount, "until end of turn").Resolve(ctx);
    }
}

/// <summary>
/// "Tap target creature. Metalcraft - If you control three or more artifacts, exile that creature."
/// (Dispatch): the metalcraft instruction replaces the tap when its condition holds at resolution.
/// </summary>
internal sealed class DispatchEffect : EffectComponent
{
    public override string Id => "dispatch";
    public override string Describe() => "tap target creature (exile it instead if you control three or more artifacts)";

    public override void Resolve(EffectContext ctx)
    {
        var artifacts = ctx.State.Battlefields.Count(card => card.Controller == ctx.Controller
            && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Artifact));
        if (artifacts >= 3) new ExileEffect().Resolve(ctx);
        else new TapTargetEffect().Resolve(ctx);
    }
}
