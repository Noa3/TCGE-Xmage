// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Obuun, Mul Daya Ancestor: "At the beginning of combat on your turn, up to one target land you control becomes an X/X
/// Elemental creature with trample and haste until end of turn, where X is Obuun's power. It's still a land." Nobody else
/// prints this body, so it is one exact program: up to one target land you control (chosen as the trigger is put on the
/// stack, CR 603.3d; none may be chosen), and X is Obuun's power as the ability resolves (CR 608.2h; SourcePowerValue,
/// its last known power once Obuun has left).
/// </summary>
internal static class ObuunRecipe
{
    internal const string Name = "Obuun, Mul Daya Ancestor";

    internal const string Body = "up to one target land you control becomes an X/X Elemental creature with trample and haste until end of turn, where X is Obuun's power. It's still a land.";

    internal static TargetedBody? Read(string body, string cardName) =>
        cardName == Name && body.Trim() == Body
            ? new TargetedBody(new EntryPermanentTargetSpec("land you control").AsUpToOne(), [new ObuunAnimateLandEffect()])
            : null;

    /// <summary>
    /// The trigger's shape, for its target protocol (TargetedEntryPrograms.For). Without one the trigger is collected but never
    /// put on the stack: PlaceSupportedEntryTriggers refuses a batch holding a targeted trigger that has no target question.
    /// </summary>
    internal static bool IsTrigger(TriggeredAbility ability) => ability is
    {
        Trigger: TriggerType.OnCombatDamageDealt, Costs.Count: 0,
        Targets: [EntryPermanentTargetSpec { UpToOne: true, Another: false, Subject: "land you control" }],
        Effects: [ObuunAnimateLandEffect],
    } && ability.Step == nameof(MagicPhase.Combat);

    /// <summary>The beginning-of-combat trigger read from exactly that line on Obuun itself.</summary>
    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        definition.Name == Name && ability is
        {
            Trigger: TriggerType.OnCombatDamageDealt, Costs.Count: 0, Conditions.Count: 0, NeedsOnBattlefield: true,
            Targets: [EntryPermanentTargetSpec { UpToOne: true, Another: false, Subject: "land you control" }],
            Effects: [ObuunAnimateLandEffect],
        }
        && ability.Step == nameof(MagicPhase.Combat) && ability.Text == "At the beginning of combat on your turn, " + Body
        && definition.OracleText.Split('$').Contains(ability.Text, StringComparer.Ordinal);
}

/// <summary>The chosen land (if any, still a land you control) becomes an X/X Elemental creature with trample and haste
/// until end of turn, X = the source's power now.</summary>
internal sealed class ObuunAnimateLandEffect : EffectComponent
{
    public override string Id => "obuun-animate-land";

    public override string Describe() => "up to one target land you control becomes an X/X Elemental creature with trample and haste until end of turn, where X is this creature's power";

    public override void Resolve(EffectContext context)
    {
        if (context.Targets.Count == 0 || context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } land
            || land.Controller != context.Controller || !MagicRules.HasCurrentType(context.State, land.Id, MagicCardTypes.Land)) return;
        var x = new SourcePowerValue().Amount(context.State, context.Resolution);
        var animation = new SelfAnimation.Animation(x, x, [], ["Elemental"], false, [MagicKeywords.Trample, MagicKeywords.Haste]);
        SelfAnimation.ApplyTo(land, context.State, animation);
        context.Log($"{MagicCardNames.Name(context, land)} becomes a {x}/{x} Elemental creature with trample and haste until end of turn (it's still a land).");
    }
}
