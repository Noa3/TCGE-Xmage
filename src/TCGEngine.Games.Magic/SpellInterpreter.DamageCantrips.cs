// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\A\S+ damage to any target\.[\s$]+Draw\b", RegexOptions.IgnoreCase)]
    private static partial Regex DamageCantripStart();

    [GeneratedRegex(@"\A(?<amount>1|3) damage to any target\.[\s$]+Draw a card\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex DamageCantripText();

    private static bool TryReadDamageCantrip(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim(); var prefix = definition.Name + " deals ";
        if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        var program = text[prefix.Length..];
        if (!DamageCantripStart().IsMatch(program)) return false;
        var match = DamageCantripText().Match(program);
        // Own unknown quantities and tails rather than executing damage without the printed draw.
        if (!match.Success || definition.Types.Count != 1 || !MagicPrintedManaCost.IsSupported(definition)) return true;
        var amount = match.Groups["amount"].Value == "3" ? 3 : 1;
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new ITargetSpec[] { new DamageTargetSpec(creaturesOnly: true) }, new IEffect[] { new DamageTargetEffect(amount), new DrawCardsEffect(1) }, definition.OracleText);
        return true;
    }
}
