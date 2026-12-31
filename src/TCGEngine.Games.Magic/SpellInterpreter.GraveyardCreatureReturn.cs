// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\AReturn target creature card from your graveyard to (?<destination>your hand|the battlefield)\."
        + @"(?<draw>(?:\s+|\s*\${1,2}\s*)Draw a card\.)?\z", RegexOptions.IgnoreCase)]
    private static partial Regex GraveyardCreatureReturnText();

    [GeneratedRegex(@"\AReturn target creature card\b", RegexOptions.IgnoreCase)]
    private static partial Regex GraveyardCreatureReturnStart();

    private static bool TryReadGraveyardCreatureReturn(CardDefinition definition, MagicMana.ManaCost? cost,
        out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!GraveyardCreatureReturnStart().IsMatch(text)) return false;
        var match = GraveyardCreatureReturnText().Match(text);
        // Own the complete subject: an unread restriction/tail must not become a battlefield bounce.
        // An Adventure face read through its selected-program contract (Alter Fate of Order of
        // Midnight) is one spell type plus its layout word.
        var adventure = definition.Types.Count == 2 && definition.Extra.ContainsKey(Adventure.SelectedKey)
            && definition.HasType("Adventure")
            && (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery));
        if ((definition.Types.Count != 1 && !adventure) || !match.Success) return true;
        var toBattlefield = match.Groups["destination"].Value.Equals("the battlefield", StringComparison.OrdinalIgnoreCase);
        if (toBattlefield && match.Groups["draw"].Success) return true;
        var effects = new List<IEffect> { toBattlefield
            ? new ReturnGraveyardCreatureToBattlefieldEffect()
            : new ReturnToHandEffect { ToController = true } };
        if (match.Groups["draw"].Success) effects.Add(new DrawCardsEffect(1));
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new ITargetSpec[] { MagicTargets.CreatureInGraveyard }, effects, definition.OracleText);
        return true;
    }
}
