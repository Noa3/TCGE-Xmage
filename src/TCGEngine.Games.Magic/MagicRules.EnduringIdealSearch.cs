// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using System.Text.Json.Serialization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string EnduringIdealPrinting = "enduring-ideal|saviors-of-kamigawa";
    private const string EnduringIdealText = "Search your library for an enchantment card and put it onto the battlefield. Then shuffle your library.$"
        + "Epic (For the rest of the game, you can't cast spells. At the beginning of each of your upkeeps, copy this spell except for its epic ability.)";
    private const string IdealSearchPrefix = "magic.enduring-ideal:";
    private const string IdealSearchBindingPrefix = "magic.enduring-ideal.binding:";
    private const string IdealSearchPrompt = "Choose up to one enchantment card from your library for Enduring Ideal.";
    private const string IdealHostPrompt = "Choose a creature card in a graveyard for the Animate Dead found by Enduring Ideal.";
    private const string IdealBurrowingHostPrompt = "Choose a creature for the Burrowing found by Enduring Ideal.";

    private const string IdealBlessingHostPrompt = "Choose a creature for the Blessing found by Enduring Ideal.";
    private const string IdealFearHostPrompt = "Choose a creature for the Fear found by Enduring Ideal.";
    private const string IdealAnimateArtifactHostPrompt = "Choose an artifact for the Animate Artifact found by Enduring Ideal.";
    private static string IdealWardHostPrompt(string name) => $"Choose a creature for the {name} found by Enduring Ideal.";

    // Zero Selected denotes the search. A nonzero value is the exact card still in the
    // library while its non-targeted attachment choice is pending, not a host option.
    private sealed record IdealSearchBinding(long Question, long Stack, long Ability, long Source, int Owner, int Chooser, long Selected,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AuraVariant = null);
    private IdealSearchBinding? _idealSearch;

    // Leave the registered ability and its old search: decision decoder intact. Only this
    // printing's currently read search is intercepted. Epic is a separate field now (Epic), so the program's text is the
    // search sentence alone; the whole printed text is the older registration.
    private bool IsIdealSearchProgram(ICardAbility? ability) => ability is ActivatedAbility
    {
        Id: EnduringIdealPrinting + ":spell", Text: var text, Targets.Count: 0,
        Effects: [SearchLibraryEffect { Count: 1, Destination: FetchDestination.Battlefield, Tapped: false,
            Optional: false, AcceptedTypes: [MagicCardTypes.Enchantment], AcceptedNameSubstrings.Count: 0, AcceptedColors.Count: 0 }],
    } && (text == EnduringIdealText || text == EnduringIdealText[..EnduringIdealText.IndexOf('$')])
        && ReferenceEquals(ability, _pool.SpellEntryOf(EnduringIdealPrinting));

    private static bool IsIdealSearchChoice(string? key) => key?.StartsWith(IdealSearchPrefix, StringComparison.Ordinal) == true;
    private static string IdealSearchKey(IdealSearchBinding binding) => FormattableString.Invariant($"{IdealSearchPrefix}{binding.Ability}:{binding.Selected}");
    private static string IdealBindingKey(IdealSearchBinding binding) => IdealSearchBindingPrefix + JsonSerializer.Serialize(binding);
    private static ZoneId IdealLibrary(IdealSearchBinding binding) => ZoneId.Of(ZoneKind.Library, new PlayerId(binding.Chooser));
    private static bool IdealAccepts(CardDefinition card) => card.Types.Contains(MagicCardTypes.Enchantment, StringComparer.OrdinalIgnoreCase);
    private static bool TryIdealAura(MatchState state, CardInstanceId card, ZoneId library, out string? variant)
    {
        variant = null;
        return state.Cards.TryGet(card) is { IsFaceDown: false, IsToken: false } aura && aura.Zone == library && aura.Owner == library.Owner
            && TryLibraryAuraVariant(state.Cards.GetDefinition(card), out variant);
    }

    private static DecisionOption[] IdealLibraryOptions(MatchState state, IEnumerable<CardInstanceId> cards) => cards.Select(id =>
    {
        var definition = state.Cards.GetDefinition(id);
        return new DecisionOption(FormattableString.Invariant($"card:{id.Value}"), definition.Name, id, Enabled: IdealAccepts(definition));
    }).ToArray();

    private static DecisionRequest IdealQuestion(IdealSearchBinding binding, DecisionOption[] options) => new(
        new(binding.Question), new(binding.Chooser), DecisionKind.ChooseCard,
        binding.Selected == 0 ? IdealSearchPrompt : binding.AuraVariant switch
        {
            var variant when IsGraveyardAuraVariant(variant) => IdealHostPrompt,
            BlessingRecipe.Printing => IdealBlessingHostPrompt,
            var variant when FearAuraRecipe.IsPrinting(variant) => IdealFearHostPrompt,
            var variant when AnimateArtifactRecipe.IsPrinting(variant) => IdealAnimateArtifactHostPrompt,
            _ => WardRecipe.ForPrinting(binding.AuraVariant) is { } ward ? IdealWardHostPrompt(ward.Name) : IdealBurrowingHostPrompt,
        },
        options, minSelections: binding.Selected == 0 ? 0 : 1, maxSelections: options.Any(option => option.Enabled) ? 1 : 0,
        abilityId: IdealSearchKey(binding));

    private bool TryBeginIdealSearch(EffectContext context, StackEntry entry)
    {
        if (entry.Kind != StackItemKind.Spell || !IsIdealSearchProgram(entry.Resolution.Ability)
            || context.State.Cards.TryGet(entry.SourceCard) is not { DefinitionId: EnduringIdealPrinting, Zone.Kind: ZoneKind.Stack } spell)
            return false;

        // Only these exact Aura printings need a suspended search. Preserve the legacy
        // numeric answers and event order otherwise, without allocating a decision ID here.
        var libraryId = ZoneId.Of(ZoneKind.Library, entry.Controller);
        if (!context.State.TryGetZone(libraryId, out var library)
            || !library.Order.Any(card => TryIdealAura(context.State, card, libraryId, out _)))
            return false;

        var binding = new IdealSearchBinding(context.Runtime.NewDecisionId().Value, entry.Id.Value, entry.Resolution.Id.Value,
            spell.Id.Value, spell.Owner.Value, entry.Controller.Value, 0);
        OfferIdealQuestion(entry, binding, IdealLibraryOptions(context.State, library.Order), context.Runtime);
        context.State.PushStack(entry);
        return true;
    }

    private void OfferIdealQuestion(StackEntry entry, IdealSearchBinding binding, DecisionOption[] options, IEffectRuntime runtime)
    {
        _idealSearch = binding;
        entry.Resolution.SuspendForDecision(new(binding.Question));
        runtime.CreateDecision(IdealQuestion(binding, options));
    }

    private bool IsBoundIdeal(StackEntry? entry, IdealSearchBinding binding) => entry is { Kind: StackItemKind.Spell, Countered: false }
        && entry.Id.Value == binding.Stack && entry.SourceCard.Value == binding.Source && entry.Resolution.Source == entry.SourceCard
        && entry.Controller.Value == binding.Chooser && entry.Resolution.Controller == entry.Controller
        && entry.Resolution.Id.Value == binding.Ability && entry.Resolution.SuspendedDecision?.Value == binding.Question
        && IsIdealSearchProgram(entry.Resolution.Ability);

    private bool MayInspectIdealSearch(MatchState state, DecisionRequest request, CardInstanceId card) => _idealSearch is { } binding
        && request.Id.Value == binding.Question && request.AbilityId == IdealSearchKey(binding)
        && IsBoundIdeal(state.Stack.LastOrDefault(), binding) && (binding.Selected == 0 || binding.Selected == card.Value);

    private DecisionValidation ValidateIdealSearchAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(request, answer);
        if (!shape.Success) return shape;
        if (_idealSearch is not { } binding || !IsBoundIdeal(state.Stack.LastOrDefault(), binding)
            || request.Id.Value != binding.Question || request.Player.Value != binding.Chooser || state.Player(request.Player).HasLost
            || !IdealSourceMatches(state, binding)
            || (binding.Selected != 0 && (!state.Zone(IdealLibrary(binding)).Order.Contains(new(binding.Selected))
                || !TryIdealAura(state, new(binding.Selected), IdealLibrary(binding), out var variant) || variant != binding.AuraVariant)))
            return DecisionValidation.Fail("That Enduring Ideal search is no longer available.");
        var options = binding.Selected == 0
            ? IdealLibraryOptions(state, state.Zone(IdealLibrary(binding)).Order) : LibraryAuraHostOptions(state, binding.AuraVariant);
        return IdealQuestionMatches(request, IdealQuestion(binding, options)) && (binding.Selected == 0 || options.Length > 0)
            ? DecisionValidation.Ok : DecisionValidation.Fail("Those Enduring Ideal options are no longer available.");
    }

    private static bool IdealSourceMatches(MatchState state, IdealSearchBinding binding) => state.Player(new(binding.Owner)).HasLost
        ? state.Cards.TryGet(new(binding.Source)) is null
        : state.Cards.TryGet(new(binding.Source)) is { DefinitionId: EnduringIdealPrinting, Zone.Kind: ZoneKind.Stack, IsFaceDown: false, IsToken: false } source
            && source.Owner.Value == binding.Owner && source.Controller.Value == binding.Chooser;

    private static bool IdealQuestionMatches(DecisionRequest request, DecisionRequest expected) => request.Id == expected.Id && request.Player == expected.Player
        && request.Kind == expected.Kind && request.AbilityId == expected.AbilityId && request.Prompt == expected.Prompt
        && request.MinSelections == expected.MinSelections && request.MaxSelections == expected.MaxSelections && !request.RequiresOrdering
        && request.MoveToZone is null && !request.TapOnArrival && request.Options.SequenceEqual(expected.Options);

    private DecisionValidation ApplyIdealSearchAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var valid = ValidateIdealSearchAnswer(state, request, answer);
        if (!valid.Success) return valid;
        var binding = _idealSearch!;
        var entry = state.Stack.Last();
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        var selected = answer.SelectedOptionIds.Count == 0 ? (CardInstanceId?)null
            : request.Options.Single(option => option.Id == answer.SelectedOptionIds[0]).Card;
        if (binding.Selected != 0)
        {
            var aura = state.Cards.Get(new(binding.Selected));
            aura.Controller = request.Player;
            aura.AttachedTo = selected;
            runtime.MoveCard(aura.Id, ZoneId.Battlefield);
        }
        else if (selected is { } card)
        {
            if (TryIdealAura(state, card, IdealLibrary(binding), out var variant))
            {
                var hosts = LibraryAuraHostOptions(state, variant);
                // CR 303.4f/g: without a legal attachment, the selected Aura never leaves the library.
                if (hosts.Length > 0)
                {
                    OfferIdealQuestion(entry, binding with { Question = runtime.NewDecisionId().Value, Selected = card.Value, AuraVariant = variant }, hosts, runtime);
                    return DecisionValidation.Ok;
                }
            }
            else runtime.MoveCard(card, ZoneId.Battlefield);
        }
        FinishIdealSearch(state, entry, runtime);
        return DecisionValidation.Ok;
    }

    private void FinishIdealSearch(MatchState state, StackEntry entry, IEffectRuntime runtime, bool terminal = false)
    {
        var binding = _idealSearch!;
        _idealSearch = null;
        state.RemovePendingDecision(new(binding.Question));
        if (!terminal && !state.Player(new(binding.Chooser)).HasLost) runtime.Shuffle(IdealLibrary(binding));
        state.RemoveFromStack(entry.Id);
        if (!terminal) CompleteResolution(state, entry, runtime);
        else if (state.Cards.TryGet(entry.SourceCard) is { } spell) RemoveDepartedCardFromGame(state, spell);
    }

    private void ReconcileIdealSearchDeparture(MatchState state, IEffectRuntime runtime)
    {
        if (_idealSearch is not { } binding || state.Stack.LastOrDefault() is not { } entry || !IsBoundIdeal(entry, binding)
            || !state.Players.Any(player => player.HasLost)) return;
        var terminal = ResolveOutcome(state).Concluded;
        if (terminal || state.Player(new(binding.Chooser)).HasLost)
        {
            FinishIdealSearch(state, entry, runtime, terminal);
            return;
        }
        if (state.Player(new(binding.Owner)).HasLost && state.Cards.TryGet(entry.SourceCard) is { } spell)
            RemoveDepartedCardFromGame(state, spell); // The surviving chooser finishes the instruction (CR 608.2m).
        if (binding.Selected == 0) return;
        var options = LibraryAuraHostOptions(state, binding.AuraVariant);
        if (options.Length == 0) FinishIdealSearch(state, entry, runtime);
        else if (state.FindPendingDecision(new(binding.Question)) is { } request && !request.Options.SequenceEqual(options))
            state.ReplacePendingDecisions(state.PendingDecisions.Select(item => item.Id == request.Id ? IdealQuestion(binding, options) : item).ToArray());
    }

    private static bool TryReadIdealBinding(IReadOnlyDictionary<string, long> counters, out IdealSearchBinding? binding)
    {
        binding = null;
        foreach (var (key, question) in counters)
        {
            if (!key.StartsWith(IdealSearchBindingPrefix, StringComparison.Ordinal)) continue;
            if (binding is not null) return false;
            try { binding = JsonSerializer.Deserialize<IdealSearchBinding>(key[IdealSearchBindingPrefix.Length..]); }
            catch (JsonException) { return false; }
            if (binding is null || binding.Question != question || key != IdealBindingKey(binding)) return false;
        }
        return true;
    }

    private bool TryValidateIdealSearchSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = "The Magic snapshot contains an invalid Enduring Ideal search continuation.";
        if (!TryReadIdealBinding(state.ModuleCounters, out var binding)) return false;
        try
        {
            var entry = state.Stack.LastOrDefault();
            var plain = entry is not null && IsIdealSearchProgram(ParseCardAbility(entry.AbilityJson))
                ? ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default) : null;
            if (binding is null)
            {
                // Historical search: requests were emitted after shuffle without a suspended stack object.
                if (plain?.SuspendedDecisionId is not null || state.PendingDecisions.Any(q => IsIdealSearchChoice(q.AbilityId)
                    || q.Prompt is IdealSearchPrompt or IdealHostPrompt or IdealBurrowingHostPrompt or IdealBlessingHostPrompt
                        or IdealFearHostPrompt or IdealAnimateArtifactHostPrompt
                    || WardRecipe.IsHostPrompt(q.Prompt, IdealWardHostPrompt))) return false;
                error = null;
                return true;
            }
            if (binding.Question <= 0 || binding.Question >= state.NextDecisionId
                || binding.Source <= 0 || binding.Source >= state.NextCardId || binding.Selected < 0 || binding.Selected >= state.NextCardId
                || binding.Selected == 0 && binding.AuraVariant is not null
                || binding.Stack <= 0 || binding.Stack >= state.ModuleCounters.GetValueOrDefault(StackCounter)
                || binding.Ability <= 0 || binding.Ability >= state.ModuleCounters.GetValueOrDefault(AbilityCounter)
                || entry is not { Kind: StackItemKind.Spell, Countered: false } || entry.Id != binding.Stack || entry.Ability != binding.Ability
                || entry.SourceCard != binding.Source || entry.Controller.Value != binding.Chooser
                || plain is not { Targets.Count: 0, StackTargets.Count: 0, PlayerTargets.Count: 0, ChosenModes.Count: 0 }
                || plain.Id.Value != binding.Ability || plain.Source.Value != binding.Source || plain.Controller != entry.Controller
                || plain.SuspendedDecisionId != binding.Question
                || !state.Players.Any(player => player.Id == binding.Chooser && !player.HasLost) || !state.Players.Any(player => player.Id == binding.Owner)
                || !TryReadSpellPaymentCounters(state.ModuleCounters, out var payments, out _)
                || payments.Values.Any(payment => payment.Entry.Value == binding.Stack || payment.Card.Value == binding.Source)
                || state.PendingPayments.Any(payment => payment.ResolutionId == binding.Ability)
                || state.PendingDecisions is not [var question]) return false;

            var projected = EntryTargetProjection(state);
            if (projected is null || !IdealSourceMatches(projected, binding)) return false;
            var library = IdealLibrary(binding);
            bool InPile(long id, ZoneId zone) => state.Zones.Count(pile => pile.Kind == zone.Kind && pile.Owner == zone.Owner && pile.Slot == zone.Slot && pile.Order.Contains(id)) == 1
                && state.Zones.Sum(pile => pile.Order.Count(member => member == id)) == 1;
            if (projected.Cards.TryGet(new(binding.Source)) is null ? state.Zones.Any(zone => zone.Order.Contains(binding.Source)) : !InPile(binding.Source, ZoneId.Stack))
                return false;
            var piles = state.Zones.Where(zone => zone.Kind == library.Kind && zone.Owner == library.Owner && zone.Slot == library.Slot).ToArray();
            if (piles is not [var pile] || pile.Order.Any(id => !InPile(id, library)
                || projected.Cards.TryGet(new(id)) is not { } card || card.Zone != library || card.Owner != library.Owner)) return false;
            var libraryIds = pile.Order.Select(id => new CardInstanceId(id));
            if (binding.Selected != 0 && (!pile.Order.Contains(binding.Selected)
                || !TryIdealAura(projected, new(binding.Selected), library, out var variant) || variant != binding.AuraVariant)) return false;
            var options = binding.Selected == 0 ? IdealLibraryOptions(projected, libraryIds) : LibraryAuraHostOptions(projected, binding.AuraVariant,
                state.Zones.Where(zone => zone.Kind == LibraryAuraHostZone(binding.AuraVariant)).SelectMany(zone => zone.Order.Select(id => new CardInstanceId(id))));
            if (binding.Selected != 0 && (options.Length == 0 || options.Any(option => option.Card is not { } id || !InPile(id.Value, projected.Cards.Get(id).Zone)))) return false;
            var expected = IdealQuestion(binding, options);
            if (question.Id != expected.Id.Value || question.Player != expected.Player || question.Kind != nameof(DecisionKind.ChooseCard)
                || question.AbilityId != expected.AbilityId || question.Prompt != expected.Prompt || question.MinSelections != expected.MinSelections
                || question.MaxSelections != expected.MaxSelections || question.RequiresOrdering || question.MoveToZone is not null || question.TapOnArrival
                || JsonSerializer.Deserialize<DecisionOption[]>(question.OptionsJson) is not { } saved || !saved.SequenceEqual(options)) return false;
        }
        catch (JsonException) { return false; }
        error = null;
        return true;
    }
}
