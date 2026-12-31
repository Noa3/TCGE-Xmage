// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\bdamage to target\b[^.$]*\band you gain\b[^.$]*\blife\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TargetDamageFixedLifeClause();

    [GeneratedRegex(@"\A(?<amount>2|3) damage to target creature and you gain \k<amount> life\.\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CreatureDamageFixedLifeText();

    private static bool TryReadCreatureDamageFixedLife(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        if (!TargetDamageFixedLifeClause().IsMatch(text)) return false;
        var prefix = definition.Name + " deals ";
        // Own the compound clause even after an earlier sentence; never retain only damage or draw.
        if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            // The clause also appears inside a permanent's triggered text ("Whenever this creature
            // mutates, it deals 4 damage ... and you gain 4 life"). Claiming that card would delete an
            // otherwise valid cast registration, so only spell cards own an unbounded clause here.
            return definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery);
        }
        var match = CreatureDamageFixedLifeText().Match(text[prefix.Length..]);
        if (!match.Success || definition.Types.Count != 1 || !MagicPrintedManaCost.IsSupported(definition)) return true;
        var amount = match.Groups["amount"].Value == "3" ? 3 : 2;
        var doubleBlack = amount == 2 && definition.PrintedManaCost == "{B}{B}"
            && (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery));
        var genericBlack = amount == 2 && definition.PrintedManaCost == "{2}{B}" && definition.HasType(MagicCardTypes.Instant);
        var extraction = amount == 3 && definition.PrintedManaCost == "{1}{B}{B}" && definition.HasType(MagicCardTypes.Instant);
        if (!doubleBlack && !genericBlack && !extraction) return true;
        var domain = new DamageTargetSpec(creaturesOnly: true);
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? (genericBlack ? new MagicMana.ManaCost(2, [MagicColors.Black]) : new MagicMana.ManaCost(extraction ? 1 : 0, [MagicColors.Black, MagicColors.Black])))],
            [new TargetSpec("target creature", (state, chooser, id) => domain.IsLegalPermanentTarget(state, id, chooser))],
            [new DamageTargetEffect(amount), new ChangeLifeEffect(amount)], definition.OracleText);
        return true;
    }
}
