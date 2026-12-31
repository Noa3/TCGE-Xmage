// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class AuraAttachment
{
    /// <summary>Whole two-field creature Aura text forbidding both attacks and blocks.</summary>
    public static AttackProhibitionEffect? ReadPacification(CardDefinition definition)
    {
        if (definition.HasType(MagicCardTypes.Creature) || CreatureEnchantTarget(definition) is null)
            return null;
        var fields = definition.OracleText.Split('$').Select(field => field.Trim()).ToArray();
        if (fields.Length != 2) return null;
        var restriction = fields.SingleOrDefault(field => string.Equals(field,
            "Enchanted creature can't attack or block.", StringComparison.OrdinalIgnoreCase));
        return restriction is null ? null : AttackProhibitionEffect.Read(restriction);
    }

    public static ICardAbility? ReadPacificationSpell(CardDefinition definition, MagicMana.ManaCost? cost = null, bool staticMetadata = false)
    {
        if (ReadPacification(definition) is not { } restriction) return null;
        // The standing restriction is consumed at declaration, never executed as a stack instruction.
        IEffect[] effects = staticMetadata ? new IEffect[] { restriction } : new IEffect[] { new AttachAuraEffect() };
        return new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new(definition.ManaValue, Array.Empty<MagicColors>())) },
            new ITargetSpec[] { MagicTargets.Creature }, effects, definition.OracleText);
    }
}
