// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// A modal spell whose chosen modes have several targets ("Choose one or more —" Casualties of War: an artifact, a creature,
/// an enchantment, a land and a planeswalker) is offered once per mode combination, and its targets are asked for one
/// after the other after it is announced (CR 601.2c: modes are chosen, then targets). Before, every combination of every
/// mode's targets was its own offer: 6,345 offers in 10 seconds for Casualties of War on a two-seat table.
/// </summary>
/// <remarks>
/// <para>The offer carries <see cref="Mode"/> in its choices and no targets. It is judged as the same cast with the first legal
/// target combination, so it is offered only when the spell can be cast. Submitting it opens one ChooseTarget question per
/// target slot, in printed order; the announced cast and the targets chosen so far travel in the question's ability id, so
/// the open question is plain match state (snapshots, saves, replays, the wire). After the last slot the whole target list
/// is judged by the spell's own target rule, and the spell is cast exactly as an action naming those targets always was;
/// such actions are judged and cast as before.</para>
/// <para>Only slots that take one object each (a card, a player, a spell, or nothing for "up to one") are asked this way;
/// divided and multi-target slots keep their enumerated offers.</para>
/// </remarks>
internal static class AskTargets
{
    internal const string Mode = "magic.ask-targets";
    internal const string QuestionPrefix = "magic.ask-targets:";

    /// <summary>Up to this many target sets of one mode combination are offered one by one; more are asked for afterwards.</summary>
    internal const int MaxListed = 6;

    /// <summary>The answer of an "up to one target" slot that names nothing.</summary>
    internal const string NoTarget = "none";

    /// <summary>Whole casts judged at most to find the choices of one question.</summary>
    internal const int MaxChecked = 600;

    internal static bool IsDeferred(PlayCardAction action) =>
        action.ChosenModes.Contains(Mode) && action.Targets.Count == 0 && action.StackTargets.Count == 0 && action.PlayerTargets.Count == 0;

    internal static bool IsQuestion(DecisionRequest request) =>
        request.AbilityId?.StartsWith(QuestionPrefix, StringComparison.Ordinal) == true;

    internal static IReadOnlyList<string> WithoutMode(IReadOnlyList<string> modes) => modes.Where(mode => mode != Mode).ToArray();

    /// <summary>Whether a combination's targets are asked afterwards: two or more slots, each taking one object.</summary>
    internal static bool Applies(IReadOnlyList<ITargetSpec> specs) =>
        specs.Count >= 2 && specs.All(spec => spec is EntryPermanentTargetSpec or PlayerTargetSpec or StackTargetSpec or DamageTargetSpec
            || spec is TargetSpec { Count: 1 });

    /// <summary>
    /// A spell cast only for its mana cost: one paragraph of text, no Phyrexian symbol, no additional or alternative cost. Every
    /// other cast offers variants beside each target set (pitch, flare, foil, sacrifice, life ...), which keep their lists.
    /// </summary>
    internal static bool PlainCast(CardDefinition definition) =>
        !definition.OracleText.Contains('$') && definition.PrintedManaCost?.Contains("/P", StringComparison.Ordinal) != true
        && !definition.OracleText.Contains("additional cost", StringComparison.OrdinalIgnoreCase)
        && !definition.OracleText.Contains("rather than pay", StringComparison.OrdinalIgnoreCase)
        && !definition.OracleText.Contains("without paying", StringComparison.OrdinalIgnoreCase);

    internal sealed record Announced(long Player, long Card, string[] Modes, int Slot, long[] Cards, long[] Stack, long[] Players);

    internal static string Encode(Announced announced) => QuestionPrefix + JsonSerializer.Serialize(announced);

    internal static Announced? Decode(DecisionRequest request)
    {
        if (!IsQuestion(request)) return null;
        try { return JsonSerializer.Deserialize<Announced>(request.AbilityId![QuestionPrefix.Length..]); }
        catch (JsonException) { return null; }
    }

    internal static PlayCardAction ToAction(Announced announced) => new()
    {
        Player = new PlayerId((int)announced.Player), Card = new CardInstanceId(announced.Card), ChosenModes = announced.Modes,
        Targets = announced.Cards.Select(id => new CardInstanceId(id)).ToArray(),
        StackTargets = announced.Stack.Select(id => new StackItemId(id)).ToArray(),
        PlayerTargets = announced.Players.Select(id => new PlayerId((int)id)).ToArray(),
    };
}

