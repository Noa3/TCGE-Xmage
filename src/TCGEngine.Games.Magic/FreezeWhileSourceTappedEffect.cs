// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Tap target creature ... It doesn't untap during its controller's untap step for as long as ~ remains
/// tapped." (Ice Floe): the target is tapped and marked with the source's instance id; the mark is a
/// continuous restriction (CR 502.3) checked in MagicRules.UntapAll for as long as the source stays
/// tapped, and dropped when the source untaps or leaves the battlefield.
/// </summary>
internal sealed class FreezeWhileSourceTappedEffect : EffectComponent
{
    internal const string Kind = "magic.frozen-while-source-tapped";

    public override string Id => "freeze-while-source-tapped";

    public override string Describe() => "tap target; it doesn't untap while this remains tapped";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        context.Runtime.Tap(target.Id);
        context.Log($"Tap {MagicCardNames.Name(context, target)}; it won't untap while {MagicCardNames.Name(context, context.State.Cards.Get(context.Resolution.Source))} remains tapped.");
        var mark = new TurnBoundEffect(Kind, context.Resolution.Source.Value.ToString(CultureInfo.InvariantCulture), null);
        if (!target.TurnBound.Contains(mark)) target.TurnBound.Add(mark);
    }

    /// <summary>
    /// Whether this permanent is kept tapped by a frozen source right now; stale marks (source untapped
    /// or gone) are dropped as they are seen, which is the only moment the restriction can lapse.
    /// </summary>
    internal static bool IsFrozen(MatchState state, CardInstance card)
    {
        var frozen = false;
        var stale = false;
        foreach (var effect in card.TurnBound)
        {
            if (effect.Kind != Kind) continue;
            if (effect.Keyword is { } key && int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                && state.Cards.TryGet(new CardInstanceId(id)) is { Zone.Kind: ZoneKind.Battlefield, IsTapped: true })
                frozen = true;
            else
                stale = true;
        }
        if (stale) card.TurnBound.RemoveAll(effect => effect.Kind == Kind
            && !(effect.Keyword is { } key && int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                && state.Cards.TryGet(new CardInstanceId(id)) is { Zone.Kind: ZoneKind.Battlefield, IsTapped: true }));
        return frozen;
    }
}
