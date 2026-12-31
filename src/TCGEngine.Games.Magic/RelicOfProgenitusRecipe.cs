// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class RelicOfProgenitusRecipe
{
    internal const string Name = "Relic of Progenitus";
    private const string ChoiceSuffix = ":tap_target_exiles_from_graveyard";
    private const string SweepSuffix = ":exile_source_sweep_graveyards_draw";
    private const string ChoiceText = ": Target player exiles a card from their graveyard.";
    private const string SweepText = "{1}, Exile Relic of Progenitus: ";

    private static bool Printing(string id, string? set, string? number) => (id, set, number) is
        (("relic-of-progenitus|modern-masters", "Modern Masters", "213")
        or ("relic-of-progenitus|planechase", "Planechase", "124")
        or ("relic-of-progenitus|shards-of-alara", "Shards of Alara", "218")
        or ("relic-of-progenitus|eternal-masters", "Eternal Masters", "231")
        or ("relic-of-progenitus|the-brothers-war-commander", "The Brothers' War Commander", "157"));

    private static bool Text(string text, out string[] fields)
    {
        fields = text.Split('$');
        return fields is ["{T}" + ChoiceText or "{tap}" + ChoiceText,
            SweepText + "Exile all cards from all graveyards. Draw a card." or SweepText + "Exile all graveyards. Draw a card."];
    }

    internal static OracleInterpreter.Result Read(XmageCard card) => card.Name == Name
        && Printing(card.Id, card.SetName, card.CollectorNumber) && card.Types is [MagicCardTypes.Artifact]
        && card.ManaCost == "{1}" && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        && Text(card.OracleText, out var fields)
        ? new([
            new ActivatedAbility(card.Id + ChoiceSuffix, "Target player exiles a card from their graveyard",
                [new TapCost()], [new PlayerTargetSpec()], [new RelicGraveyardChoiceEffect()], fields[0]),
            new ActivatedAbility(card.Id + SweepSuffix, "Exile all graveyards and draw a card",
                [new MagicManaCost(new MagicMana.ManaCost(1, [])), new ExileSourceActivationCost()], [],
                [new ExileAllGraveyardsEffect(), new DrawCardsEffect(1)], fields[1]),
        ], [], [])
        : new([], [card.OracleText], []);

    private static bool Matches(CardDefinition card, out string[] fields) => Text(card.OracleText, out fields)
        && card.Name == Name && Printing(card.Id, card.SetCode, card.CollectorNumber)
        && card.Types is [MagicCardTypes.Artifact] && card.PrintedManaCost == "{1}" && card.ManaValue == 1
        && card.ManaColors.Count == 0 && card.RulesText == card.OracleText && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 };

    internal static bool IsChoice(ICardAbility ability) => ability.Id.StartsWith("relic-of-progenitus|", StringComparison.Ordinal)
        && ability.Id.EndsWith(ChoiceSuffix, StringComparison.Ordinal)
        && ability is ActivatedAbility { CanActivateOnSelf: true, IsManaAbility: false, Activation.Count: 0,
            Costs: [TapCost], Targets: [PlayerTargetSpec { OpponentsOnly: false }], Effects: [RelicGraveyardChoiceEffect] };

    internal static bool IsSweep(ICardAbility ability) => ability.Id.StartsWith("relic-of-progenitus|", StringComparison.Ordinal)
        && ability.Id.EndsWith(SweepSuffix, StringComparison.Ordinal)
        && ability is ActivatedAbility { CanActivateOnSelf: true, IsManaAbility: false, Activation.Count: 0, Targets.Count: 0,
            Costs: [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }, ExileSourceActivationCost],
            Effects: [ExileAllGraveyardsEffect, DrawCardsEffect { Count: 1, Who: null }] };

    internal static bool SupportsChoice(CardDefinition card, ICardAbility ability) => Matches(card, out var fields)
        && ability.Id == card.Id + ChoiceSuffix && ability.Text == fields[0] && IsChoice(ability);

    internal static bool SupportsSweep(CardDefinition card, ICardAbility ability) => Matches(card, out var fields)
        && ability.Id == card.Id + SweepSuffix && ability.Text == fields[1] && IsSweep(ability);

    internal static string? DefinitionId(ICardAbility ability) => IsChoice(ability) ? ability.Id[..^ChoiceSuffix.Length]
        : IsSweep(ability) ? ability.Id[..^SweepSuffix.Length] : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card, out _)
        && pool.GetManaCost(card) is { Value: 1, Colors.Count: 0 }
        && card.Costs is [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }]
        && pool.CostsEntryOf(card.Id) is [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }]
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && pool.SpellEntryOf(card.Id) is null && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetAbilities(card) is [ActivatedAbility choice, ActivatedAbility sweep]
        && SupportsChoice(card, choice) && SupportsSweep(card, sweep);
}

internal sealed class RelicGraveyardChoiceEffect : EffectComponent
{
    public override string Id => "target-player-exiles-own-graveyard-card";
    public override string Describe() => "target player exiles a card from their graveyard";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { } player) return;
        var options = RelicGraveyardChoice.Options(context.State, player.Id);
        if (options.Length == 0) return;
        var decision = context.Runtime.NewDecisionId();
        context.Resolution.SuspendForDecision(decision);
        context.Runtime.CreateDecision(new DecisionRequest(decision, player.Id, DecisionKind.ChooseCard,
            RelicGraveyardChoice.Prompt, options, 1, 1, RelicGraveyardChoice.Key(context.Resolution.Id)));
    }
}

internal static class RelicGraveyardChoice
{
    private const string Prefix = "magic.relic-graveyard-exile:";
    internal const string Prompt = "Choose a card in your graveyard to exile.";
    internal static string Key(AbilityInstanceId resolution) => FormattableString.Invariant($"{Prefix}{resolution.Value}");
    internal static bool IsChoice(string? key) => key?.StartsWith(Prefix, StringComparison.Ordinal) == true;
    internal static bool IsProgram(ICardAbility ability) => RelicOfProgenitusRecipe.IsChoice(ability) || ScrabblingClawsRecipe.IsChoice(ability);
    internal static DecisionOption Option(CardInstanceId id, string name) => new(FormattableString.Invariant($"relic-exile:{id.Value}"), name, id);

    internal static DecisionOption[] Options(MatchState state, PlayerId player)
    {
        var zone = ZoneId.Of(ZoneKind.Graveyard, player);
        return state.Zone(zone).Order.Where(id => state.Cards.TryGet(id) is { IsToken: false } card
                && card.Owner == player && card.Zone == zone)
            .Select(id => Option(id, state.Cards.GetDefinition(id).Name)).ToArray();
    }

    internal static bool IsContinuation(StackEntry entry, DecisionRequest request) =>
        entry is { Kind: StackItemKind.ActivatedAbility, Countered: false }
        && IsProgram(entry.Resolution.Ability)
        && entry.SourceCard == entry.Resolution.Source && entry.Controller == entry.Resolution.Controller
        && entry.Resolution.Targets.Count == 0 && entry.Resolution.StackTargets.Count == 0 && entry.Resolution.ChosenModes.Count == 0
        && entry.Resolution.PlayerTargets is [var chooser] && request.Player == chooser
        && entry.Resolution.SuspendedDecision == request.Id && request.AbilityId == Key(entry.Resolution.Id)
        && request.Kind == DecisionKind.ChooseCard && request.Prompt == Prompt
        && request.MinSelections == 1 && request.MaxSelections == 1 && !request.RequiresOrdering
        && request.MoveToZone is null && !request.TapOnArrival;
}
