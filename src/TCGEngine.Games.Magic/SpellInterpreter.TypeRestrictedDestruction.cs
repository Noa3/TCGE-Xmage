// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ADestroy target (?<subject>nonartifact creature|nonblack creature|black creature|green or white creature|non-Elf creature|non-Spirit creature|Human creature|Spirit)\.(?<gain> You gain 3 life\.)?\z", RegexOptions.IgnoreCase)]
    private static partial Regex TypeRestrictedDestructionText();

    [GeneratedRegex(@"\ADestroy target (?:nonartifact creature|nonblack creature|black creature|green or white creature|non-Elf creature|non-Spirit creature|Human creature|Spirit)\b", RegexOptions.IgnoreCase)]
    private static partial Regex TypeRestrictedDestructionStart();

    private static bool TryReadTypeRestrictedDestruction(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!TypeRestrictedDestructionStart().IsMatch(text)) return false;
        var match = TypeRestrictedDestructionText().Match(text);
        // Retain the actual Arcane/Kindred subtype metadata without admitting Adventure halves
        // or treating arbitrary extra card types as a complete spell.
        var types = definition.Types;
        var plain = types.Count == 1;
        var arcane = types.SequenceEqual(new[] { MagicCardTypes.Instant, "Arcane" });
        var kindredElf = types.SequenceEqual(new[] { "Tribal", MagicCardTypes.Instant, "Elf" })
            || types.SequenceEqual(new[] { "Kindred", MagicCardTypes.Instant, "Elf" });
        if (!match.Success || (!plain && !arcane && !kindredElf)) return true;

        var subject = match.Groups["subject"].Value.ToLowerInvariant();
        if (subject is "black creature" or "green or white creature"
            && (!plain || !MagicPrintedManaCost.IsSupported(definition) || definition.PrintedManaCost != "{B}"
                || (subject == "black creature" ? !definition.HasType(MagicCardTypes.Instant) : !definition.HasType(MagicCardTypes.Sorcery)))) return true;
        if (subject == "nonblack creature" && (!plain || !MagicPrintedManaCost.IsSupported(definition))) return true;
        var gainsLife = match.Groups["gain"].Success;
        if (gainsLife && (subject != "nonblack creature" || !plain || !definition.HasType(MagicCardTypes.Sorcery)
            || definition.PrintedManaCost != "{4}{B}{B}")) return true;
        var target = new TargetSpec($"target {subject}", (state, id) =>
        {
            var card = state.Cards.TryGet(id);
            if (card is null || card.Zone.Kind != ZoneKind.Battlefield) return false;
            var current = state.Cards.GetDefinition(id);
            var creature = card.IsFaceDown || current.HasType(MagicCardTypes.Creature);
            bool HasSubtype(string type) => CountSubtypePermanents.MatchesSubtype(card, current, type, state);
            return subject switch
            {
                "nonartifact creature" => creature && (card.IsFaceDown || !current.HasType(MagicCardTypes.Artifact)),
                "nonblack creature" => creature && (card.IsFaceDown || !MagicRules.HasCurrentColor(state, id, "black")),
                "black creature" => creature && !card.IsFaceDown && MagicRules.HasCurrentColor(state, id, "black"),
                "green or white creature" => creature && !card.IsFaceDown && (MagicRules.HasCurrentColor(state, id, "green") || MagicRules.HasCurrentColor(state, id, "white")),
                "non-elf creature" => creature && !HasSubtype("Elf"),
                "non-spirit creature" => creature && !HasSubtype("Spirit"),
                "human creature" => creature && HasSubtype("Human"),
                // CR 109.2/205.3m: "Spirit" alone also admits a Kindred noncreature permanent.
                "spirit" => HasSubtype("Spirit"),
                _ => false,
            };
        });
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new[] { target }, gainsLife ? new IEffect[] { new DestroyEffect(), new ChangeLifeEffect(3) }
                : new IEffect[] { new DestroyEffect() }, definition.OracleText);
        return true;
    }
}
