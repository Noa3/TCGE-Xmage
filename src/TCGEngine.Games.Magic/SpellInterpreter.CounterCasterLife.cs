// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\bCounter target [^.]*\.(?:\s|\$)*[^.]*\bgains?\b[^.]*\blife\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CounterCasterLifeClause();

    [GeneratedRegex(@"\ACounter target spell\.(?:\s|\$)+You gain (?<amount>3|5) life\.\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CounterCasterLifeText();

    [GeneratedRegex(@"\ACounter target spell unless its controller pays \{4\}\.(?:\s|\$)+You gain 4 life\.\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ConditionalCounterCasterLifeText();

    private static bool TryReadCounterCasterLife(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        // Own this clause anywhere: a legacy sentence walk must not keep only an earlier draw.
        if (!CounterCasterLifeClause().IsMatch(text)) return false;
        var match = CounterCasterLifeText().Match(text);
        var conditional = ConditionalCounterCasterLifeText().IsMatch(text);
        if ((!match.Success && !conditional) || definition.Types.Count != 1 || !definition.HasType(MagicCardTypes.Instant)
            || !MagicPrintedManaCost.IsSupported(definition)) return true;
        var gain = conditional ? 4 : match.Groups["amount"].Value == "3" ? 3 : 5;
        var printedCost = gain switch { 3 => "{W}{U}{U}", 4 => "{2}{W}{U}", _ => "{3}{W}{U}" };
        if (definition.PrintedManaCost != printedCost) return true;
        IEffect[] effects = conditional
            ? [new UnlessPaymentEffect(new UnlessPaymentCondition(PaymentPayer.TargetController, new StaticValue(4)), new CounterTargetSpellEffect(0)), new ChangeLifeEffect(4)]
            : [new CounterTargetSpellEffect(0), new ChangeLifeEffect(gain)];
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? (gain == 3
                ? new MagicMana.ManaCost(0, [MagicColors.White, MagicColors.Blue, MagicColors.Blue])
                : new MagicMana.ManaCost(conditional ? 2 : 3, [MagicColors.White, MagicColors.Blue])))],
            [new StackTargetSpec("target spell", (_, entry) => entry.Kind == StackItemKind.Spell)],
            effects, definition.OracleText);
        return true;
    }
}
