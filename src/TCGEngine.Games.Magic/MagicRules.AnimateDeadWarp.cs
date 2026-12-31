// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string AnimateDeadWarpPrefix = "magic.animate-dead.warp:";
    private const string AnimateDeadWarpCounter = "magic.animate-dead.warp-binding:";
    private const string AnimateDeadWarpPrompt = "Choose a creature card in a graveyard for Animate Dead to enchant.";
    private const string BurrowingWarpPrompt = "Choose a creature for Burrowing to enchant.";

    private const string BlessingWarpPrompt = "Choose a creature for Blessing to enchant.";
    private const string FearWarpPrompt = "Choose a creature for Fear to enchant.";
    private const string AnimateArtifactWarpPrompt = "Choose an artifact for Animate Artifact to enchant.";

    // Warp has already moved its target, shuffled and revealed. Keep that physical revelation
    // independently of the selectable hosts and of the stack object's suspension marker.
    private sealed record AnimateDeadWarpBinding(long Question, long Stack, long Ability, long Source,
        string Spell, int SourceOwner, long Victim, long Revealed, int Chooser,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AuraVariant = null);
    private AnimateDeadWarpBinding? _animateDeadWarp;

    private static bool IsAnimateDeadWarpChoice(string? key) => key?.StartsWith(AnimateDeadWarpPrefix, StringComparison.Ordinal) == true;
    private static string AnimateDeadWarpKey(AnimateDeadWarpBinding binding) => FormattableString.Invariant($"{AnimateDeadWarpPrefix}{binding.Ability}:{binding.Revealed}");
    private static string AnimateDeadWarpBindingKey(AnimateDeadWarpBinding binding) => AnimateDeadWarpCounter + JsonSerializer.Serialize(binding);
    private static bool IsWarpProgram(ICardAbility? ability) => ability is { Effects: [ChaosWarpEffect { Slot: 0 }] };

    // The omitted discriminator is the published Animate Dead payload, not an unknown Aura.
    private static bool TryLibraryAuraVariant(CardDefinition definition, out string? variant)
    {
        if (AnimateDeadRecipe.Matches(definition))
        {
            variant = definition.Id == AnimateDeadRecipe.AlphaPrinting ? null : definition.Id;
            return true;
        }
        variant = BlessingRecipe.Matches(definition) ? BlessingRecipe.Printing
            : BurrowingRecipe.Matches(definition) ? definition.Id
            : FearAuraRecipe.Matches(definition) || AnimateArtifactRecipe.Matches(definition) ? definition.Id : null;
        return variant is not null;
    }

    private static bool LibraryAuraMatches(CardDefinition definition, string? variant) =>
        TryLibraryAuraVariant(definition, out var actual) && actual == variant;


    private static bool IsGraveyardAuraVariant(string? variant) => variant is null || AnimateDeadRecipe.IsPrinting(variant);
    private static ZoneKind LibraryAuraHostZone(string? variant) => IsGraveyardAuraVariant(variant) ? ZoneKind.Graveyard : ZoneKind.Battlefield;
    private static string LibraryAuraColor(string variant) => variant == BlessingRecipe.Printing ? "white"
        : FearAuraRecipe.IsPrinting(variant) ? "black" : AnimateArtifactRecipe.IsPrinting(variant) ? "blue" : "red";

    private static DecisionOption[] LibraryAuraHostOptions(MatchState state, string? variant, IEnumerable<CardInstanceId> orderedHosts)
    {
        var inGraveyard = IsGraveyardAuraVariant(variant);
        var hostType = AnimateArtifactRecipe.IsPrinting(variant) ? MagicCardTypes.Artifact : MagicCardTypes.Creature;
        return orderedHosts.Where(id => inGraveyard ? AnimateDeadRecipe.IsGraveyardCreature(state, id)
                : state.Cards.TryGet(id) is { Zone: var zone } && zone == ZoneId.Battlefield
                    && HasCurrentType(state, id, hostType) && !ProtectedFrom(state, id, [LibraryAuraColor(variant!)]))
            .OrderBy(id => id.Value)
            .Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture),
                !inGraveyard && state.Cards.Get(id).IsFaceDown ? "Face-down creature" : state.Cards.GetDefinition(id).Name, id)).ToArray();
    }

    private static DecisionOption[] LibraryAuraHostOptions(MatchState state, string? variant) => LibraryAuraHostOptions(state, variant,
        state.Zones.Where(zone => zone.Id.Kind == LibraryAuraHostZone(variant)).SelectMany(zone => zone.Order));

    private static string WardWarpPrompt(string name) => $"Choose a creature for {name} to enchant.";

    private static string LibraryAuraWarpPrompt(AnimateDeadWarpBinding binding) => binding.AuraVariant switch
    {
        var variant when IsGraveyardAuraVariant(variant) => AnimateDeadWarpPrompt,
        BlessingRecipe.Printing => BlessingWarpPrompt,
        var variant when FearAuraRecipe.IsPrinting(variant) => FearWarpPrompt,
        var variant when AnimateArtifactRecipe.IsPrinting(variant) => AnimateArtifactWarpPrompt,
        _ => BurrowingWarpPrompt,
    };

    private static DecisionRequest AnimateDeadWarpRequest(AnimateDeadWarpBinding binding, DecisionOption[] options) => new(
        new(binding.Question), new(binding.Chooser), DecisionKind.ChooseCard, LibraryAuraWarpPrompt(binding), options,
        minSelections: 1, maxSelections: 1, abilityId: AnimateDeadWarpKey(binding));

    private bool OfferAnimateDeadWarpEntry(EffectContext ctx, StackEntry entry, CardInstance victim, CardInstance revealed)
    {
        var definition = ctx.State.Cards.GetDefinition(revealed.Id);
        if (!TryLibraryAuraVariant(definition, out var variant) || !IsWarpProgram(ctx.Resolution.Ability)
            || entry.Kind != StackItemKind.Spell || ctx.State.Cards.TryGet(entry.SourceCard) is not { Zone.Kind: ZoneKind.Stack } spell
            || !ReferenceEquals(_pool.SpellEntryOf(spell.DefinitionId), ctx.Resolution.Ability)) return false;

        ctx.Runtime.Log($"Chaos Warp: {definition.Name} is revealed.");
        var options = LibraryAuraHostOptions(ctx.State, variant);
        // CR 303.4f/g: choose without targeting; with no legal host the Aura stays in the library.
        if (options.Length == 0) return true;
        var id = ctx.Runtime.NewDecisionId();
        var binding = new AnimateDeadWarpBinding(id.Value, entry.Id.Value, ctx.Resolution.Id.Value, spell.Id.Value,
            spell.DefinitionId, spell.Owner.Value, victim.Id.Value, revealed.Id.Value, victim.Owner.Value, variant);
        _animateDeadWarp = binding;
        ctx.Resolution.SuspendForDecision(id);
        ctx.Runtime.CreateDecision(AnimateDeadWarpRequest(binding, options));
        return true;
    }

    private static bool IsBoundWarp(StackEntry? entry, AnimateDeadWarpBinding binding) => entry is { Kind: StackItemKind.Spell, Countered: false }
        && entry.Id.Value == binding.Stack && entry.SourceCard.Value == binding.Source && entry.Resolution.Source == entry.SourceCard
        && entry.Resolution.Id.Value == binding.Ability && entry.Resolution.Controller == entry.Controller
        && entry.Resolution.SuspendedDecision?.Value == binding.Question && IsWarpProgram(entry.Resolution.Ability)
        && entry.Resolution.Targets is [var victim] && victim.Value == binding.Victim;

    private DecisionValidation ValidateAnimateDeadWarpAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(request, answer);
        if (!shape.Success) return shape;
        var entry = state.Stack.LastOrDefault();
        if (_animateDeadWarp is not { } binding || !IsBoundWarp(entry, binding)
            || request.Id.Value != binding.Question || request.Player.Value != binding.Chooser
            || request.AbilityId != AnimateDeadWarpKey(binding) || state.Player(request.Player).HasLost
            || !ReferenceEquals(entry!.Resolution.Ability, _pool.SpellEntryOf(binding.Spell))
            || _unpaidSpells.Values.Any(payment => payment.Entry == entry.Id)
            || !state.TryGetZone(ZoneId.Of(ZoneKind.Library, request.Player), out var library)
            || library.Order.FirstOrDefault().Value != binding.Revealed
            || state.Cards.TryGet(new(binding.Revealed)) is not { IsFaceDown: false, IsToken: false } revealed
            || revealed.Owner != request.Player || revealed.Zone != library.Id
            || !LibraryAuraMatches(state.Cards.GetDefinition(revealed.Id), binding.AuraVariant)
            || !request.Options.SequenceEqual(LibraryAuraHostOptions(state, binding.AuraVariant)))
            return DecisionValidation.Fail("That revealed Aura entry choice is no longer available.");
        return DecisionValidation.Ok;
    }

    private DecisionValidation ApplyAnimateDeadWarpAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var valid = ValidateAnimateDeadWarpAnswer(state, request, answer);
        if (!valid.Success) return valid;
        var aura = state.Cards.Get(new(_animateDeadWarp!.Revealed));
        aura.Controller = request.Player;
        aura.AttachedTo = request.Options.Single(option => option.Id == answer.SelectedOptionIds[0]).Card!.Value;
        runtime.MoveCard(aura.Id, ZoneId.Battlefield);
        runtime.Log($"Chaos Warp: {state.Cards.GetDefinition(aura.Id).Name} is put onto the battlefield.");
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        FinishAnimateDeadWarp(state, state.Stack.Last(), runtime);
        return DecisionValidation.Ok;
    }

    private void FinishAnimateDeadWarp(MatchState state, StackEntry entry, IEffectRuntime runtime, bool terminal = false)
    {
        var binding = _animateDeadWarp!;
        _animateDeadWarp = null;
        state.RemovePendingDecision(new(binding.Question));
        state.RemoveFromStack(entry.Id);
        if (!terminal) CompleteResolution(state, entry, runtime);
        else if (state.Cards.TryGet(entry.SourceCard) is { } spell) RemoveDepartedCardFromGame(state, spell);
    }

    private void ReconcileAnimateDeadWarpDeparture(MatchState state, IEffectRuntime runtime)
    {
        if (_animateDeadWarp is not { } binding || state.Stack.LastOrDefault() is not { } entry || !IsBoundWarp(entry, binding)
            || !state.Players.Any(player => player.HasLost)) return;
        var terminal = ResolveOutcome(state).Concluded;
        if (terminal || state.Player(new(binding.Chooser)).HasLost)
        {
            FinishAnimateDeadWarp(state, entry, runtime, terminal);
            return;
        }
        if (state.Cards.TryGet(entry.SourceCard) is { } source && state.Player(source.Owner).HasLost)
            RemoveDepartedCardFromGame(state, source); // The resolving instruction survives its physical spell (CR 608.2m).
        var options = LibraryAuraHostOptions(state, binding.AuraVariant);
        if (options.Length == 0) FinishAnimateDeadWarp(state, entry, runtime);
        else if (state.FindPendingDecision(new(binding.Question)) is { } request && !request.Options.SequenceEqual(options))
            state.ReplacePendingDecisions(state.PendingDecisions.Select(item => item.Id == request.Id ? AnimateDeadWarpRequest(binding, options) : item).ToArray());
    }

    private void CaptureAnimateDeadWarp(IDictionary<string, long> counters)
    {
        if (_animateDeadWarp is { } binding) counters.Add(AnimateDeadWarpBindingKey(binding), binding.Question);
    }

    private static bool TryReadAnimateDeadWarp(IReadOnlyDictionary<string, long> counters, out AnimateDeadWarpBinding? binding)
    {
        binding = null;
        foreach (var (key, question) in counters)
        {
            if (!key.StartsWith(AnimateDeadWarpCounter, StringComparison.Ordinal)) continue;
            if (binding is not null) return false;
            try { binding = JsonSerializer.Deserialize<AnimateDeadWarpBinding>(key[AnimateDeadWarpCounter.Length..]); }
            catch (JsonException) { return false; }
            if (binding is null || binding.Question != question || key != AnimateDeadWarpBindingKey(binding)) return false;
        }
        return true;
    }

    private void RestoreAnimateDeadWarp(IReadOnlyDictionary<string, long> counters)
    {
        if (!TryReadAnimateDeadWarp(counters, out _animateDeadWarp))
            throw new InvalidOperationException("Malformed Animate Dead Chaos Warp continuation.");
    }

    private bool TryValidateAnimateDeadWarpSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = "The Magic snapshot contains an invalid Animate Dead Chaos Warp continuation.";
        if (!TryReadAnimateDeadWarp(state.ModuleCounters, out var binding)) return false;
        try
        {
            var entry = state.Stack.LastOrDefault();
            var ability = entry is null ? null : ParseCardAbility(entry.AbilityJson);
            var plain = IsWarpProgram(ability) ? ResolutionSerializer.DeserializeResolution(entry!.ResolutionJson, JsonSerializerOptions.Default) : null;
            if (binding is null)
            {
                var otherEntry = plain?.SuspendedDecisionId is not null && state.PendingDecisions.Any(q => plain!.SuspendedDecisionId == q.Id
                    && (BlackViseWarpEntry.IsChoice(q.AbilityId) || AuraWarpEntry.IsChoice(q.AbilityId)));
                if (plain?.SuspendedDecisionId is not null && !otherEntry || state.PendingDecisions.Any(q => IsAnimateDeadWarpChoice(q.AbilityId)
                    || q.Prompt is AnimateDeadWarpPrompt or BurrowingWarpPrompt or BlessingWarpPrompt or FearWarpPrompt or AnimateArtifactWarpPrompt)) return false;
                error = null;
                return true;
            }

            var chooser = new PlayerId(binding.Chooser);
            if (binding.Question <= 0 || binding.Question >= state.NextDecisionId
                || binding.Stack <= 0 || binding.Stack >= state.ModuleCounters.GetValueOrDefault(StackCounter)
                || binding.Ability <= 0 || binding.Ability >= state.ModuleCounters.GetValueOrDefault(AbilityCounter)
                || new[] { binding.Source, binding.Victim, binding.Revealed }.Any(id => id <= 0 || id >= state.NextCardId)
                || binding.Source == binding.Revealed || binding.Source == binding.Victim
                || string.IsNullOrEmpty(binding.Spell) || !IsWarpProgram(ability) || !ReferenceEquals(ability, _pool.SpellEntryOf(binding.Spell))
                || entry is not { Kind: StackItemKind.Spell, Countered: false } || entry.Id != binding.Stack || entry.Ability != binding.Ability
                || entry.SourceCard != binding.Source || !state.Players.Any(player => player.Id == entry.Controller.Value)
                || plain is not { Targets: [var victim], ChosenModes.Count: 0, StackTargets.Count: 0, PlayerTargets.Count: 0 }
                || plain.SuspendedDecisionId != binding.Question || plain.Id.Value != binding.Ability
                || plain.Source.Value != binding.Source || plain.Controller != entry.Controller || victim.Value != binding.Victim
                || !TryReadSpellPaymentCounters(state.ModuleCounters, out var payments, out _)
                || payments.Values.Any(payment => payment.Entry.Value == binding.Stack || payment.Card.Value == binding.Source)
                || state.PendingPayments.Any(payment => payment.ResolutionId == binding.Ability)
                || !state.Players.Any(player => player.Id == binding.Chooser && !player.HasLost)
                || state.PendingDecisions is not [var question] || question.Id != binding.Question || question.Player != chooser
                || question.Kind != nameof(DecisionKind.ChooseCard) || question.Prompt != LibraryAuraWarpPrompt(binding)
                || question.AbilityId != AnimateDeadWarpKey(binding) || question.MinSelections != 1 || question.MaxSelections != 1
                || question.RequiresOrdering || question.MoveToZone is not null || question.TapOnArrival) return false;

            var library = ZoneId.Of(ZoneKind.Library, chooser);
            var card = state.Cards.FirstOrDefault(card => card.Id == binding.Revealed);
            var target = state.Cards.FirstOrDefault(card => card.Id == binding.Victim);
            var source = state.Cards.FirstOrDefault(card => card.Id == binding.Source);
            bool InPile(long id, ZoneId zone) => state.Zones.Count(pile => pile.Kind == zone.Kind && pile.Owner == zone.Owner && pile.Slot == zone.Slot && pile.Order.Contains(id)) == 1
                && state.Zones.Sum(pile => pile.Order.Count(member => member == id)) == 1;
            if (card is not { IsFaceDown: false, IsToken: false } || card.Owner != chooser || card.Zone != library
                || _pool.Find(card.DefinitionId) is not { } aura || !LibraryAuraMatches(aura, binding.AuraVariant)
                || !state.Zones.Any(pile => pile.Kind == ZoneKind.Library && pile.Owner == chooser && pile.Slot == library.Slot && pile.Order.FirstOrDefault() == binding.Revealed)
                || !InPile(binding.Revealed, library) || target is null || target.Owner != chooser || target.Zone != library || !InPile(binding.Victim, library)) return false;
            if (state.Players.FirstOrDefault(player => player.Id == binding.SourceOwner) is not { } spellOwner
                || (spellOwner.HasLost ? source is not null || state.Zones.Any(zone => zone.Order.Contains(binding.Source))
                    : source is not { IsFaceDown: false, IsToken: false } || source.Owner.Value != binding.SourceOwner || source.Controller != entry.Controller
                        || source.DefinitionId != binding.Spell || source.Zone != ZoneId.Stack || !InPile(binding.Source, ZoneId.Stack))) return false;

            var projected = EntryTargetProjection(state);
            if (projected is null) return false;
            var options = LibraryAuraHostOptions(projected, binding.AuraVariant, state.Zones.Where(zone => zone.Kind == LibraryAuraHostZone(binding.AuraVariant))
                .SelectMany(zone => zone.Order.Select(id => new CardInstanceId(id))));
            if (options.Length == 0 || options.Any(option => option.Card is not { } host || !InPile(host.Value, projected.Cards.Get(host).Zone))
                || JsonSerializer.Deserialize<DecisionOption[]>(question.OptionsJson) is not { } saved || !saved.SequenceEqual(options)) return false;
        }
        catch (JsonException) { return false; }
        error = null;
        return true;
    }
}
