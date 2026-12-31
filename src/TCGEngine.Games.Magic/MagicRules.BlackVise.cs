// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class BlackViseRecipe
{
    internal const string Printing = "black-vise|limited-edition-alpha";
    internal const string ChoiceKind = "magic.black-vise.chosen-opponent";
    internal const string EntryPrompt = "Choose an opponent for Black Vise.";
    private const string Name = "Black Vise";
    private const string Mana = "{1}";
    private const string TriggerSuffix = ":chosen-upkeep";
    private const string Entry = "As Black Vise enters the battlefield, choose an opponent.";
    private const string Upkeep = "At the beginning of the chosen player's upkeep, Black Vise deals X damage to that player, where X is the number of cards in their hand minus 4.";
    private const string Rules = Entry + "$" + Upkeep;

    private sealed record PrintingInfo(string Id, string Edition, string Slot, string Rarity);
    private static readonly PrintingInfo[] Printings =
    [
        new(Printing, "Limited Edition Alpha", "233", "U"),
        new("black-vise|limited-edition-beta", "Limited Edition Beta", "235", "U"),
        new("black-vise|unlimited-edition", "Unlimited Edition", "234", "U"),
        new("black-vise|revised-edition", "Revised Edition", "236", "U"),
        new("black-vise|fourth-edition", "Fourth Edition", "317", "U"),
        new("black-vise|masters-edition-iii", "Masters Edition III", "191", "R"),
        new("black-vise|from-the-vault-relics", "From the Vault: Relics", "2", "M"),
        new("black-vise|masterpiece-series", "Masterpiece Series", "32", "M"),
    ];
    private static readonly IReadOnlyDictionary<string, PrintingInfo> ByEdition =
        Printings.ToDictionary(printing => printing.Edition, StringComparer.Ordinal);
    private static readonly IReadOnlyDictionary<string, PrintingInfo> ById =
        Printings.ToDictionary(printing => printing.Id, StringComparer.Ordinal);

    private static bool Matches(string id, string name, string? edition, string? number, string? rarity, string? mana,
        string text, IReadOnlyList<string> types) =>
        name == Name && edition is not null && ByEdition.TryGetValue(edition, out var printing)
        && (id, number, rarity, mana, text) == (printing.Id, printing.Slot, printing.Rarity, Mana, Rules)
        && types is [MagicCardTypes.Artifact];

    internal static bool IsCandidate(CardDefinition card) => card.Name == Name
        && card.SetCode is not null && ByEdition.ContainsKey(card.SetCode);

    internal static bool Matches(CardDefinition card) =>
        Matches(card.Id, card.Name, card.SetCode, card.CollectorNumber, card.Rarity, card.PrintedManaCost, card.OracleText, card.Types)
        && card.ManaValue == 1 && card.ManaColors.Count == 0
        && card.Keywords.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 };

    internal static OracleInterpreter.Result? Read(XmageCard card) =>
        Matches(card.Id, card.Name, card.SetName, card.CollectorNumber, card.Rarity, card.ManaCost, card.OracleText, card.Types)
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        ? new([new TriggeredAbility(card.Id + TriggerSuffix, "Black Vise — Chosen upkeep", TriggerType.OnTurnStart,
            [], [], [new ChosenHandDamage()], Upkeep, step: nameof(MagicPhase.Upkeep))], [], [])
        : null;

    internal static string? TriggerSource(ICardAbility? ability) => ability?.Id is { } id
        && id.EndsWith(TriggerSuffix, StringComparison.Ordinal) && ById.ContainsKey(id[..^TriggerSuffix.Length])
        ? id[..^TriggerSuffix.Length] : null;

    internal static bool IsTrigger(ICardAbility ability) => TriggerSource(ability) is not null;

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => IsTrigger(ability) && Matches(card)
        && ability.Id == card.Id + TriggerSuffix
        && ability.Text == Upkeep && ability is { Trigger: TriggerType.OnTurnStart, Step: nameof(MagicPhase.Upkeep),
            NeedsOnBattlefield: true, Costs.Count: 0, Conditions.Count: 0, Targets.Count: 0, Effects: [ChosenHandDamage] };

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => card.RulesText == card.OracleText
        && pool.GetAbilities(card) is [TriggeredAbility upkeep] && Supports(card, upkeep)
        && card.Costs is [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }]
        && pool.GetManaCost(card) is { Value: 1, Colors.Count: 0 }
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && pool.SpellEntryOf(card.Id) is null && MagicCardPool.StaticEffectsOf(card).Count == 0;

    internal static bool ValidRecipient(EventController? witness) => witness is { Player.IsValid: true, Object.Value: 0 };

    internal static bool HasChosen(CardInstance card, PlayerId player) => card.TurnBound.Any(effect =>
        effect.Kind == ChoiceKind && effect.ExpiresOnTurn is null && effect.Keyword == player.ToString());

    internal static DecisionOption[] OpponentOptions(MatchState state, IReadOnlyList<PlayerId> opponents) =>
        opponents.Select(opponent => new DecisionOption(opponent.ToString(), state.Player(opponent).DisplayName)).ToArray();

    internal static void ChooseOpponent(CardInstance card, string option)
    {
        card.TurnBound.RemoveAll(effect => effect.Kind == ChoiceKind);
        card.TurnBound.Add(new TurnBoundEffect(ChoiceKind, option, ExpiresOnTurn: null));
    }

    private sealed class ChosenHandDamage : EffectComponent
    {
        public override string Id => "black-vise:damage-by-chosen-hand-minus-four";
        public override string Describe() => "deal damage equal to the chosen player's hand size minus four";

        public override void Resolve(EffectContext context)
        {
            // CR 113.7a: the ability is independent of the permanent once triggered. In particular,
            // do not consult a later incarnation's entry choice or recheck the recipient as an opponent.
            if (context.Resolution.EventController is not { Player.IsValid: true, Object.Value: 0, Player: var player }
                || !context.State.TryGetPlayer(player, out var recipient) || recipient.HasLost
                || !context.State.TryGetZone(ZoneId.Of(ZoneKind.Hand, player), out var hand)) return;
            var amount = hand.Order.Count - 4;
            if (amount > 0)
                context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source, context.Controller, player, amount));
        }
    }
}

