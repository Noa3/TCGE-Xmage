// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class RishadanDockhandRecipe
{
    internal const string Text = "Islandwalk${1}, {T}: Tap target land.";
    internal static ActivatedAbility? Read(XmageCard card) => card.Name == "Rishadan Dockhand" && card.ManaCost == "{U}"
        && card.Types.SequenceEqual(new[] { MagicCardTypes.Creature, "Merfolk" }) && card.Power == "1" && card.Toughness == "2" && card.OracleText == Text
        ? new ActivatedAbility(card.Id + ":tap_land", "Tap a land", new ICost[] { new ResourceCost("mana", 1), new TapCost() },
            new ITargetSpec[] { new BattlefieldLandTargetSpec() }, new IEffect[] { new TapTargetEffect() }, "{1}, {T}: Tap target land.") : null;
}

internal static partial class ImportedTextCoverage
{
    internal static bool AcceptRishadanDockhand(MagicCardPool pool, CardDefinition definition)
    {
        if (definition.Name != "Rishadan Dockhand" || !TextEquals(definition, RishadanDockhandRecipe.Text)
            || definition.OracleText != RishadanDockhandRecipe.Text || definition.PrintedManaCost != "{U}"
            || !definition.Types.SequenceEqual(new[] { MagicCardTypes.Creature, "Merfolk" })
            || !definition.Keywords.SequenceEqual(new[] { MagicKeywords.Islandwalk }) || !definition.ManaColors.SequenceEqual(new[] { "Blue" })
            || definition.Abilities.Count != 0 || definition.Stats.Power != 1 || definition.Stats.Toughness != 2 || definition.Stats.Extra.Count != 0
            || pool.GetTargetSpecs(definition).Count != 0 || pool.TargetsEntryOf(definition.Id).Count != 0 || MagicCardPool.StaticEffectsOf(definition).Count != 0
            || pool.GetAbilities(definition) is not [ActivatedAbility tap] || pool.SpellEntryOf(definition.Id) is not ActivatedAbility spell) return false;
        return tap.Id == definition.Id + ":tap_land" && !tap.IsManaAbility && tap.CanActivateOnSelf && tap.Activation.Count == 0
            && tap.Text == "{1}, {T}: Tap target land." && tap.Costs is [ResourceCost { ResourceType: "mana", Amount: 1 }, TapCost]
            && tap.Targets is [BattlefieldLandTargetSpec] && tap.Effects is [TapTargetEffect]
            && spell.Id == definition.Id + ":spell" && !spell.IsManaAbility && spell.CanActivateOnSelf
            && spell.Targets.Count == 0 && spell.Activation.Count == 0 && spell.Effects.Count == 0 && spell.Text == definition.OracleText
            && definition.ManaValue == 0 && definition.Costs is [MagicManaCost printed] && printed.Cost.Value == 0
            && printed.Cost.Colors.SequenceEqual(new[] { MagicColors.Blue })
            && PriceMatches(pool, definition, spell, 0, new[] { MagicColors.Blue });
    }
}
