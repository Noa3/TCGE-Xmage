// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class AncientTombMana
{
    internal static bool CompleteText(string text) => text.Trim() is
        "{T}: Add {C}{C}. Ancient Tomb deals 2 damage to you." or
        "{tap}: Add {C}{C}. Ancient Tomb deals 2 damage to you." or
        "{T}: Add {C}{C}. This land deals 2 damage to you." or
        "{tap}: Add {C}{C}. This land deals 2 damage to you.";
    internal static ICardAbility? Read(XmageCard card) => card.Name == "Ancient Tomb" && card.ManaCost == ""
        && card.Types.SequenceEqual(new[] { MagicCardTypes.Land }, StringComparer.Ordinal) && CompleteText(card.OracleText)
        ? new ActivatedAbility(card.Id + ":tap_pain_mana", "Add {C}{C} and take 2 damage", new ICost[] { new TapCost() },
            Array.Empty<ITargetSpec>(), new IEffect[] { new PainManaEffect(MagicColors.Colorless, MagicColors.Colorless, 2, 2) },
            card.OracleText, isManaAbility: true) : null;
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptAncientTomb(MagicCardPool pool, CardDefinition definition) =>
        AncientTombMana.CompleteText(definition.OracleText) && TextEquals(definition, definition.OracleText.Trim())
        && definition.Types.SequenceEqual(new[] { MagicCardTypes.Land }, StringComparer.Ordinal)
        && definition.PrintedManaCost == "" && definition.ManaValue == 0 && definition.ManaColors.Count == 0
        && definition.Keywords.Count == 0 && definition.Abilities.Count == 0 && definition.Costs.Count == 0
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
        && pool.SpellEntryOf(definition.Id) is null && pool.CostsEntryOf(definition.Id).Count == 0
        && pool.TargetsEntryOf(definition.Id).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.GetAbilities(definition) is [ActivatedAbility mana] && mana.Id == definition.Id + ":tap_pain_mana"
        && mana.IsManaAbility && mana.CanActivateOnSelf && mana.Activation.Count == 0 && mana.Targets.Count == 0
        && mana.Costs is [TapCost] && mana.Text == definition.OracleText
        && mana.Effects is [PainManaEffect { Choices: [MagicColors.Colorless], Amount: 2, Damage: 2 }];
}