public sealed partial class MagicRules
{
    private const string BlackViseEntryPrefix = "magic.black-vise.entry:";

    private static bool IsBlackViseEntry(DecisionRequest request) => IsBlackViseEntry(request.AbilityId);

    private static bool IsBlackViseEntry(string? abilityId) =>
        abilityId?.StartsWith(BlackViseEntryPrefix, StringComparison.Ordinal) == true;

    private static string BlackViseEntryKey(long entry) =>
        FormattableString.Invariant($"{BlackViseEntryPrefix}{entry}");

    private static CardInstance? BlackViseEntrySource(MatchState state, StackEntry entry) =>
        entry is { Kind: StackItemKind.Spell, Countered: false }
        && entry.SourceCard == entry.Resolution.Source && entry.Controller == entry.Resolution.Controller
        && state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack, IsFaceDown: false } source
        && source.Controller == entry.Controller && BlackViseRecipe.Matches(state.Cards.GetDefinition(source.Id))
        && !state.Player(source.Owner).HasLost && !state.Player(entry.Controller).HasLost ? source : null;

    private DecisionOption[] BlackViseOpponents(MatchState state, PlayerId chooser) =>
        BlackViseRecipe.OpponentOptions(state, OpponentsOf(state, chooser));

    private bool OfferBlackViseEntry(MatchState state, StackEntry entry, IEffectRuntime runtime)
    {
        if (BlackViseEntrySource(state, entry) is null) return false;
        var options = BlackViseOpponents(state, entry.Controller);
        if (options.Length == 0) return false;
        var id = runtime.NewDecisionId();
        entry.Resolution.SuspendForDecision(id);
        state.PushStack(entry);
        runtime.CreateDecision(BlackViseEntryRequest(id, entry, options));
        return true;
    }

    private static DecisionRequest BlackViseEntryRequest(DecisionId id, StackEntry entry, DecisionOption[] options) =>
        new(id, entry.Controller, DecisionKind.ChooseOne, BlackViseRecipe.EntryPrompt, options, abilityId: BlackViseEntryKey(entry.Id.Value));

    private static bool MatchesBlackViseEntryRequest(StackEntry entry, DecisionRequest request) =>
        IsBlackViseEntry(request) && entry.Resolution.SuspendedDecision == request.Id
        && entry.Controller == request.Player && request.AbilityId == BlackViseEntryKey(entry.Id.Value)
        && request.Kind == DecisionKind.ChooseOne && request.Prompt == BlackViseRecipe.EntryPrompt
        && request.MinSelections == 1 && request.MaxSelections == 1 && !request.RequiresOrdering
        && request.MoveToZone is null && !request.TapOnArrival;

    private DecisionValidation ValidateBlackViseEntry(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(request, answer);
        if (!shape.Success) return shape;
        return state.Stack.LastOrDefault() is { } entry && MatchesBlackViseEntryRequest(entry, request)
            && BlackViseEntrySource(state, entry) is not null
            && request.Options.SequenceEqual(BlackViseOpponents(state, request.Player))
            ? DecisionValidation.Ok : DecisionValidation.Fail("That Black Vise entry choice is no longer available.");
    }

    private DecisionValidation ApplyBlackViseEntry(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var valid = ValidateBlackViseEntry(state, request, answer);
        if (!valid.Success) return valid;
        var entry = state.PopStack()!;
        // This is the entering object's choice, not a spell target and not a turn-limited effect.
        BlackViseRecipe.ChooseOpponent(state.Cards.Get(entry.SourceCard), answer.SelectedOptionIds[0]);
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        CompleteResolution(state, entry, runtime, entryChoiceCompleted: true);
        return DecisionValidation.Ok;
    }

    private void ReconcileBlackViseEntry(MatchState state)
    {
        if (state.Stack.LastOrDefault() is not { } entry
            || entry.Resolution.SuspendedDecision is not { } id || state.FindPendingDecision(id) is not { } request
            || !MatchesBlackViseEntryRequest(entry, request)) return;

        var options = BlackViseEntrySource(state, entry) is null ? [] : BlackViseOpponents(state, request.Player);
        if (options.Length == 0)
        {
            // No ongoing match can require a choice from a departed player or a seat with no opponents.
            state.RemovePendingDecision(id);
            return;
        }
        if (!request.Options.SequenceEqual(options))
            state.ReplacePendingDecisions(state.PendingDecisions.Select(other => other.Id == id
                ? BlackViseEntryRequest(id, entry, options) : other).ToArray());
    }
}