public sealed partial class MagicRules
{
    /// <summary>The target specs of the modal combination a cast names, or null.</summary>
    private IReadOnlyList<ITargetSpec>? AskedTargetSpecs(MatchState state, PlayCardAction play)
    {
        if (state.Cards.TryGet(play.Card) is null) return null;
        var def = state.Cards.GetDefinition(play.Card);
        if (_pool.ModalSpellModes(def) is not { } modes)
            // A spell with one program: its own target specs, when its cast names nothing but the asked targets (and, for a hybrid cost, how it is paid: the wrapper that offers each way to pay
            // adds that choice to the one asked offer, and an offer it cannot validate is lost before the seat - Bioshift on a crowded board).
            return AskTargets.WithoutMode(play.ChosenModes).All(mode => HybridMana.ChoiceOf([mode]) is not null) && _pool.GetTargetSpecs(def) is { } own && AskTargets.Applies(own) ? own : null;
        if (ModalSpells.ChoiceIndices(AskTargets.WithoutMode(play.ChosenModes)) is not { Length: > 0 } indices)
            return null;
        var combined = indices.Length == 1 ? modes[indices[0]] : _pool.CombinedModalProgram(def, indices);
        return combined?.Ability.Targets is { } specs && AskTargets.Applies(specs) ? specs : null;
    }

    /// <summary>The first legal cast of the announced combination with all its targets named, or null.</summary>
    private PlayCardAction? FirstConcreteCast(MatchState state, PlayCardAction play)
    {
        if (AskedTargetSpecs(state, play) is not { } specs) return null;
        var def = state.Cards.GetDefinition(play.Card);
        var concrete = play with { ChosenModes = AskTargets.WithoutMode(play.ChosenModes) };
        foreach (var targets in EnumerateTargetCombinations(state, specs, Teams, play.Card,
                     def.ManaColors.Select(MagicKeywords.ProtectionColors.SymbolToName).ToArray()))
        {
            var candidate = concrete with { Targets = targets.Cards, StackTargets = targets.Stack, PlayerTargets = targets.Players };
            if (Validate(state, candidate).Accepted) return candidate;
        }
        // The shared enumerator is capped and its first combinations can all be illegal (Bioshift: the second creature must share the
        // first one's controller; Thrash: the two creatures stand on different sides). The offer was made from the slot search
        // (AskedPlainTargetOffers), so the validation must look for a legal set the same way, or the offer is dropped before the seat.
        if (!play.ChosenModes.Any(mode => mode != AskTargets.Mode)) // a plain cast only
            foreach (var found in LegalSlotProducts(state, play.Player, play.Card, specs))
            {
                var candidate = concrete with { Targets = found.Targets, StackTargets = found.StackTargets, PlayerTargets = found.PlayerTargets };
                if (Validate(state, candidate).Accepted) return candidate;
            }
        return null;
    }

    private ActionResult ValidateTargetsAskedAfterwards(MatchState state, PlayCardAction play) =>
        FirstConcreteCast(state, play) is not null ? ActionResult.AcceptedResult
            : ActionResult.Rejected("This spell has no legal targets for the chosen modes.");

    /// <summary>
    /// The offers of one modal combination with several one-object targets: each legal target set as before while there are at
    /// most <see cref="AskTargets.MaxListed"/> of them (a short list the table shows and the client highlights), otherwise ONE
    /// offer whose targets are asked afterwards.
    /// </summary>
    private IEnumerable<LegalAction> AskedTargetOffer(MatchState state, PlayerId player, CardInstanceId id, CardDefinition card,
        ModalSpellMode combined, IReadOnlyList<string> modes)
    {
        var listed = new List<PlayCardAction>();
        foreach (var targets in EnumerateTargetCombinations(state, combined.Ability.Targets, Teams, id,
                     card.ManaColors.Select(MagicKeywords.ProtectionColors.SymbolToName).ToArray()))
        {
            var play = new PlayCardAction { Player = player, Card = id, ChosenModes = modes, Targets = targets.Cards, StackTargets = targets.Stack,
                PlayerTargets = targets.Players };
            if (!Validate(state, play).Accepted) continue;
            listed.Add(play);
            if (listed.Count > AskTargets.MaxListed) break;
        }
        if (listed.Count > AskTargets.MaxListed)
            yield return new LegalAction(new PlayCardAction { Player = player, Card = id, ChosenModes = [.. modes, AskTargets.Mode] },
                $"{card.Name}: {combined.Label}", card.Name);
        else
            foreach (var play in listed) yield return new LegalAction(play, $"{card.Name}: {combined.Label}", card.Name);
    }

