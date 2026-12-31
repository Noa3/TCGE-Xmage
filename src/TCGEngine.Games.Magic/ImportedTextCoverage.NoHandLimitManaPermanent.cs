// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static partial class ImportedTextCoverage
{
    private static bool MentionsNoHandLimitManaPermanent(CardDefinition definition) =>
        new[] { definition.OracleText, definition.RulesText }.Any(text =>
            text.Contains("You have no maximum hand size", StringComparison.OrdinalIgnoreCase)
            && text.Contains(": Add", StringComparison.OrdinalIgnoreCase));

    private static bool AcceptNoHandLimitManaPermanent(MagicCardPool pool, CardDefinition definition)
    {
        const string modern = "You have no maximum hand size.${T}: Add {C}.";
        const string legacy = "You have no maximum hand size.${tap}: Add {C}.";
        var land = definition.Types.SequenceEqual(new[] { MagicCardTypes.Land }, StringComparer.OrdinalIgnoreCase);
        var artifact = definition.Types.SequenceEqual(new[] { MagicCardTypes.Artifact }, StringComparer.OrdinalIgnoreCase);
        if ((!land && !artifact) || (!TextEquals(definition, modern) && !TextEquals(definition, legacy))
            || definition.Keywords.Count != 0 || definition.Abilities.Count != 0
            || definition.ManaColors.Count != 0 || pool.TargetsEntryOf(definition.Id).Count != 0
            || pool.GetTargetSpecs(definition).Count != 0
            || MagicCardPool.StaticEffectsOf(definition) is not [NoMaximumHandSizeEffect]
            || pool.GetAbilities(definition) is not [ActivatedAbility mana]
            || mana.Id != definition.Id + ":tap_mana" || !mana.IsManaAbility || !mana.CanActivateOnSelf
            || mana.Costs is not [TapCost] || mana.Targets.Count != 0 || mana.Activation.Count != 0
            || mana.Effects is not [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }]
            || mana.Text is not ("{T}: Add {C}." or "{tap}: Add {C}.")) return false;
        if (land) return definition.PrintedManaCost == string.Empty && definition.ManaValue == 0
            && definition.Costs.Count == 0 && pool.CostsEntryOf(definition.Id).Count == 0
            && pool.SpellEntryOf(definition.Id) is null;
        return definition.PrintedManaCost == "{2}" && definition.ManaValue == 2
            && definition.Costs is [MagicManaCost { Cost.Value: 2, Cost.Colors.Count: 0 }]
            && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell
            && spell.Id == definition.Id + ":spell" && !spell.IsManaAbility && spell.CanActivateOnSelf
            && spell.Activation.Count == 0 && spell.Targets.Count == 0 && spell.Effects.Count == 0
            && spell.Text == definition.OracleText && PriceMatches(pool, definition, spell, 2, Array.Empty<MagicColors>());
    }
}
