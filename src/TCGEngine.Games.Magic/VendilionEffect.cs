// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When Vendilion Clique enters the battlefield, look at target player's hand. You may choose
/// a nonland card from it. If you do, that player reveals that card, puts it on the bottom
/// of their library, then draws a card.": the look is LookAtTargetPlayerHandEffect; the
/// choice is a trailing resolution question over the looked-at hand, then the reveal,
/// the bottoming and the draw.
/// </summary>
internal sealed class VendilionChooseEffect : ResolutionChoiceEffect
{
    private PlayerId _targetPlayer;

    public override string Id => "vendilion-choose";
    public override string Describe() => "choose a nonland card from that player's hand";
    internal override string Prompt(MatchState state, PlayerId controller) => "Choose a nonland card from that player's hand.";
    internal override int MinSelections(int options) => 0;
    internal override int MaxSelections(int options) => Math.Min(1, options);

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        _targetPlayer = resolution.PlayerTargets.Count > 0 ? resolution.PlayerTargets[0] : PlayerId.None;
        return Options(state, chooser, resolution.Source);
    }

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        if (!_targetPlayer.IsValid) return [];
        return
        [
            .. state.Zone(ZoneId.Of(ZoneKind.Hand, _targetPlayer)).Order
                .Where(id => !state.Cards.GetDefinition(id).HasType(MagicCardTypes.Land))
                .Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id)),
        ];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen] || !_targetPlayer.IsValid) return;
        var card = CardOf(chosen);
        if (state.Cards.TryGet(card) is not { } chosenCard) return;
        runtime.Log($"{_targetPlayer} reveals {state.Cards.GetDefinition(card).Name}.");
        var library = ZoneId.Of(ZoneKind.Library, chosenCard.Owner);
        runtime.MoveCard(card, library);
        var zone = state.Zone(library);
        zone.Remove(card);
        zone.InsertAtBottom(card);
        runtime.DrawCard(_targetPlayer, 1);
    }
}

internal static partial class VendilionTriggers
{
    [GeneratedRegex(@"\AWhen (?<who>.+?) enters the battlefield, look at target player's hand\. You may choose a nonland card from it\. If you do, that player reveals the chosen card, puts it on the bottom of their library, then draws a card\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    internal static TriggeredAbility? Read(XmageCard card, string text, string id)
    {
        if (Sentence().Match(text) is not { Success: true } match) return null;
        var who = match.Groups["who"].Value;
        if (who != card.Name && who != "this creature"
            && !(card.Name.Contains(',') && who == card.Name[..card.Name.IndexOf(',')])) return null;
        return new TriggeredAbility(id, $"When {who} enters the battlefield", TriggerType.OnEnterBattlefield, [],
            [new PlayerTargetSpec()], [new LookAtTargetPlayerHandEffect(), new VendilionChooseEffect()], text,
            [], needsOnBattlefield: false, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, NeedsOnBattlefield: false, Step.Length: 0,
            Targets: [PlayerTargetSpec], Effects: [LookAtTargetPlayerHandEffect, VendilionChooseEffect] }
        && Read(new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText }, ability.Text, ability.Id)
            is { } again && again.Text == ability.Text
        && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text);
}
