// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ATarget player gains \d+ life(?:\.(?:\s|\$)*Draw\b| and draws\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TargetLifeDrawPrefix();

    [GeneratedRegex(@"\ATarget player gains 4 life\.(?:\s|\$)+Draw a card\.\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TargetLifeCasterDrawText();

    private static bool TryReadTargetLifeDraw(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        if (!TargetLifeDrawPrefix().IsMatch(text)) return false;
        if (definition.Types.Count != 1 || !definition.HasType(MagicCardTypes.Sorcery) || !MagicPrintedManaCost.IsSupported(definition)) return true;
        var casterDraws = definition.PrintedManaCost == "{2}{W}" && TargetLifeCasterDrawText().IsMatch(text);
        var targetDraws = definition.PrintedManaCost == "{4}{W}{U}"
            && text.Equals("Target player gains 7 life and draws two cards.", StringComparison.OrdinalIgnoreCase);
        if (!casterDraws && !targetDraws) return true;
        // A separate Draw sentence instructs the caster; the shared 'target player' subject does not.
        IEffect[] effects = casterDraws
            ? [new GainLifeTargetPlayerEffect(4), new DrawCardsEffect(1)]
            : [new GainLifeTargetPlayerEffect(7), new DrawTargetPlayerEffect(2)];
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, []))],
            [new PlayerTargetSpec()], effects, definition.OracleText);
        return true;
    }
}