    /// <summary>The plain cast of a spell with several one-object targets: its target sets one by one while there are at most
    /// <see cref="AskTargets.MaxListed"/>, otherwise ONE offer whose targets are asked afterwards.</summary>
    private IEnumerable<LegalAction> AskedPlainTargetOffers(MatchState state, PlayerId player, CardInstanceId id, CardDefinition def,
        IReadOnlyList<ITargetSpec> specs)
    {
        var listed = new List<PlayCardAction>();
        foreach (var targets in EnumerateTargetCombinations(state, specs, Teams, id))
        {
            var play = new PlayCardAction { Player = player, Card = id, Targets = targets.Cards, StackTargets = targets.Stack, PlayerTargets = targets.Players };
            if (!Validate(state, play).Accepted) continue;
            listed.Add(play);
            if (listed.Count > AskTargets.MaxListed) break;
        }
        // The shared enumerator stops after a fixed number of combinations, all of which can start with the same first object (Bioshift's
        // second creature must share the first one's controller; Thrash's two creatures stand on different sides). When none of them was
        // legal, the slots are searched one by one instead; only a combination the rules accept is ever listed.
        if (listed.Count == 0)
            foreach (var play in LegalSlotProducts(state, player, id, specs))
            {
                listed.Add(play);
                if (listed.Count > AskTargets.MaxListed) break;
            }
        if (listed.Count > AskTargets.MaxListed)
            yield return new LegalAction(new PlayCardAction { Player = player, Card = id, ChosenModes = [AskTargets.Mode] }, $"Play {def.Name}", def.Name);
        else
            foreach (var play in listed) yield return new LegalAction(play, $"Play {def.Name}", def.Name);
    }

    private IEnumerable<PlayCardAction> LegalSlotProducts(MatchState state, PlayerId player, CardInstanceId id, IReadOnlyList<ITargetSpec> specs)
    {
        const int maxChecked = 6000;
        var slots = specs.Select(spec => EnumerateTargetCombinations(state, [spec], Teams, id).Take(256).ToArray()).ToArray();
        if (slots.Any(slot => slot.Length == 0)) yield break;
        var position = new int[slots.Length]; var checkedCount = 0;
        while (checkedCount++ < maxChecked)
        {
            var cards = new List<CardInstanceId>(); var stack = new List<StackItemId>(); var players = new List<PlayerId>();
            for (var slot = 0; slot < slots.Length; slot++)
            {
                var part = slots[slot][position[slot]];
                cards.AddRange(part.Cards); stack.AddRange(part.Stack); players.AddRange(part.Players);
            }
            var play = new PlayCardAction { Player = player, Card = id, Targets = cards, StackTargets = stack, PlayerTargets = players };
            if (Validate(state, play).Accepted) yield return play;
            var advance = slots.Length - 1;
            while (advance >= 0 && ++position[advance] == slots[advance].Length) position[advance--] = 0;
            if (advance < 0) yield break;
        }
    }

    /// <summary>
    /// What the open slot may still name: only objects with which the cast can be finished. A slot by itself does not know what an
    /// earlier one took ("another target creature", "with the same controller"); offering such an object would end in a last question
    /// whose every answer is refused, and an announced cast cannot be taken back.
    /// </summary>
    private DecisionOption[] AskedTargetOptions(MatchState state, AskTargets.Announced announced, IReadOnlyList<ITargetSpec> specs)
    {
        var play = AskTargets.ToAction(announced);
        var slots = specs.Skip(announced.Slot).Select(spec => SlotOptions(state, play, spec)).ToArray();
        var budget = AskTargets.MaxChecked; // On a huge board what is left unchecked stays offered; the last answer is judged in any case.
        return slots[0].Where(option => CanFinish(WithAnswer(announced, option.Id), 1)).ToArray();

        bool CanFinish(AskTargets.Announced next, int slot) => slot < slots.Length
            ? slots[slot].Any(option => CanFinish(WithAnswer(next, option.Id), slot + 1))
            : budget-- <= 0 || Validate(state, AskTargets.ToAction(next)).Accepted;
    }

