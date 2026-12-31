// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whether the casting rules can represent every printed mana symbol.</summary>
public static class MagicPrintedManaCost
{
    public static bool IsSupported(CardDefinition definition)
    {
        // Lands are played, not cast. Null preserves legacy definitions whose costs are
        // declared through the existing generic/colored fields instead of printed text.
        if (definition.HasType(MagicCardTypes.Land) || definition.PrintedManaCost is null)
            return true;
        // A recognized variable cost must have a matching executable recipe; never drop X generally.
        if (VariableDamageSpellRecipe.Matches(definition) || VariableEntryCreatureRecipe.Matches(definition)
            || BraingeyserRecipe.Matches(definition) || StreamOfLifeRecipe.Matches(definition)
            || HowlFromBeyondRecipe.Matches(definition) || SpellBlastRecipe.Matches(definition)
            || AnnouncedXSpell.Matches(definition) || PowerSinkRecipe.Matches(definition) || CounterUnlessPayRecipe.Matches(definition) || CullingRitualRecipe.Matches(definition) || PullFromTomorrowRecipe.Matches(definition) || MindTwistRecipe.Matches(definition) || MartialCoupRecipe.Matches(definition) || DamnablePactRecipe.Matches(definition) || ExsanguinateRecipe.Matches(definition) || DebtToTheDeathlessRecipe.Matches(definition) || TormentOfHailfireRecipe.Matches(definition) || WhiteSunsZenithRecipe.Matches(definition) || DecreeOfJusticeRecipe.Matches(definition) || EmptyThePitsRecipe.Matches(definition) || HeliodStatics.Matches(definition) || ShoalCast.IsShoal(definition)
            || BattleAtTheBridgeRecipe.Matches(definition) || CurseOfTheSwineRecipe.Matches(definition) || CometStormRecipe.Matches(definition) || DividedXRecipe.Matches(definition) || GazeOfGraniteRecipe.Matches(definition) || XManaValueSpells.Matches(definition) || DetonateRecipe.Matches(definition) || BlackSunsZenithRecipe.Matches(definition) || ConflagrateRecipe.Matches(definition) || VolcanicEruptionRecipe.Matches(definition) || RecallRecipe.Matches(definition)) return true;

        var printed = definition.PrintedManaCost;
        // An absent printed cost is not {0} (CR 118.6). Alternative costs are not modeled here.
        if (printed.Length == 0)
            return false;

        long total = 0;
        for (var offset = 0; offset < printed.Length;)
        {
            if (printed[offset] != '{')
                return false;
            var end = printed.IndexOf('}', offset + 1);
            if (end <= offset + 1)
                return false;
            var symbol = printed.AsSpan(offset + 1, end - offset - 1);
            if (symbol.Length == 1 && char.ToUpperInvariant(symbol[0]) is 'W' or 'U' or 'B' or 'R' or 'G' or 'C' or 'S')
                total++;
            else if ((symbol.Length == 1 || symbol[0] != '0')
                && int.TryParse(symbol, NumberStyles.None, CultureInfo.InvariantCulture, out var amount))
                total += amount;
            // Phyrexian "{BP}": one mana of its colour or 2 life, announced per symbol (PhyrexianMana).
            else if (symbol.Length == 2 && symbol[1] is 'P' or 'p'
                && char.ToUpperInvariant(symbol[0]) is 'W' or 'U' or 'B' or 'R' or 'G')
                total++;
            // Two-color and monocolored hybrid symbols are announced as a split (HybridMana, CR 107.4e).
            else if (HybridMana.IsSymbol(symbol))
                total += 2;
            else
                // Hybrid/Phyrexian choices and X cannot be flattened into generic mana or
                // silently discarded (CR 107.4e/f/h, 601.2b/h). Snow {S} is a real symbol the
                // payment system spends from snow pools (MagicMana.ManaCost.Snow).
                return false;

            if (total > int.MaxValue)
                return false;
            offset = end + 1;
        }
        return true;
    }
}
