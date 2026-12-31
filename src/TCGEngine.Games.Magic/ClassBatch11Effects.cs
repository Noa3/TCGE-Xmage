// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>X = Mounts and Vehicles that entered under the controller's control this turn (Cloudspire Coordinator).</summary>
internal sealed record MountVehicleEntriesCount : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        (int)Math.Min(int.MaxValue, Math.Max(0, state.Player(resolution.Controller).Resources[InterveningIfGate.MountVehicleEntriesTurnKey]));

    public string Describe() => "X";
}

/// <summary>
/// "That permanent becomes saddled if it's a Mount and becomes an artifact creature if it's a
/// Vehicle" (Alacrian Armory): the chosen permanent gains whichever applies to it.
/// </summary>
internal sealed class BecomeSaddledOrArtifactTargetEffect : EffectComponent
{
    public override string Id => "become-saddled-or-artifact-target";

    public override string Describe() => "that permanent becomes saddled if it's a Mount and becomes an artifact creature if it's a Vehicle";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        if (MagicRules.HasCurrentSubtype(context.State, target.Id, "Mount"))
        {
            Saddle.MarkSaddled(context.State, context.Runtime, target.Id, []);
            return;
        }
        if (!MagicRules.HasCurrentType(context.State, target.Id, "Vehicle")) return;
        var definition = context.State.Cards.GetDefinition(target.Id);
        var animation = new SelfAnimation.Animation(definition.Stats.Power, definition.Stats.Toughness, [], [], Artifact: true, []);
        var mark = new TurnBoundEffect(animation.Kind, null, context.State.TurnNumber);
        if (!target.TurnBound.Contains(mark)) target.TurnBound.Add(mark);
        context.Log($"{definition.Name} becomes an artifact creature until end of turn.");
    }
}
