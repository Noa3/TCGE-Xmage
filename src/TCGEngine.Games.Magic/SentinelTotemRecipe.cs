// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Exile the activating permanent, with no selected cost card.</summary>
internal sealed record ExileSourceActivationCost : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => "exile this permanent";
}

internal static class SentinelTotemRecipe
{
    internal const string Name = "Sentinel Totem";
    private const string Id = "sentinel-totem|ixalan";
    private const string EntrySuffix = ":event0";
    private const string SweepSuffix = ":exile_source_sweep_graveyards";
    private const string ScryReminder = " (Look at the top card of your library. You may put that card on the bottom.)";
    private const string OldSweep = "Exile Sentinel Totem: Exile all cards from all graveyards.";

    private static bool MatchesText(string text, out string[] fields)
    {
        fields = text.Split('$', StringSplitOptions.TrimEntries);
        return fields is [
            "When Sentinel Totem enters the battlefield, scry 1." or "When this artifact enters, scry 1." + ScryReminder,
            "{T}, " + OldSweep or "{tap}, " + OldSweep or "{T}, Exile this artifact: Exile all graveyards."];
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Name != Name || card.Id != Id || card.SetName != "Ixalan" || card.CollectorNumber != "245"
            || card.Types is not [MagicCardTypes.Artifact] || card.ManaCost != "{1}"
            || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !MatchesText(card.OracleText, out var fields)) return new([], [card.OracleText], []);
        return new([
            new TriggeredAbility(Id + EntrySuffix, fields[0][..fields[0].IndexOf(',')], TriggerType.OnEnterBattlefield,
                [], [], [new EntryScryEffect(1)], fields[0]),
            new ActivatedAbility(Id + SweepSuffix, "Exile all graveyards", [new TapCost(), new ExileSourceActivationCost()],
                [], [new ExileAllGraveyardsEffect()], fields[1])], [], []);
    }

    private static bool Matches(CardDefinition card, out string[] fields) => MatchesText(card.OracleText, out fields)
        && card.Name == Name && card.Id == Id && card.SetCode == "Ixalan" && card.CollectorNumber == "245"
        && card.Types is [MagicCardTypes.Artifact] && card.PrintedManaCost == "{1}" && card.ManaValue == 1
        && card.ManaColors.Count == 0 && card.RulesText == card.OracleText && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 };

    internal static bool SupportsScry(CardDefinition card, TriggeredAbility ability) => Matches(card, out var fields)
        && ability.Id == Id + EntrySuffix && ability.Name == fields[0][..fields[0].IndexOf(',')] && ability.Text == fields[0]
        && ability.Trigger == TriggerType.OnEnterBattlefield && ability.NeedsOnBattlefield && ability.Step.Length == 0
        && ability.Conditions.Count == 0 && ability.Costs.Count == 0 && ability.Targets.Count == 0
        && ability.Effects is [EntryScryEffect { Count: 1, ForActivation: false }];

    internal static bool SupportsSweep(CardDefinition card, ICardAbility ability) => Matches(card, out var fields)
        && ability.Id == Id + SweepSuffix && ability.Text == fields[1]
        && ability is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Costs: [TapCost, ExileSourceActivationCost], Targets.Count: 0, Effects: [ExileAllGraveyardsEffect] };

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card, out _)
        && pool.GetManaCost(card) is { Value: 1, Colors.Count: 0 }
        && card.Costs is [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }]
        && pool.CostsEntryOf(card.Id) is [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }]
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && pool.SpellEntryOf(card.Id) is null && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetAbilities(card) is [TriggeredAbility scry, ActivatedAbility sweep]
        && SupportsScry(card, scry) && SupportsSweep(card, sweep);
}
