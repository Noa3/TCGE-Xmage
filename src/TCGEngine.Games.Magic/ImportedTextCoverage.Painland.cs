// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static partial class ImportedTextCoverage
{
    internal static bool AcceptPainland(MagicCardPool pool, CardDefinition definition)
    {
        if (PainManaLands.Read(definition.Name, definition.OracleText) is not { } program
            || !TextEquals(definition, definition.OracleText.Trim())
            || !definition.Types.SequenceEqual(new[] { MagicCardTypes.Land }, StringComparer.Ordinal)
            || definition.PrintedManaCost != "" || definition.ManaValue != 0 || definition.ManaColors.Count != 0
            || definition.Keywords.Count != 0 || definition.Costs.Count != 0
            || definition.Stats.Power != 0 || definition.Stats.Toughness != 0 || definition.Stats.Extra.Count != 0
            || pool.SpellEntryOf(definition.Id) is not null || pool.CostsEntryOf(definition.Id).Count != 0
            || pool.TargetsEntryOf(definition.Id).Count != 0 || pool.GetTargetSpecs(definition).Count != 0
            || MagicCardPool.StaticEffectsOf(definition).Count != 0
            || pool.GetAbilities(definition) is not [ActivatedAbility free, ActivatedAbility pain]) return false;
        // A live land drop uses a registry copy with the pool's registered abilities merged onto it.
        // Allow only that exact projection for the tapped cycle, never additional intrinsic abilities.
        if (definition.Abilities.Count != 0 && (!PainManaLands.RequiresTappedEntry(definition.Name)
            || pool.Find(definition.Id)?.Abilities.Count != 0
            || definition.Abilities is not [var liveFree, var livePain]
            || !ReferenceEquals(liveFree, free) || !ReferenceEquals(livePain, pain))) return false;
        return free.Id == definition.Id + ":tap_mana" && pain.Id == definition.Id + ":tap_pain_mana"
            && free.IsManaAbility && pain.IsManaAbility && free.CanActivateOnSelf && pain.CanActivateOnSelf
            && free.Activation.Count == 0 && pain.Activation.Count == 0 && free.Targets.Count == 0 && pain.Targets.Count == 0
            && free.Costs is [TapCost] && pain.Costs is [TapCost] && free.Text == program.FreeText && pain.Text == program.PainText
            && free.Effects is [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }]
            && pain.Effects is [PainManaEffect { Amount: 1, Damage: 1 } effect]
            && effect.Choices.SequenceEqual(new[] { program.First, program.Second });
    }
}
