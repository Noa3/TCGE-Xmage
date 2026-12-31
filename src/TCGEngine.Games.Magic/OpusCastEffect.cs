// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>What an Opus cast trigger does when five or more mana was spent on the spell.</summary>
internal enum OpusPayoff { CopySelf, ImpulseTop, DoubleStrike, CountersInstead }

/// <summary>
/// "Whenever you cast an instant or sorcery spell, this creature gets +P/+T until end of turn.
/// If five or more mana was spent to cast that spell, &lt;payoff&gt;." (Opus): the pump always
/// lands; the payoff reads the mana recorded for the cast spell (SpentManaEntry) at resolution.
/// The counters payoff replaces the pump ("instead").</summary>
internal sealed class OpusCastEffect(int power, int toughness, OpusPayoff payoff) : EffectComponent, IEventPlayerEffect
{
    internal int Power { get; } = power;
    internal int Toughness { get; } = toughness;
    internal OpusPayoff PayoffKind { get; } = payoff;

    public override string Id => $"opus-cast:{Power:+#;-#;0}/{Toughness:+#;-#;0}:{PayoffKind}";
    public override string Describe() => $"this creature gets {Power:+#;-#;0}/{Toughness:+#;-#;0} until end of turn; if five or more mana was spent to cast that spell, {PayoffKind switch
    {
        OpusPayoff.CopySelf => "create a token that's a copy of this creature",
        OpusPayoff.ImpulseTop => "exile the top card of your library; you may play it until the end of your next turn",
        OpusPayoff.DoubleStrike => "this creature also gains double strike until end of turn",
        _ => "put three +1/+1 counters on this creature instead",
    }}";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        var spent = context.Resolution.EventController is { Object: var spell } && spell.IsValid
            && context.State.Cards.TryGet(spell) is { } cast
            ? SpentManaEntry.SpentManaOf(cast) : 0;
        if (PayoffKind == OpusPayoff.CountersInstead && spent >= 5)
        {
            context.Runtime.AddCounter(source.Id, MagicCounters.PlusOnePlusOne, 3);
            context.Log(FormattableString.Invariant($"{MagicCardNames.Name(context, source)} gets three +1/+1 counters."));
            return;
        }
        new ModifySourceStatsEffect(Power, Toughness).Resolve(context);
        if (spent < 5) return;
        switch (PayoffKind)
        {
            case OpusPayoff.CopySelf:
                new CreateTokenCopyEffect(target: false).Resolve(context);
                break;
            case OpusPayoff.ImpulseTop:
                new ImpulseExileEffect(1, lands: true, ImpulseDuration.EndOfNextTurn).Resolve(context);
                break;
            case OpusPayoff.DoubleStrike:
                new GrantSourceKeywordEffect(MagicKeywords.DoubleStrike).Resolve(context);
                break;
            case OpusPayoff.CountersInstead:
                break;
        }
    }
}
