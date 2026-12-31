// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Which kind of spell a "Whenever you cast a ... spell" sentence watches.</summary>
public enum CastSpellKind { Noncreature, Creature, Artifact, Enchantment, InstantOrSorcery, AuraEquipmentOrVehicle }

/// <summary>
/// The kind of the spell that was just cast, read from the event's spell on the stack (CR 603.2, 205).
/// Unlike <see cref="SpellCastCondition"/> it counts nothing: "whenever you cast a noncreature spell" fires for every one.
/// </summary>
public sealed partial record CastSpellKindCondition(CastSpellKind Kind) : IEventAwareCondition
{
    // "cast or copy" (Magecraft): this engine creates no spell copies, so the cast event is every event the sentence names.
    [GeneratedRegex(@"\AWhenever you cast(?: or copy)? an? (?<kind>noncreature|creature|artifact|enchantment|instant or sorcery|Aura, Equipment, or Vehicle) spell, ",
        RegexOptions.CultureInvariant)]
    private static partial Regex Header();

    /// <summary>The kind the exact sentence head names, or null for any other head.</summary>
    public static CastSpellKind? KindOf(string sentence) => Header().Match(AbilityWords.Strip(sentence.Trim())) is { Success: true } match
        ? match.Groups["kind"].Value switch
        {
            "noncreature" => CastSpellKind.Noncreature, "creature" => CastSpellKind.Creature, "artifact" => CastSpellKind.Artifact,
            "enchantment" => CastSpellKind.Enchantment, "instant or sorcery" => CastSpellKind.InstantOrSorcery,
            "Aura, Equipment, or Vehicle" => CastSpellKind.AuraEquipmentOrVehicle,
            _ => null,
        }
        : null;

    public bool IsMet(EffectContext ctx) => false;

    public string Describe() => Kind switch
    {
        CastSpellKind.InstantOrSorcery => "an instant or sorcery spell",
        CastSpellKind.AuraEquipmentOrVehicle => "an Aura, Equipment, or Vehicle spell",
        _ => "a " + Kind.ToString().ToLowerInvariant() + " spell",
    };

    public bool IsMetFor(EffectContext ctx, IReadOnlyList<CardInstanceId> ereignis)
    {
        if (ereignis is not [var spell] || ctx.State.Cards.TryGet(spell) is not { Zone.Kind: ZoneKind.Stack }) return false;
        bool Has(string type) => MagicRules.HasCurrentType(ctx.State, spell, type);
        return Kind switch
        {
            CastSpellKind.Noncreature => !Has(MagicCardTypes.Creature),
            CastSpellKind.Creature => Has(MagicCardTypes.Creature),
            CastSpellKind.Artifact => Has(MagicCardTypes.Artifact),
            CastSpellKind.Enchantment => Has(MagicCardTypes.Enchantment),
            CastSpellKind.AuraEquipmentOrVehicle => Has("Aura") || Has("Equipment") || Has("Vehicle"),
            _ => Has(MagicCardTypes.Instant) || Has(MagicCardTypes.Sorcery),
        };
    }
}
