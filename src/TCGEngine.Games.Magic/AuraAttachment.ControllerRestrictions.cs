// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class AuraAttachment
{
    /// <summary>Whole creature Aura with controller-relative attack and block restrictions.</summary>
    public static ICardAbility? ReadControllerRestrictionsSpell(CardDefinition definition, MagicMana.ManaCost? cost = null, bool staticMetadata = false)
    {
        if (definition.HasType(MagicCardTypes.Creature) || CreatureEnchantTarget(definition) is null) return null;
        var fields = definition.OracleText.Split('$').Select(field => field.Trim()).ToArray();
        if (fields.Length != 3 || !fields.Any(field => string.Equals(field,
                "Enchanted creature can't block creatures you control.", StringComparison.OrdinalIgnoreCase))) return null;
        var attack = fields.SingleOrDefault(field => string.Equals(field,
                "Enchanted creature can't attack you or a planeswalker you control.", StringComparison.OrdinalIgnoreCase)
            || string.Equals(field, "Enchanted creature can't attack you or planeswalkers you control.", StringComparison.OrdinalIgnoreCase));
        if (attack is null || AttackProhibitionEffect.Read(attack) is not { } restriction) return null;
        IEffect[] effects = staticMetadata
            ? new IEffect[] { restriction, new AuraControllerBlockRestriction() }
            : new IEffect[] { new AttachAuraEffect() };
        return new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new(definition.ManaValue, Array.Empty<MagicColors>())) },
            new ITargetSpec[] { MagicTargets.Creature }, effects, definition.OracleText);
    }
}

/// <summary>Live static metadata; the source's current controller owns the protected attacking creatures.</summary>
public sealed class AuraControllerBlockRestriction : IEffect
{
    public string Id => "aura:cannot-block-controller-creatures";
    public string Describe() => "can't block creatures controlled by this Aura's controller";

    public bool MayBlock(MatchState state, CardInstanceId source, CardInstanceId blocker, CardInstanceId attacker)
    {
        var aura = state.Cards.TryGet(source);
        return aura is not { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false } || aura.AttachedTo != blocker
            || state.Cards.Get(attacker).Controller != aura.Controller;
    }
}
