// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\AYou gain life equal to the number of creatures on the battlefield\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BattlefieldTypeCountLifePrefix();

    [GeneratedRegex(@"\bYou gain life equal to the number of creatures on the battlefield\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UnimplementedBattlefieldTypeCountLifeClause();

    private static bool TryReadBattlefieldTypeCountLife(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!BattlefieldTypeCountLifePrefix().IsMatch(text)) return false;
        if (definition.Types.Count != 1 || !definition.HasType(MagicCardTypes.Instant)
            || definition.PrintedManaCost != "{3}{W}" || !MagicPrintedManaCost.IsSupported(definition)
            || !text.Equals("You gain life equal to the number of creatures on the battlefield plus the number of artifacts on the battlefield.", StringComparison.OrdinalIgnoreCase)) return true;
        // Independent counts intentionally include an artifact creature twice, unlike a type union.
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, []))], [],
            [new ChangeLifeEffect(new SumValue(new CountBattlefieldCreatures(), new CountBattlefieldArtifacts()))], definition.OracleText);
        return true;
    }
}
