// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever you roll one or more dice, ..." (CR 706.2): collected by MagicRules.OnDiceRolled for the
/// permanents of the player who rolled, once per roll event. Also the dice replacement printed on
/// Barbarian Class: "If you would roll one or more dice, instead roll that many dice plus one and
/// ignore the lowest roll." - read from the definition by MagicDieRolls.Roll, which is where every
/// die in the engine is rolled for a player.
/// </summary>
internal static partial class DiceRollTriggers
{
    internal const string Head = "Whenever you roll one or more dice, ";

    /// <summary>The replacement line itself, wherever it is printed.</summary>
    internal static bool IsReplacementLine(string line) =>
        line.Trim().Equals("If you would roll one or more dice, instead roll that many dice plus one and ignore the lowest roll.",
            StringComparison.Ordinal);

    /// <summary>Whether any face-up permanent the player controls prints the dice replacement.</summary>
    internal static bool ReplacementApplies(MatchState state, PlayerId player) =>
        state.Battlefields.Any(card => card.Controller == player && !card.IsFaceDown
            && state.Cards.GetDefinition(card.Id).OracleText.Split('$').Any(IsReplacementLine));

    internal static TriggeredAbility? Read(XmageCard card, string text, int index)
    {
        if (!text.StartsWith(Head, StringComparison.Ordinal)) return null;
        var body = text[Head.Length..];
        var id = $"{card.Id}:event{index}";
        var name = Head.TrimEnd(' ', ',');
        if (ExactTriggerBody.Read(body, card.Name) is { Count: > 0 } effects && !ExactTriggerBody.HasUnanswerableScry(effects))
            return new TriggeredAbility(id, name, TriggerType.OnDiceRolled, [], [], effects, text, [],
                needsOnBattlefield: true, step: "");
        if (TargetedTriggerBody.Read(body, card.Name, another: true) is { } targeted)
            return TargetedTriggerBody.Expand(new TriggeredAbility(id, name, TriggerType.OnDiceRolled, [], [], [targeted], text,
                [], needsOnBattlefield: true, step: ""));
        return null;
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        if (ability is not { Trigger: TriggerType.OnDiceRolled, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0 }
            || !ability.Text.StartsWith(Head, StringComparison.Ordinal)) return false;
        return ability.Targets.Count == 0
            ? ability.Conditions.Count == 0
                && ExactTriggerBody.Matches(ability.Text[Head.Length..], definition.Name, ability.Effects)
                && !ExactTriggerBody.HasUnanswerableScry(ability.Effects)
            : TargetedTriggerBody.Supports(definition, ability);
    }
}
