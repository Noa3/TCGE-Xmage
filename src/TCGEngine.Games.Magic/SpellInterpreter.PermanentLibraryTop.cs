// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\APut target (?<subject>nonland permanent|permanent|land|artifact or enchantment|creature or land) on ", RegexOptions.IgnoreCase)]
    private static partial Regex PermanentLibraryTopStart();

    private static bool TryReadPermanentLibraryTop(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim(); var match = PermanentLibraryTopStart().Match(text);
        if (!match.Success) return false;
        var subject = match.Groups["subject"].Value.ToLowerInvariant();
        // Arcane is retained as a spell subtype, not an alternative mode or an extra instruction.
        if (!(definition.Types.Count == 1 || definition.Types.Count == 2 && definition.HasType("Arcane"))
            || !MagicPrintedManaCost.IsSupported(definition)
            || !text.Equals($"Put target {subject} on top of its owner's library.", StringComparison.OrdinalIgnoreCase)) return true;
        var target = new TargetSpec("target " + subject, (state, id) =>
        {
            if (state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield }) return false;
            return subject switch
            {
                "permanent" => true,
                "nonland permanent" => !MagicRules.HasCurrentType(state, id, MagicCardTypes.Land),
                "land" => MagicRules.HasCurrentType(state, id, MagicCardTypes.Land),
                "artifact or enchantment" => MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact)
                    || MagicRules.HasCurrentType(state, id, MagicCardTypes.Enchantment),
                "creature or land" => MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
                    || MagicRules.HasCurrentType(state, id, MagicCardTypes.Land),
                _ => false,
            };
        });
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new[] { target }, new IEffect[] { new PutPermanentOnOwnersLibraryEffect() }, definition.OracleText);
        return true;
    }
}
