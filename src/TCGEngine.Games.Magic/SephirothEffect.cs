// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You may sacrifice any number of other creatures. If you do, draw that many cards."
/// (Sephiroth, One-Winged Angel's attack trigger): choose any number of your other creatures
/// on resolution, sacrifice them together, then draw that many.
/// </summary>
internal sealed class SacrificeAnyNumberDrawEffect : ResolutionChoiceEffect
{
    public override string Id => "sacrifice-any-number-draw";
    public override string Describe() => "sacrifice any number of other creatures; draw that many cards";
    internal override string Prompt(MatchState state, PlayerId controller) => "Sacrifice any number of other creatures.";
    internal override int MinSelections(int options) => 0;
    internal override int MaxSelections(int options) => options;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        [.. state.Battlefields
            .Where(card => card.Controller == controller && card.Id != source
                && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption($"card:{card.Id.Value}", state.Cards.GetDefinition(card.Id).Name, card.Id))];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected.Count > 0) Sacrifices.Together(runtime, selected.Select(CardOf).ToArray());
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) => [new DrawCardsEffect(selected.Count)];
}

internal static partial class SephirothBackTriggers
{
    [GeneratedRegex(@"\AWhenever (?<who>.+?) attacks, you may sacrifice any number of other creatures\. If you do, draw that many cards\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    internal static TriggeredAbility? Read(XmageCard card, string text, string id)
    {
        if (Sentence().Match(text) is not { Success: true } match) return null;
        var who = match.Groups["who"].Value;
        if (who != card.Name && who != "this creature"
            && !(card.Name.Contains(',') && who == card.Name[..card.Name.IndexOf(',')])) return null;
        return new TriggeredAbility(id, $"Whenever {who} attacks", TriggerType.OnAttacks, [], [],
            [new SacrificeAnyNumberDrawEffect()], text, [new BattleCryRecipe.SelfDeclaredAttackCondition()],
            needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnAttacks, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [BattleCryRecipe.SelfDeclaredAttackCondition], Effects: [SacrificeAnyNumberDrawEffect] }
        && Read(new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText }, ability.Text, ability.Id)
            is { } again && again.Text == ability.Text
        && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text);
}