    private DecisionOption[] SlotOptions(MatchState state, PlayCardAction play, ITargetSpec spec)
    {
        var def = state.Cards.GetDefinition(play.Card);
        var options = new List<DecisionOption>();
        foreach (var target in EnumerateTargetCombinations(state, [spec], Teams, play.Card,
                     def.ManaColors.Select(MagicKeywords.ProtectionColors.SymbolToName).ToArray()))
        {
            var option = target switch
            {
                { Cards: [var c], Stack.Count: 0, Players.Count: 0 } => new DecisionOption("c:" + c.Value.ToString(CultureInfo.InvariantCulture),
                    state.Cards.GetDefinition(c).Name, c),
                { Cards.Count: 0, Stack: [var s], Players.Count: 0 } => new DecisionOption("s:" + s.Value.ToString(CultureInfo.InvariantCulture),
                    state.Stack.FirstOrDefault(entry => entry.Id == s) is { } entry ? state.Cards.GetDefinition(entry.SourceCard).Name : "spell"),
                { Cards.Count: 0, Stack.Count: 0, Players: [var p] } => new DecisionOption("p:" + p.Value.ToString(CultureInfo.InvariantCulture), p.ToString()),
                { Cards.Count: 0, Stack.Count: 0, Players.Count: 0 } => new DecisionOption(AskTargets.NoTarget, "no target"),
                _ => null,
            };
            if (option is not null && options.All(existing => existing.Id != option.Id)) options.Add(option);
        }
        return options.ToArray();
    }

    private void AskForTarget(MatchState state, AskTargets.Announced announced, IEffectRuntime runtime)
    {
        var play = AskTargets.ToAction(announced);
        var specs = AskedTargetSpecs(state, play)!;
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), play.Player, DecisionKind.ChooseTarget,
            $"Choose target {announced.Slot + 1} of {specs.Count}: {specs[announced.Slot].Describe()}.",
            AskedTargetOptions(state, announced, specs), 1, 1, AskTargets.Encode(announced)));
    }

    private void StartAskingTargets(MatchState state, PlayCardAction play, IEffectRuntime runtime) =>
        AskForTarget(state, new AskTargets.Announced(play.Player.Value, play.Card.Value, AskTargets.WithoutMode(play.ChosenModes).ToArray(), 0, [], [], []), runtime);

    private static AskTargets.Announced WithAnswer(AskTargets.Announced announced, string chosen)
    {
        if (chosen == AskTargets.NoTarget) return announced with { Slot = announced.Slot + 1 };
        var value = chosen.Length > 2 ? long.Parse(chosen.AsSpan(2), NumberStyles.None, CultureInfo.InvariantCulture) : 0;
        return chosen[0] switch
        {
            'c' => announced with { Slot = announced.Slot + 1, Cards = [.. announced.Cards, value] },
            's' => announced with { Slot = announced.Slot + 1, Stack = [.. announced.Stack, value] },
            'p' => announced with { Slot = announced.Slot + 1, Players = [.. announced.Players, value] },
            _ => announced with { Slot = announced.Slot + 1 },
        };
    }

    private string? AskedTargetAnswerError(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        if (AskTargets.Decode(request) is not { } announced || AskedTargetSpecs(state, AskTargets.ToAction(announced)) is not { } specs
            || announced.Slot >= specs.Count)
            return "This spell can no longer be cast with these modes.";
        if (answer.SelectedOptionIds is not [var chosen] || request.Options.All(option => option.Id != chosen))
            return "Choose one of the offered targets.";
        var next = WithAnswer(announced, chosen);
        if (next.Slot < specs.Count) return null;
        // The whole cast as an action naming its targets, judged by every rule such an action always met
        // ("another target creature", "a third target creature" ...).
        var whole = Validate(state, AskTargets.ToAction(next));
        return whole.Accepted ? null : whole.Error;
    }

    private DecisionValidation ApplyAskedTarget(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var next = WithAnswer(AskTargets.Decode(request)!, answer.SelectedOptionIds[0]); // Bound and validated before execution.
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        var play = AskTargets.ToAction(next);
        if (next.Slot < AskedTargetSpecs(state, play)!.Count) AskForTarget(state, next, runtime);
        else CastCard(state, play, runtime);
        return DecisionValidation.Ok;
    }
}
