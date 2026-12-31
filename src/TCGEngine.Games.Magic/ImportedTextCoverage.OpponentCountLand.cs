// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static partial class ImportedTextCoverage
{
    private static bool MentionsOpponentCountLand(CardDefinition definition) =>
        MentionsOpponentCountEntry(definition.OracleText) || MentionsOpponentCountEntry(definition.RulesText);

    private static bool MentionsOpponentCountEntry(string text) =>
        text.Contains("enters", StringComparison.OrdinalIgnoreCase)
        && text.Contains("tapped unless", StringComparison.OrdinalIgnoreCase)
        && text.Contains("two or more opponents", StringComparison.OrdinalIgnoreCase);

    private static bool IsOpponentLandColor(MagicColors color) => color is
        MagicColors.White or MagicColors.Blue or MagicColors.Black or MagicColors.Red or MagicColors.Green;

    private static bool AcceptOpponentCountLand(MagicCardPool pool, CardDefinition definition)
    {
        if (!definition.Types.SequenceEqual(new[] { MagicCardTypes.Land }, StringComparer.Ordinal)
            || definition.PrintedManaCost != string.Empty || definition.ManaValue != 0
            || definition.ManaColors.Count != 0 || definition.Costs.Count != 0
            || definition.Keywords.Count != 0 || definition.Abilities.Count != 0
            || pool.CostsEntryOf(definition.Id).Count != 0 || pool.TargetsEntryOf(definition.Id).Count != 0
            || pool.GetTargetSpecs(definition).Count != 0 || pool.SpellEntryOf(definition.Id) is not null
            || pool.GetAbilities(definition) is not [ActivatedAbility ability]
            || ability.Id != definition.Id + ":tap_mana" || !ability.IsManaAbility || !ability.CanActivateOnSelf
            || ability.Costs is not [TapCost] || ability.Targets.Count != 0 || ability.Activation.Count != 0
            || ability.Effects is not [AddManaOfEitherEffect mana] || mana.First == mana.Second
            || !IsOpponentLandColor(mana.First) || !IsOpponentLandColor(mana.Second))
            return false;

        var manaText = "{T}: Add {" + mana.First.Letter() + "} or {" + mana.Second.Letter() + "}.";
        if (!string.Equals(ability.Text, manaText, StringComparison.Ordinal)) return false;
        var oldEntry = definition.Name + " enters the battlefield tapped unless you have two or more opponents.";
        const string modernEntry = "This land enters tapped unless you have two or more opponents.";
        return TextEquals(definition, oldEntry + "$" + manaText)
            || TextEquals(definition, modernEntry + "$" + manaText);
    }
}
