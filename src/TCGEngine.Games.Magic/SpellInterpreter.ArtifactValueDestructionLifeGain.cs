// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ADestroy target artifact with mana value\b", RegexOptions.IgnoreCase)]
    private static partial Regex ArtifactValueDestructionLifeStart();
    [GeneratedRegex(@"\ADestroy target artifact with mana value 3 or less\. You gain 3 life\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex ArtifactValueDestructionLifeText();

    private static bool TryReadArtifactValueDestructionLifeGain(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!ArtifactValueDestructionLifeStart().IsMatch(text)) return false;
        if (!ArtifactValueDestructionLifeText().IsMatch(text) || definition.Types.Count != 1
            || !definition.HasType(MagicCardTypes.Sorcery) || !MagicPrintedManaCost.IsSupported(definition)
            || definition.PrintedManaCost != "{W}") return true;
        var target = new TargetSpec("target artifact with mana value 3 or less", (state, id) =>
        {
            var card = state.Cards.TryGet(id);
            if (card is null || card.Zone.Kind != ZoneKind.Battlefield || card.IsFaceDown) return false;
            var current = state.Cards.GetDefinition(id);
            return current.HasType(MagicCardTypes.Artifact) && current.ManaValue <= 3;
        });
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new[] { target }, new IEffect[] { new DestroyEffect(), new ChangeLifeEffect(3) }, definition.OracleText);
        return true;
    }
}
