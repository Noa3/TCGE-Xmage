// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"... it gets +P/+T until end of turn" for the attacking source itself.</summary>
/// <remarks>
/// <para>
/// The shared <see cref="ModifyStatsEffect"/> pumps a chosen target and therefore needs a target
/// slot the printed sentence does not have. "Whenever Borderland Marauder attacks, it gets +2/+0"
/// names no target: the subject is the source, and the ability is neither optional nor aimed.
/// </para>
/// <para>
/// The pump is bound to the resolving source's current battlefield object, not to its physical card.
/// A permanent that left and returned is a new object (CR 400.7) and inherits neither the bonus nor
/// its expiry, so the effect looks the source up instead of granting by card identity.
/// </para>
/// </remarks>
internal sealed class AttackSelfPumpEffect(int power, int toughness) : EffectComponent
{
    internal int Power { get; } = power;

    internal int Toughness { get; } = toughness;

    public override string Id => $"magic:attack-self-pump{Power:+#;-#;0}/{Toughness:+#;-#;0}";

    public override string Describe() => $"this creature gets {Power:+#;-#;0}/{Toughness:+#;-#;0} until end of turn";

    public override void Resolve(EffectContext context)
    {
        // The trigger may resolve after the attacker left; then there is no permanent to grow.
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source)
            return;

        var origin = context.Resolution.Source.ToString();
        // The turn-boundary cleanup compares this against the ending turn, the same contract the
        // shared until-end-of-turn stat change uses.
        var expiresOnTurn = context.State.TurnNumber;
        if (Power != 0)
            context.Runtime.AddCounterModifier(source.Id, new StatModifier("power", Power, origin, expiresOnTurn));
        if (Toughness != 0)
            context.Runtime.AddCounterModifier(source.Id, new StatModifier("toughness", Toughness, origin, expiresOnTurn));

        context.Log($"{MagicCardNames.Name(context, source)} gets {Power:+#;-#;0}/{Toughness:+#;-#;0} until end of turn.");
    }
}
