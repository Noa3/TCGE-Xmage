// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class OracleInterpreter
{
    // Flavor words (CR 207.2d, "Circle of Death — ") and ability words (CR 207.2c) name an ability without changing it.
    [GeneratedRegex(@"\A(?:<i>)?[A-Z][A-Za-z'\u2019 ]{2,30}(?:</i>)?\s*(?:\u2014|--|-|\uFFFD)\s*(?=When |Whenever |At |\{)", RegexOptions.CultureInvariant)]
    private static partial Regex DieRollFlavorWord();

    private static string DieRollFlavorless(string line) => DieRollFlavorWord().Replace(line.Trim(), string.Empty);

    /// <summary>
    /// A permanent's die-roll trigger or activation (CR 706.3b), read whole, or null. Only the cards in
    /// <see cref="MagicDieRolls.Cards"/> are read; every other die field stays unread.
    /// </summary>
    internal static ICardAbility? ReadDieRollAbility(XmageCard card, string line, int index) =>
        MagicDieRolls.IsImplemented(card.Name) && MagicCardTypes.IsPermanent(card.Types) ? ReadDieRollAbilityText(card, line, index) : null;

    /// <summary>
    /// The die-roll ability one field prints, without the card gate (the gates re-read through it). The head is read by the
    /// shared trigger and activation readers on its single-instruction twin ("&lt;head&gt;, draw a card."), every row by the
    /// trigger body reader; the twin's head, cost and conditions become the ability's.
    /// </summary>
    internal static ICardAbility? ReadDieRollAbilityText(XmageCard card, string line, int index)
    {
        if (MagicDieRolls.Read(DieRollFlavorless(line)) is not { Lead.Length: > 0 } program) return null;
        var rows = MagicDieRolls.ReadRows(program,
            row => MagicDieRolls.ReadAbilityRow(row, card.Name, card.Types, body => ExactTriggerBody.Read(body, card.Name)));
        if (rows is null) return null;
        var roll = new DieRollEffect(program.Sides, rows, card.Name);
        if (program.Join == ", " && (program.Lead.StartsWith("When ", StringComparison.Ordinal)
                || program.Lead.StartsWith("Whenever ", StringComparison.Ordinal) || program.Lead.StartsWith("At ", StringComparison.Ordinal)))
        {
            var synthetic = program.Lead + ", draw a card.";
            if ((ExactCompoundBody(card, ReadTrigger(card, synthetic, index)) ?? ExactTriggerFallback.Read(card, synthetic, index))
                is not TriggeredAbility { Targets.Count: 0, Costs.Count: 0, Effects: [DrawCardsEffect { Count: 1, Who: null }] } shape)
                return null;
            return new TriggeredAbility(shape.Id, shape.Name, shape.Trigger, shape.Costs, [], [roll], line.Trim(), shape.Conditions,
                shape.NeedsOnBattlefield, shape.Step);
        }
        if (program.Join == ": ")
        {
            if (ReadCostAbilityOnAnyPermanent(card, program.Lead + ": Draw a card.")
                is not ActivatedAbility { IsManaAbility: false, Targets.Count: 0, Effects: [DrawCardsEffect { Count: 1, Who: null }] } shape)
                return null;
            return new ActivatedAbility(shape.Id, shape.Name, shape.Costs, [], [roll], line.Trim(), shape.CanActivateOnSelf, shape.Activation);
        }
        return null;
    }

    /// <summary>The single-instruction twin a die-roll trigger is placed and collected through (like a modal trigger's).</summary>
    internal static TriggeredAbility? DieRollTriggerShape(TriggeredAbility ability) =>
        ability.Effects is [DieRollEffect] && MagicDieRolls.Read(DieRollFlavorless(ability.Text)) is { Join: ", " } program
            ? new TriggeredAbility(ability.Id, ability.Name, ability.Trigger, ability.Costs, [], [new DrawCardsEffect(1)],
                program.Lead + ", draw a card.", ability.Conditions, ability.NeedsOnBattlefield, ability.Step)
            : null;

    /// <summary>
    /// A die-roll trigger is supported when the card is an implemented die-roll card, the trigger's text is one of the
    /// definition's printed die fields, re-reading it gives the same die and rows, and its head (the twin) is a trigger the
    /// engine places.
    /// </summary>
    internal static bool SupportsDieRollTrigger(CardDefinition definition, TriggeredAbility ability)
    {
        if (!MagicDieRolls.IsImplemented(definition.Name) || ability is not { Targets.Count: 0, Effects: [DieRollEffect roll] }
            || !MagicDieRolls.DieFields(definition.OracleText).Contains(ability.Text.Trim(), StringComparer.Ordinal))
            return false;
        var card = new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText };
        return ReadDieRollAbilityText(card, ability.Text, 0) is TriggeredAbility { Effects: [DieRollEffect expected] } again
            && MagicDieRolls.Same(expected, roll) && again.Trigger == ability.Trigger && again.Step == ability.Step
            && again.NeedsOnBattlefield == ability.NeedsOnBattlefield && again.Conditions.Count == ability.Conditions.Count
            && again.Conditions.Zip(ability.Conditions).All(pair => pair.First.GetType() == pair.Second.GetType())
            && DieRollTriggerShape(ability) is { } shape && MagicRules.SupportsAutomaticTrigger(definition, shape);
    }
}
