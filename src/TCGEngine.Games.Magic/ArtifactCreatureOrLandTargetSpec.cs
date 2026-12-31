// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>One union target, not a mode and not three target slots.</summary>
public sealed class ArtifactCreatureOrLandTargetSpec : ITargetSpec
{
    public bool IsLegalTarget(MatchState state, CardInstanceId id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
        && (MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact)
            || MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
            || MagicRules.HasCurrentType(state, id, MagicCardTypes.Land));
    public IReadOnlyList<CardInstanceId> GetLegalTargets(MatchState state, PlayerId chooser) => state.Battlefields
        .Where(card => IsLegalTarget(state, card.Id))
        .Select(card => card.Id).ToArray();
    public string Describe() => "target artifact, creature, or land";
}

internal static class IcyManipulatorRecipe
{
    internal static ActivatedAbility? Read(XmageCard card) => card.Name == "Icy Manipulator" && card.ManaCost == "{4}"
        && card.Types.SequenceEqual(new[] { MagicCardTypes.Artifact })
        && card.OracleText is "{1}, {T}: Tap target artifact, creature, or land." or "{1}, {tap}: Tap target artifact, creature, or land."
        ? new ActivatedAbility(card.Id + ":ability", "Tap a permanent", new ICost[] { new ResourceCost("mana", 1), new TapCost() },
            new ITargetSpec[] { new ArtifactCreatureOrLandTargetSpec() }, new IEffect[] { new TapTargetEffect() }, card.OracleText)
        : null;
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptIcyManipulator(MagicCardPool pool, CardDefinition definition)
    {
        if (definition.OracleText is not ("{1}, {T}: Tap target artifact, creature, or land." or "{1}, {tap}: Tap target artifact, creature, or land.")
            || !TextEquals(definition, definition.OracleText) || !definition.Types.SequenceEqual(new[] { MagicCardTypes.Artifact })
            || definition.PrintedManaCost != "{4}" || definition.ManaValue != 4 || definition.ManaColors.Count != 0
            || definition.Keywords.Count != 0 || definition.Abilities.Count != 0 || definition.Stats.Power != 0
            || definition.Stats.Toughness != 0 || definition.Stats.Extra.Count != 0 || MagicCardPool.StaticEffectsOf(definition).Count != 0
            || pool.GetAbilities(definition) is not [ActivatedAbility activation]
            || pool.SpellEntryOf(definition.Id) is not ActivatedAbility spell) return false;
        return PriceMatches(pool, definition, spell, 4, Array.Empty<MagicColors>())
            && spell.Id == definition.Id + ":spell" && !spell.IsManaAbility && spell.Targets.Count == 0 && spell.Activation.Count == 0 && spell.Effects.Count == 0
            && activation.Id == definition.Id + ":ability" && !activation.IsManaAbility && activation.CanActivateOnSelf
            && activation.Activation.Count == 0 && activation.Text == definition.OracleText
            && activation.Costs is [ResourceCost { ResourceType: "mana", Amount: 1 }, TapCost]
            && activation.Targets is [ArtifactCreatureOrLandTargetSpec] && activation.Effects is [TapTargetEffect];
    }
}
