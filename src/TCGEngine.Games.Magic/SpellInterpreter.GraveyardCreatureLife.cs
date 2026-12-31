// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\AYou gain life equal to the number of creature cards in\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GraveyardCreatureLifePrefix();

    [GeneratedRegex(@"\bYou gain life equal to the number of creature cards in\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UnimplementedGraveyardCreatureLifeClause();

    private static bool TryReadGraveyardCreatureLife(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!GraveyardCreatureLifePrefix().IsMatch(text)) return false;
        // Own the complete program so unsupported subjects or later instructions cannot be lost.
        if (definition.Types.Count != 1 || !MagicPrintedManaCost.IsSupported(definition)) return true;
        IDynamicValue? value = (text.ToLowerInvariant(), definition.PrintedManaCost, definition.HasType(MagicCardTypes.Instant)) switch {
            ("you gain life equal to the number of creature cards in your graveyard.", "{G}", true) => new CountCreatureCardsInYourGraveyard(),
            ("you gain life equal to the number of creature cards in all graveyards.", "{2}{G}{G}", false) => new CountCreatureCardsInAllGraveyards(),
            _ => null,
        };
        if (value is not null)
            ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
                new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
                Array.Empty<ITargetSpec>(), new IEffect[] { new ChangeLifeEffect(value) }, definition.OracleText);
        return true;
    }
}
