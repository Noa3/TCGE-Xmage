// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Cumulative upkeep—Pay N life." (CR 702.24a): an age counter is put on the permanent, then its controller may pay N life
/// for each age counter on it; if they don't, they sacrifice it. Life can be paid only while the life total is at least the
/// amount (CR 119.4; paying 0 life is always possible), so with too little life the only option is to sacrifice.
/// </summary>
internal sealed class CumulativeLifeUpkeepEffect(int each) : ResolutionChoiceEffect
{
    internal const string Pay = "pay-life";
    internal const string Sacrifice = "sacrifice";
    internal int Each { get; } = each;
    public override string Id => FormattableString.Invariant($"cumulative-upkeep-life:{Each}");
    public override string Describe() => FormattableString.Invariant($"put an age counter, then pay {Each} life for each age counter or sacrifice this permanent");
    internal override DecisionKind Kind => DecisionKind.ChooseOne;

    private static int AgeOf(MatchState state, CardInstanceId source) => state.Cards.TryGet(source)?.CounterTotal(MagicCounters.Age) ?? 0;

    private int Total(MatchState state, CardInstanceId source) => Each * AgeOf(state, source);

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield }) return;
        context.Runtime.AddCounter(context.Resolution.Source, MagicCounters.Age, 1);
        base.Resolve(context);
    }

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Cumulative upkeep: pay life for each age counter, or sacrifice this permanent.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        if (state.Cards.TryGet(source) is not { Zone.Kind: ZoneKind.Battlefield } card || card.Controller != controller) return [];
        var total = Total(state, source);
        var canPay = total == 0 || state.Player(controller).Life >= total;
        return
        [
            new DecisionOption(FormattableString.Invariant($"{Pay}:{source.Value}"), string.Format(CultureInfo.InvariantCulture, "Pay {0} life", total), source) { Enabled = canPay },
            new DecisionOption(FormattableString.Invariant($"{Sacrifice}:{source.Value}"), "Sacrifice it", source),
        ];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        // The answering resolution has left the stack by now; the option names the permanent it was asked about.
        var source = CardOf(selected[0]);
        if (state.Cards.TryGet(source) is not { Zone.Kind: ZoneKind.Battlefield } card || card.Controller != controller) return;
        var total = Total(state, source);
        if (selected[0].StartsWith(Pay + ":", StringComparison.Ordinal) && (total == 0 || state.Player(controller).Life >= total))
        {
            if (total > 0) runtime.LoseLife(controller, total);
            runtime.Log(string.Format(CultureInfo.InvariantCulture, "{0} pays {1} life for cumulative upkeep.", controller, total));
            return;
        }
        Sacrifices.One(runtime, source);
    }
}
