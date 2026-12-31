// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class PrismaticPainlands
{
    internal static bool Knows(string name) => name is "Grand Coliseum" or "Tarnished Citadel";
    internal static int DamageFor(string name) => name == "Grand Coliseum" ? 1 : 3;
    internal static string[] Fields(string text) => text.Trim().Split('$', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    internal static bool CompleteText(string name, string text)
    {
        if (!Knows(name)) return false;
        // The original Citadel printing has an empty $$ separator, not an additional instruction.
        var fields = Fields(text); var grand = name == "Grand Coliseum"; var offset = grand ? 1 : 0;
        if (fields.Length != offset + 2 || grand && !LandEntryRules.IsTappedClause(name, new[] { MagicCardTypes.Land }, fields[0])
            || fields[offset] is not ("{T}: Add {C}." or "{tap}: Add {C}.")) return false;
        return Regex.IsMatch(fields[offset + 1], @"^(?:\{T\}|\{tap\}): Add one mana of any color\.\s+(?:"
            + Regex.Escape(name) + "|This land) deals " + DamageFor(name) + @" damage to you\.$", RegexOptions.CultureInvariant);
    }
    internal static IReadOnlyList<ICardAbility>? Read(XmageCard card)
    {
        if (card.ManaCost != "" || !card.Types.SequenceEqual(new[] { MagicCardTypes.Land }, StringComparer.Ordinal)
            || !CompleteText(card.Name, card.OracleText)) return null;
        var fields = Fields(card.OracleText); var offset = card.Name == "Grand Coliseum" ? 1 : 0;
        return new ICardAbility[] {
            new ActivatedAbility(card.Id + ":tap_mana", "Add {C}", new ICost[] { new TapCost() }, Array.Empty<ITargetSpec>(),
                new IEffect[] { new AddManaEffect(MagicColors.Colorless) }, fields[offset], isManaAbility: true),
            new ActivatedAbility(card.Id + ":tap_pain_mana", "Add colored mana and take damage", new ICost[] { new TapCost() },
                Array.Empty<ITargetSpec>(), new IEffect[] { new PainManaEffect(AddAnyManaEffect.AllColours, 1, DamageFor(card.Name)) },
                fields[offset + 1], isManaAbility: true)
        };
    }
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptPrismaticPainland(MagicCardPool pool, CardDefinition definition)
    {
        if (!PrismaticPainlands.CompleteText(definition.Name, definition.OracleText) || !TextEquals(definition, definition.OracleText.Trim())
            || !definition.Types.SequenceEqual(new[] { MagicCardTypes.Land }, StringComparer.Ordinal)
            || definition.PrintedManaCost != "" || definition.ManaValue != 0 || definition.ManaColors.Count != 0
            || definition.Keywords.Count != 0 || definition.Abilities.Count != 0 || definition.Costs.Count != 0
            || definition.Stats.Power != 0 || definition.Stats.Toughness != 0 || definition.Stats.Extra.Count != 0
            || pool.SpellEntryOf(definition.Id) is not null || pool.CostsEntryOf(definition.Id).Count != 0
            || pool.TargetsEntryOf(definition.Id).Count != 0 || pool.GetTargetSpecs(definition).Count != 0
            || MagicCardPool.StaticEffectsOf(definition).Count != 0
            || LandEntryRules.EntersTapped(definition) != (definition.Name == "Grand Coliseum")
            || pool.GetAbilities(definition) is not [ActivatedAbility free, ActivatedAbility pain]) return false;
        var fields = PrismaticPainlands.Fields(definition.OracleText); var offset = definition.Name == "Grand Coliseum" ? 1 : 0;
        return free.Id == definition.Id + ":tap_mana" && pain.Id == definition.Id + ":tap_pain_mana"
            && free.IsManaAbility && pain.IsManaAbility && free.CanActivateOnSelf && pain.CanActivateOnSelf
            && free.Activation.Count == 0 && pain.Activation.Count == 0 && free.Targets.Count == 0 && pain.Targets.Count == 0
            && free.Costs is [TapCost] && pain.Costs is [TapCost] && free.Text == fields[offset] && pain.Text == fields[offset + 1]
            && free.Effects is [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }]
            && pain.Effects is [PainManaEffect { Amount: 1 } effect] && effect.Damage == PrismaticPainlands.DamageFor(definition.Name)
            && effect.Choices.SequenceEqual(AddAnyManaEffect.AllColours);
    }
}
