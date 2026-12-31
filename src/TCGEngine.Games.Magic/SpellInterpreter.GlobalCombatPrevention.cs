// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\AYou gain \d+ life for each creature on the battlefield\b", RegexOptions.IgnoreCase)]
    private static partial Regex BattlefieldCreatureLifeStart();

    private static bool TryReadGlobalCombatPrevention(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!text.StartsWith("Prevent all combat damage", StringComparison.OrdinalIgnoreCase)
            && !BattlefieldCreatureLifeStart().IsMatch(text)) return false;
        var gainForAttackers = string.Equals(text, "Prevent all combat damage that would be dealt this turn. You gain 1 life for each attacking creature.", StringComparison.OrdinalIgnoreCase);
        var gainForCreatures = string.Equals(text, "You gain 1 life for each creature on the battlefield. Prevent all combat damage that would be dealt this turn.", StringComparison.OrdinalIgnoreCase);
        if ((!gainForAttackers && !gainForCreatures && !string.Equals(text, "Prevent all combat damage that would be dealt this turn.", StringComparison.OrdinalIgnoreCase))
            || definition.Types.Count != 1 || !definition.HasType(MagicCardTypes.Instant)
            || !MagicPrintedManaCost.IsSupported(definition)
            || (gainForCreatures ? definition.PrintedManaCost != "{3}{G}"
                : gainForAttackers ? definition.PrintedManaCost != "{1}{G}"
                : definition.PrintedManaCost is not ("{G}" or "{B}" or "{W}" or "{1}{G}"))) return true;
        var effects = new List<IEffect>();
        if (gainForCreatures) effects.Add(new ChangeLifeEffect(new CountBattlefieldCreatures()));
        effects.Add(new PreventAllCombatDamageUntilEndOfTurnEffect());
        if (gainForAttackers) effects.Add(new ChangeLifeEffect(new CountAttackingCreatures()));
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, []))], [],
            effects, definition.OracleText);
        return true;
    }
}
