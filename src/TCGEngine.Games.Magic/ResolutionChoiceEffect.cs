// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// An instruction that asks its controller one question while it resolves (a choice that is not a target, CR 608.2d) and is
/// the whole program of a trigger or an activation. The resolution waits on the stack (suspended) until the answer; the
/// answer is validated against the options recomputed from the current state, then <see cref="Apply"/> performs it.
/// </summary>
internal abstract class ResolutionChoiceEffect : EffectComponent
{
    internal abstract string Prompt(MatchState state, PlayerId controller);
    internal abstract DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source);

    /// <summary>The options for this resolution (a question about one of its targets overrides this).</summary>
    internal virtual DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser) =>
        Options(state, chooser, resolution.Source);
    internal virtual int MinSelections(int options) => 1;
    internal virtual int MaxSelections(int options) => 1;
    /// <summary>The selection floor when it depends on the game (Mind Sludge's Swamp count).</summary>
    internal virtual int MinSelectionsFor(MatchState state, AbilityResolution resolution, int options) => MinSelections(options);
    /// <summary>The selection cap when it depends on the game (Marshal's Anthem's kicked count).</summary>
    internal virtual int MaxSelectionsFor(MatchState state, AbilityResolution resolution, int options) => MaxSelections(options);
    internal virtual DecisionKind Kind => DecisionKind.ChooseCard;
    /// <summary>The question shows cards in its controller's library (they become visible to that player).</summary>
    internal virtual bool LooksAtLibrary => false;
    /// <summary>With exactly one option and no choice to make, the instruction is performed without a question.</summary>
    internal virtual bool AutoSingle => false;
    internal abstract void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected);

    /// <summary>
    /// The cards this answer puts into a hand, a library, a graveyard or exile, exactly as <see cref="Apply"/> moves them, for
    /// Oathbreaker 906.10's held question (MagicRules.OathbreakerZoneMoves.cs); empty for a choice whose moves are not read.
    /// </summary>
    internal virtual IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller, IReadOnlyList<string> selected) => [];

    /// <summary>Instructions that run after the answer ("If you do, ..."), through the ordinary resolution path.</summary>
    internal virtual IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) => [];

    /// <summary>What happens when there is nothing to choose from.</summary>
    internal virtual void NoOptions(EffectContext context) { }

    /// <summary>Who answers: the controller, or (ward) the event's player.</summary>
    internal virtual PlayerId? ChooserOf(AbilityResolution resolution) => resolution.Controller;

    /// <summary>Who answers right now, for questions whose chooser depends on the state (PileSplitEffect).</summary>
    internal virtual PlayerId? ChooserOf(MatchState state, AbilityResolution resolution) => ChooserOf(resolution);

    public override void Resolve(EffectContext context)
    {
        if (ChooserOf(context.State, context.Resolution) is not { } chooser || !context.State.TryGetPlayer(chooser, out var answering) || answering.HasLost) return;
        var options = Options(context.State, context.Resolution, chooser);
        if (options.Length == 0)
        {
            NoOptions(context);
            return;
        }
        if (AutoSingle && options.Length == 1 && MinSelections(1) == 1 && FollowUp([options[0].Id]).Count == 0)
        {
            Apply(context.State, context.Runtime, chooser, [options[0].Id]);
            return;
        }
        var question = new DecisionRequest(context.Runtime.NewDecisionId(), chooser, Kind, Prompt(context.State, chooser),
            options, MinSelectionsFor(context.State, context.Resolution, options.Length),
            MaxSelectionsFor(context.State, context.Resolution, options.Length), ResolutionChoice.KeyFor(context.Resolution));
        context.Resolution.SuspendForDecision(question.Id);
        context.Runtime.CreateDecision(question);
    }

    internal static CardInstanceId CardOf(string option) =>
        new(long.Parse(option[(option.IndexOf(':') + 1)..], NumberStyles.None, CultureInfo.InvariantCulture));
}

internal static class ResolutionChoice
{
    internal const string Prefix = "magic.resolution-choice:";
    internal static string KeyFor(AbilityResolution resolution) => $"{Prefix}{resolution.Id.Value}";
    internal static bool IsChoice(DecisionRequest question) => question.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    /// <summary>
    /// The program's resolution choice: its only instruction, or its last one after instructions that ask nothing (those
    /// have already been performed when the question is open, so the answer only finishes the program).
    /// </summary>
    internal static ResolutionChoiceEffect? Trailing(IReadOnlyList<IEffect> effects) =>
        effects.Count > 0 && effects[^1] is ResolutionChoiceEffect last
        && effects.Take(effects.Count - 1).All(effect => !ExactTriggerBody.IsQuestion(effect) && effect is not CompositeEffect and not ChooseOneEffect)
            ? last : null;

    /// <summary>
    /// The instruction of <paramref name="entry"/> that asked <paramref name="question"/>: its only choice, wherever it stands,
    /// or among several the one with this question.
    /// </summary>
    internal static ResolutionChoiceEffect? WaitingIn(MatchState state, StackEntry entry, DecisionRequest question)
    {
        var choices = NestedProgram.All(entry.Resolution.Ability.Effects).OfType<ResolutionChoiceEffect>().ToArray();
        return choices.Length < 2 ? choices.FirstOrDefault()
            : choices.FirstOrDefault(choice => choice.ChooserOf(state, entry.Resolution) == question.Player && Asks(state, entry, choice, question));
    }

    internal static StackEntry? EntryFor(MatchState state, DecisionRequest question)
    {
        var entry = state.Stack.LastOrDefault();
        // Every kind of choice waits the same way in a spell: a list of the kinds known here refused the others' answers.
        return entry is { Kind: StackItemKind.TriggeredAbility or StackItemKind.ActivatedAbility or StackItemKind.Spell, Countered: false }
            && entry.Resolution.Controller == entry.Controller
            && WaitingIn(state, entry, question) is { } effect && effect.ChooserOf(state, entry.Resolution) == question.Player
            && state.TryGetPlayer(question.Player, out var player) && !player.HasLost
            && entry.Resolution.Id.Value > 0 && question.AbilityId == KeyFor(entry.Resolution)
            && entry.Resolution.SuspendedDecision == question.Id ? entry : null;
    }

    internal static ResolutionChoiceEffect? Current(MatchState state, DecisionRequest question) =>
        EntryFor(state, question) is { } waiting && WaitingIn(state, waiting, question) is { } effect
        && Asks(state, waiting, effect, question) ? effect : null;

    private static bool Asks(MatchState state, StackEntry waiting, ResolutionChoiceEffect effect, DecisionRequest question) =>
        question.Kind == effect.Kind && question.Prompt == effect.Prompt(state, question.Player)
        && effect.Options(state, waiting.Resolution, question.Player) is var options && question.Options.SequenceEqual(options)
        && question.MinSelections == effect.MinSelectionsFor(state, waiting.Resolution, options.Length)
        && question.MaxSelections == effect.MaxSelectionsFor(state, waiting.Resolution, options.Length)
        && !question.RequiresOrdering && question.MoveToZone is null && !question.TapOnArrival;

    internal static bool OffersLibraryCard(MatchState state, DecisionRequest question, CardInstanceId card) =>
        question.Options.Any(option => option.Card == card) && Current(state, question) is { LooksAtLibrary: true };

    internal static DecisionValidation Validate(MatchState state, DecisionRequest question, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(question, answer);
        if (!shape.Success) return shape;
        return Current(state, question) is not null
            && answer.SelectedOptionIds.Distinct(StringComparer.Ordinal).Count() == answer.SelectedOptionIds.Count
            ? DecisionValidation.Ok
            : DecisionValidation.Fail("The resolving instruction is no longer waiting for this answer.");
    }
}

/// <summary>"return a/an [another] permanent / creature / land you control to its owner's hand" (a choice on resolution, not a target).</summary>
internal sealed class ReturnOwnPermanentEffect(string kind, bool excludeSource = false, bool optional = false) : ResolutionChoiceEffect
{
    internal string PermanentKind { get; } = kind;
    internal bool ExcludeSource { get; } = excludeSource;
    internal bool Optional { get; } = optional;
    public override string Id => $"return-own:{PermanentKind}" + (ExcludeSource ? ":another" : "") + (Optional ? ":may" : "");
    public override string Describe() => (Optional ? "you may return " : "return ")
        + (ExcludeSource ? "another " : "a ") + PermanentKind + " you control to its owner's hand";
    internal override string Prompt(MatchState state, PlayerId controller) =>
        (Optional ? "You may return " : "Return ") + (ExcludeSource ? "another " : "a ")
        + PermanentKind + " you control to its owner's hand.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var cards = state.Battlefields.Where(card => card.Controller == controller
                && (!ExcludeSource || card.Id != source) && OwnPermanentKinds.Matches(state, card, PermanentKind))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption($"card:{card.Id.Value}", state.Cards.GetDefinition(card.Id).Name, card.Id))
            .ToList();
        if (Optional)
        {
            if (cards.Count == 0) return [];
            cards.Add(new DecisionOption(DecisionOptions.Decline, "Do not return a permanent"));
        }
        return [.. cards];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen] || chosen == DecisionOptions.Decline) return;
        var card = state.Cards.Get(CardOf(chosen));
        runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Hand, card.Owner));
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller, IReadOnlyList<string> selected) =>
        selected is [var chosen] && chosen != DecisionOptions.Decline ? [(CardOf(chosen), ZoneKind.Hand)] : [];
}

/// <summary>
/// "Sacrifice it unless you return a &lt;subject&gt; you control to its owner's hand." (Karoo cycle):
/// on resolution the controller either returns one matching permanent or sacrifices the source itself.
/// </summary>
internal sealed class KarooReturnOrSacrificeEffect(string subject) : ResolutionChoiceEffect
{
    private CardInstanceId? _source;

    internal string Subject { get; } = subject.Trim();
    public override string Id => $"karoo-return-or-sacrifice:{Subject}";
    public override string Describe() => $"sacrifice this permanent unless you return a {Subject} you control to its owner's hand";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        _source is { } source
            ? $"Return a {Subject} you control to its owner's hand, or sacrifice {state.Cards.GetDefinition(source).Name}?"
            : $"Return a {Subject} you control to its owner's hand, or sacrifice this permanent?";

    internal override bool AutoSingle => true;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        _source = source;
        var test = PermanentSubject.Read(Subject);
        return
        [
            .. state.Battlefields
                .Where(card => card.Controller == controller && test is not null && test(state, card, controller))
                .OrderBy(card => card.Id.Value)
                .Select(card => new DecisionOption($"card:{card.Id.Value}", state.Cards.GetDefinition(card.Id).Name, card.Id)),
            new DecisionOption(DecisionOptions.Decline, "Sacrifice this permanent"),
        ];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is [var chosen] && chosen != DecisionOptions.Decline)
        {
            var card = state.Cards.Get(CardOf(chosen));
            runtime.Log($"{card.Owner} returns {state.Cards.GetDefinition(card.Id).Name} to their hand.");
            runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Hand, card.Owner));
            return;
        }
        SacrificeSource(state, runtime, _source);
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller, IReadOnlyList<string> selected) =>
        selected is [var chosen] && chosen != DecisionOptions.Decline
            ? [(CardOf(chosen), ZoneKind.Hand)]
            : _source is { } source ? [(source, ZoneKind.Graveyard)] : [];

    internal override void NoOptions(EffectContext context) => SacrificeSource(context.State, context.Runtime, context.Resolution.Source);

    private static void SacrificeSource(MatchState state, IEffectRuntime runtime, CardInstanceId? source)
    {
        if (source is { } id && state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield })
            Sacrifices.One(runtime, id);
    }
}

/// <summary>
/// Scry N (CR 701.22) as the last instruction of a longer program: one question that splits the looked-at
/// cards into an ordered top and an ordered bottom part ((N+1)·N! options).
/// </summary>
internal sealed class ScryChoiceEffect(int count, IReadOnlyList<IEffect>? then = null) : ResolutionChoiceEffect
{
    internal int Count { get; } = count;
    /// <summary>"Scry 1, then draw a card.": instructions performed after the answer (FollowUp).</summary>
    internal IReadOnlyList<IEffect> Then { get; } = then ?? [];
    public override string Id => Then.Count == 0 ? $"scry-choice:{Count}" : $"scry-choice:{Count}:then:{string.Join("+", Then.Select(effect => effect.Id))}";
    public override string Describe() => Then.Count == 0 ? $"scry {Count}" : $"scry {Count}, then " + string.Join(", then ", Then.Select(effect => effect.Describe()));
    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) => Then;
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override bool LooksAtLibrary => true;

    private CardInstanceId[] Top(MatchState state, PlayerId controller) =>
        state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order.Take(Count).ToArray();

    internal override string Prompt(MatchState state, PlayerId controller) =>
        $"Scry {Count}: " + string.Join("; ", Top(state, controller).Select((card, index) => $"{index + 1} — {state.Cards.GetDefinition(card).Name}"))
        + ". Choose which stay on top (in order) and which go to the bottom (in order).";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var cards = Top(state, controller);
        var options = new List<DecisionOption>();
        for (var mask = (1 << cards.Length) - 1; mask >= 0; mask--)
        {
            var top = Enumerable.Range(1, cards.Length).Where(index => (mask & (1 << (index - 1))) != 0).ToArray();
            var bottom = Enumerable.Range(1, cards.Length).Where(index => (mask & (1 << (index - 1))) == 0).ToArray();
            foreach (var topOrder in Permutations(top))
                foreach (var bottomOrder in Permutations(bottom))
                    options.Add(new DecisionOption($"top:{string.Join(',', topOrder)};bottom:{string.Join(',', bottomOrder)}",
                        $"Top: {Names(state, cards, topOrder)}; bottom: {Names(state, cards, bottomOrder)}",
                        cards[(topOrder.Length > 0 ? topOrder[0] : bottomOrder[0]) - 1]));
        }
        return [.. options];
    }

    private static string Names(MatchState state, CardInstanceId[] cards, int[] order) =>
        order.Length == 0 ? "—" : string.Join(", ", order.Select(index => state.Cards.GetDefinition(cards[index - 1]).Name));

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        runtime.ReportPlayerAction(controller, "scry");
        var cards = Top(state, controller);
        var parts = selected[0].Split(';');
        CardInstanceId[] Part(string part) => [.. part[(part.IndexOf(':') + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(index => cards[int.Parse(index, CultureInfo.InvariantCulture) - 1])];
        runtime.ReorderLibraryPrefix(controller, cards, Part(parts[0]), Part(parts[1]));
    }

    private static IEnumerable<int[]> Permutations(int[] values)
    {
        if (values.Length == 0) { yield return []; yield break; }
        foreach (var first in values)
            foreach (var tail in Permutations(values.Where(value => value != first).ToArray()))
                yield return new[] { first }.Concat(tail).ToArray();
    }
}

/// <summary>
/// Surveil N (CR 701.25a) as a spell's closing instruction: the top N cards, each put into the graveyard or kept, the kept ones
/// in any order on top. One option per split and order of the kept cards.
/// </summary>
internal sealed class SurveilChoiceEffect(int count) : ResolutionChoiceEffect
{
    internal int Count { get; } = count;
    public override string Id => $"surveil-choice:{Count}";
    public override string Describe() => $"surveil {Count}";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override bool LooksAtLibrary => true;

    private CardInstanceId[] Top(MatchState state, PlayerId controller) =>
        state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order.Take(Count).ToArray();

    internal override string Prompt(MatchState state, PlayerId controller) =>
        $"Surveil {Count}: " + string.Join("; ", Top(state, controller).Select((card, index) => $"{index + 1} — {state.Cards.GetDefinition(card).Name}"))
        + ". Choose which go to your graveyard and the order of those that stay on top.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var cards = Top(state, controller);
        var options = new List<DecisionOption>();
        for (var mask = (1 << cards.Length) - 1; mask >= 0; mask--)
        {
            var top = Enumerable.Range(1, cards.Length).Where(index => (mask & (1 << (index - 1))) != 0).ToArray();
            var graveyard = Enumerable.Range(1, cards.Length).Where(index => (mask & (1 << (index - 1))) == 0).ToArray();
            foreach (var topOrder in Permutations(top))
                options.Add(new DecisionOption($"top:{string.Join(',', topOrder)};graveyard:{string.Join(',', graveyard)}",
                    $"Top: {Names(state, cards, topOrder)}; graveyard: {Names(state, cards, graveyard)}",
                    cards[(topOrder.Length > 0 ? topOrder[0] : graveyard[0]) - 1]));
        }
        return [.. options];
    }

    private static string Names(MatchState state, CardInstanceId[] cards, int[] order) =>
        order.Length == 0 ? "—" : string.Join(", ", order.Select(index => state.Cards.GetDefinition(cards[index - 1]).Name));

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        runtime.ReportPlayerAction(controller, "surveil");
        var cards = Top(state, controller);
        var parts = selected[0].Split(';');
        CardInstanceId[] Part(string part) => [.. part[(part.IndexOf(':') + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(index => cards[int.Parse(index, CultureInfo.InvariantCulture) - 1])];
        var kept = Part(parts[0]);
        foreach (var card in Part(parts[1])) runtime.MoveCard(card, ZoneId.Of(ZoneKind.Graveyard, state.Cards.Get(card).Owner));
        if (kept.Length > 1) runtime.ReorderLibraryPrefix(controller, cards.Where(kept.Contains).ToArray(), kept, []);
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller, IReadOnlyList<string> selected)
    {
        var cards = Top(state, controller);
        var parts = selected is [var only] ? only.Split(';') : [];
        if (parts.Length != 2) return [];
        return parts[1][(parts[1].IndexOf(':') + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(index => int.TryParse(index, NumberStyles.None, CultureInfo.InvariantCulture, out var at) && at >= 1 && at <= cards.Length
                ? cards[at - 1] : default)
            .Where(card => card.IsValid).Select(card => (card, ZoneKind.Graveyard)).ToArray();
    }

    private static IEnumerable<int[]> Permutations(int[] values)
    {
        if (values.Length == 0) { yield return []; yield break; }
        foreach (var first in values)
            foreach (var tail in Permutations(values.Where(value => value != first).ToArray()))
                yield return new[] { first }.Concat(tail).ToArray();
    }
}

/// <summary>"look at the top N cards of your library, then put them back in any order" (N from 2 to 4).</summary>
internal sealed class LookAndOrderTopEffect(int count) : ResolutionChoiceEffect
{
    internal int Count { get; } = count;
    public override string Id => $"look-order-top:{Count}";
    public override string Describe() => $"look at the top {Count} cards of your library, then put them back in any order";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override bool LooksAtLibrary => true;
    internal override bool AutoSingle => true;

    private static CardInstanceId[] Top(MatchState state, PlayerId controller, int count) =>
        state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order.Take(count).ToArray();

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Put these cards back on top in any order (first is the new top): "
        + string.Join("; ", Top(state, controller, Count).Select((card, index) => $"{index + 1} — {state.Cards.GetDefinition(card).Name}"));

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var cards = Top(state, controller, Count);
        _ = source;
        return [.. Permutations(Enumerable.Range(1, cards.Length).ToArray())
            .Select(order => new DecisionOption("order:" + string.Join(',', order), "Top to bottom: " + string.Join(", ", order), cards[order[0] - 1]))];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        var cards = Top(state, controller, Count);
        var order = selected[0]["order:".Length..].Split(',').Select(index => cards[int.Parse(index, CultureInfo.InvariantCulture) - 1]).ToArray();
        if (cards.Length > 1) runtime.ReorderLibraryPrefix(controller, cards, order, []);
    }

    private static IEnumerable<int[]> Permutations(int[] values)
    {
        if (values.Length == 0) { yield return []; yield break; }
        foreach (var first in values)
            foreach (var tail in Permutations(values.Where(value => value != first).ToArray()))
                yield return new[] { first }.Concat(tail).ToArray();
    }
}

/// <summary>Bolster N (CR 701.39): N +1/+1 counters on a creature with the least toughness among those its controller controls.</summary>
internal sealed class BolsterEffect(int amount) : ResolutionChoiceEffect
{
    internal int Amount { get; } = amount;
    public override string Id => $"bolster:{Amount}";
    public override string Describe() => $"bolster {Amount}";
    internal override bool AutoSingle => true;
    internal override string Prompt(MatchState state, PlayerId controller) => $"Bolster {Amount}: choose a creature with the least toughness.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var creatures = state.Battlefields.Where(card => card.Controller == controller
            && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)).ToArray();
        if (creatures.Length == 0) return [];
        var least = creatures.Min(card => MagicRules.ToughnessOf(state, card));
        return [.. creatures.Where(card => MagicRules.ToughnessOf(state, card) == least).OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption($"card:{card.Id.Value}", state.Cards.GetDefinition(card.Id).Name, card.Id))];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) =>
        runtime.AddCounter(CardOf(selected[0]), MagicCounters.PlusOnePlusOne, Amount);
}

/// <summary>
/// Amass [type] N (CR 701.47a): if you don't control an Army creature, create a 0/0 black [type] Army creature token first; then
/// put N +1/+1 counters on an Army creature you control (asked only when there is more than one).
/// </summary>
internal sealed class AmassEffect(string type, int amount) : ResolutionChoiceEffect
{
    internal string Type { get; } = type;
    internal int Amount { get; } = amount;
    public override string Id => $"amass:{Type}:{Amount}";
    public override string Describe() => $"amass {Type}s {Amount}";
    internal override bool AutoSingle => true;
    internal override string Prompt(MatchState state, PlayerId controller) => $"Amass {Amount}: choose an Army you control.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        [.. state.Battlefields.Where(card => card.Controller == controller && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
                && MagicRules.HasCurrentSubtype(state, card.Id, "Army")).OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption($"card:{card.Id.Value}", state.Cards.GetDefinition(card.Id).Name, card.Id))];

    internal override void NoOptions(EffectContext context)
    {
        var before = context.State.Battlefields.Select(card => card.Id).ToHashSet();
        if (SpellInterpreter.ReadBody($"Create a 0/0 black {Type} Army creature token.") is not { } token) return;
        foreach (var effect in token.Effects) EffectExecutor.Execute(effect, context);
        var army = Options(context.State, context.Controller, context.Resolution.Source)
            .FirstOrDefault(option => option.Card is { } id && !before.Contains(id));
        if (army?.Card is { } created) context.Runtime.AddCounter(created, MagicCounters.PlusOnePlusOne, Amount);
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) =>
        runtime.AddCounter(CardOf(selected[0]), MagicCounters.PlusOnePlusOne, Amount);
}

/// <summary>
/// "~ explores" (CR 701.44a): reveal the top card of your library. A land card goes into your hand; otherwise the exploring
/// creature gets a +1/+1 counter and you may put the revealed card into your graveyard (asked only then).
/// </summary>
internal sealed class ExploreSourceEffect : ResolutionChoiceEffect
{
    private const string Graveyard = "explore:graveyard", Keep = "explore:keep";
    public override string Id => "explore-source";
    public override string Describe() => "explores";
    internal override bool LooksAtLibrary => true;
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override string Prompt(MatchState state, PlayerId controller) => "Put the explored card into your graveyard?";

    private static CardInstanceId? Top(MatchState state, PlayerId controller) =>
        state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order is { Count: > 0 } library ? library[0] : null;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        Top(state, controller) is { } top && !state.Cards.GetDefinition(top).HasType(MagicCardTypes.Land)
            ? [new DecisionOption(Graveyard, $"Put {state.Cards.GetDefinition(top).Name} into your graveyard"),
                new DecisionOption(Keep, $"Leave {state.Cards.GetDefinition(top).Name} on top")]
            : [];

    // A land card is put into the hand; an empty library reveals nothing, which is not a land (the counter still comes).
    internal override void NoOptions(EffectContext context)
    {
        if (Top(context.State, context.Controller) is { } land)
        {
            context.Runtime.Log($"{context.Controller} reveals {context.State.Cards.GetDefinition(land).Name} and puts it into their hand (explore).");
            context.Runtime.MoveCard(land, ZoneId.Of(ZoneKind.Hand, context.Controller));
            return;
        }
        Grow(context.State, context.Runtime, context.Resolution.Source);
    }

    private static void Grow(MatchState state, IEffectRuntime runtime, CardInstanceId source)
    {
        if (state.Cards.TryGet(source) is { Zone.Kind: ZoneKind.Battlefield }) runtime.AddCounter(source, MagicCounters.PlusOnePlusOne, 1);
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) => [new ExploreFinish(selected[0] == Graveyard)];

    // The counter and the chosen destination, performed after the answer through the ordinary resolution path.
    private sealed class ExploreFinish(bool toGraveyard) : EffectComponent
    {
        public override string Id => "explore-finish:" + toGraveyard;
        public override string Describe() => toGraveyard ? "put the revealed card into the graveyard" : "leave the revealed card on top";
        public override void Resolve(EffectContext context)
        {
            Grow(context.State, context.Runtime, context.Resolution.Source);
            if (toGraveyard && Top(context.State, context.Controller) is { } top)
                context.Runtime.MoveCard(top, ZoneId.Of(ZoneKind.Graveyard, context.State.Cards.Get(top).Owner));
        }
    }
}

/// <summary>
/// "That creature explores" of an entry watcher (Captain Janeway): explore for the arriving
/// creature (the event object), not the watcher's source. The library question and the counter
/// follow ExploreSourceEffect; only the counter's recipient differs.
/// </summary>
internal sealed class ExploreArrivalEffect : ResolutionChoiceEffect
{
    private const string Graveyard = "explore:graveyard", Keep = "explore:keep";
    public override string Id => "explore-arrival";
    public override string Describe() => "that creature explores";
    internal override bool LooksAtLibrary => true;
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override string Prompt(MatchState state, PlayerId controller) => "Put the explored card into your graveyard?";

    private static CardInstanceId? Top(MatchState state, PlayerId controller) =>
        state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order is { Count: > 0 } library ? library[0] : null;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        Top(state, controller) is { } top && !state.Cards.GetDefinition(top).HasType(MagicCardTypes.Land)
            ? [new DecisionOption(Graveyard, $"Put {state.Cards.GetDefinition(top).Name} into your graveyard"),
                new DecisionOption(Keep, $"Leave {state.Cards.GetDefinition(top).Name} on top")]
            : [];

    internal override void NoOptions(EffectContext context)
    {
        if (Top(context.State, context.Controller) is { } land)
        {
            context.Runtime.Log($"{context.Controller} reveals {context.State.Cards.GetDefinition(land).Name} and puts it into their hand (explore).");
            context.Runtime.MoveCard(land, ZoneId.Of(ZoneKind.Hand, context.Controller));
            return;
        }
        Grow(context.State, context.Runtime, context.Resolution);
    }

    private static void Grow(MatchState state, IEffectRuntime runtime, AbilityResolution resolution)
    {
        if (resolution.EventController is { Object: var arriving } && arriving.IsValid
            && state.Cards.TryGet(arriving) is { Zone.Kind: ZoneKind.Battlefield })
            runtime.AddCounter(arriving, MagicCounters.PlusOnePlusOne, 1);
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) => [new ExploreArrivalFinish(selected[0] == Graveyard)];

    private sealed class ExploreArrivalFinish(bool toGraveyard) : EffectComponent
    {
        public override string Id => "explore-arrival-finish:" + toGraveyard;
        public override string Describe() => toGraveyard ? "put the revealed card into the graveyard" : "leave the revealed card on top";
        public override void Resolve(EffectContext context)
        {
            Grow(context.State, context.Runtime, context.Resolution);
            if (toGraveyard && Top(context.State, context.Controller) is { } top)
                context.Runtime.MoveCard(top, ZoneId.Of(ZoneKind.Graveyard, context.State.Cards.Get(top).Owner));
        }
    }
}

/// <summary>"populate" (CR 701.30a): create a token that's a copy of a creature token you control (asked when there are several).</summary>
internal sealed class PopulateEffect : ResolutionChoiceEffect
{
    public override string Id => "populate";
    public override string Describe() => "populate";
    internal override bool AutoSingle => true;
    internal override string Prompt(MatchState state, PlayerId controller) => "Populate: choose a creature token you control to copy.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        [.. state.Battlefields.Where(card => card.Controller == controller && card.IsToken && !card.IsFaceDown
                && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)).OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption($"card:{card.Id.Value}", state.Cards.GetDefinition(card.Id).Name, card.Id))];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (state.Cards.TryGet(CardOf(selected[0])) is not { Zone.Kind: ZoneKind.Battlefield } copied) return;
        var token = runtime.CreateToken(copied.DefinitionId, controller, ZoneId.Battlefield);
        runtime.Log($"{controller} populates: a copy of {state.Cards.GetDefinition(token.Id).Name}.");
    }
}

internal static class OwnPermanentKinds
{
    /// <summary>"creature", "land", "artifact", "enchantment", "permanent", "nontoken creature", "nonartifact creature",
    /// "creature or land", "another creature" (with <paramref name="exclude"/>).</summary>
    internal static bool Matches(MatchState state, CardInstance card, string kind) => kind switch
    {
        "permanent" => true,
        "nontoken creature" => !card.IsToken && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature),
        "nonartifact creature" => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
            && !MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Artifact),
        "creature or land" => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature) || MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land),
        "creature" => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature),
        "land" => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land),
        "artifact" => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Artifact),
        "enchantment" => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Enchantment),
        // Any other subject PermanentSubject reads ("green creature", "Goblin", "untapped land"), judged for its controller.
        _ => PermanentSubject.Read(kind) is { } test && test(state, card, card.Controller),
    };

    /// <summary>A kind this module performs: one of <see cref="Known"/> or a subject PermanentSubject reads.</summary>
    internal static bool IsKnown(string kind) => Known.Contains(kind) || PermanentSubject.Read(kind) is not null;

    internal static readonly HashSet<string> Known = new(StringComparer.Ordinal)
    {
        "permanent", "nontoken creature", "nonartifact creature", "creature or land", "creature", "land", "artifact", "enchantment",
    };

    internal static DecisionOption[] Options(MatchState state, PlayerId controller, string kind, CardInstanceId? exclude) =>
    [
        .. state.Battlefields.Where(card => card.Controller == controller && card.Id != exclude && Matches(state, card, kind))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption($"card:{card.Id.Value}", state.Cards.GetDefinition(card.Id).Name, card.Id)),
    ];
}

/// <summary>
/// "sacrifice a &lt;kind&gt; [other than ~]" (a choice on resolution, not a target), optionally "If you can't, ~ deals N damage
/// to you", and "you may sacrifice a &lt;kind&gt;. If you do, &lt;instructions&gt;".
/// </summary>
internal sealed class SacrificeOwnPermanentEffect(string kind, bool excludeSource, int failDamage, bool optional, IReadOnlyList<IEffect> then)
    : ResolutionChoiceEffect
{
    private CardInstanceId? _source;
    internal string PermanentKind { get; } = kind;
    internal bool ExcludeSource { get; } = excludeSource;
    internal int FailDamage { get; } = failDamage;
    internal bool Optional { get; } = optional;
    internal IReadOnlyList<IEffect> Then { get; } = then;

    public override string Id => $"sacrifice-own:{PermanentKind}:{(ExcludeSource ? "other" : "any")}:{FailDamage}:{(Optional ? "may" : "must")}:"
        + string.Join("+", Then.Select(effect => effect.Id));
    public override string Describe() => (Optional ? "you may sacrifice a " : "sacrifice a ") + PermanentKind
        + (ExcludeSource ? " other than this" : "") + (Then.Count > 0 ? "; if you do, " + string.Join(" and ", Then.Select(e => e.Describe())) : "");
    internal override string Prompt(MatchState state, PlayerId controller) =>
        (Optional ? "You may sacrifice a " : "Sacrifice a ") + PermanentKind + (ExcludeSource ? " other than this permanent." : ".");
    internal override int MinSelections(int options) => Optional ? 0 : 1;
    internal override bool AutoSingle => !Optional;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        OwnPermanentKinds.Options(state, controller, PermanentKind, ExcludeSource ? source : null);

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is [var chosen]) Sacrifices.Together(runtime, [CardOf(chosen)]);
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller, IReadOnlyList<string> selected) =>
        selected is [var chosen] ? [(CardOf(chosen), ZoneKind.Graveyard)] : [];

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) => selected.Count == 1 ? Then : [];

    internal override void NoOptions(EffectContext context)
    {
        if (FailDamage > 0)
            context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source, context.Controller, context.Controller, FailDamage));
    }
}

/// <summary>
/// "you may discard a card. If you do, &lt;instructions&gt;": the card is chosen on resolution (or none), and only a discard
/// performs the rest (CR 608.2c).
/// </summary>
internal sealed class MayDiscardThenEffect(IReadOnlyList<IEffect> then) : ResolutionChoiceEffect
{
    internal IReadOnlyList<IEffect> Then { get; } = then;
    public override string Id => "may-discard-then:" + string.Join("+", Then.Select(effect => effect.Id));
    public override string Describe() => "you may discard a card; if you do, " + string.Join(" and ", Then.Select(effect => effect.Describe()));
    internal override string Prompt(MatchState state, PlayerId controller) => "You may discard a card.";
    internal override int MinSelections(int options) => 0;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
    [
        .. state.Zone(ZoneId.Of(ZoneKind.Hand, controller)).Order
            .Select(card => new DecisionOption($"card:{card.Value}", state.Cards.GetDefinition(card).Name, card)),
    ];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is [var chosen]) runtime.DiscardCardsTogether([CardOf(chosen)]);
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller, IReadOnlyList<string> selected) =>
        selected is [var chosen] ? [(CardOf(chosen), ZoneKind.Graveyard)] : [];

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) => selected.Count == 1 ? Then : [];
}

/// <summary>
/// "You may put a land card from your hand onto the battlefield [tapped]." in a spell (Growth Spiral, Broken Bond): the land is
/// chosen on resolution, or none. Putting a land onto the battlefield is not playing a land (CR 305.4).
/// </summary>
internal sealed class PutLandFromHandChoiceEffect(bool tapped) : ResolutionChoiceEffect
{
    internal bool Tapped { get; } = tapped;
    public override string Id => Tapped ? "put-land-from-hand:tapped" : "put-land-from-hand";
    public override string Describe() => "you may put a land card from your hand onto the battlefield" + (Tapped ? " tapped" : "");
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "You may put a land card from your hand onto the battlefield" + (Tapped ? " tapped." : ".");
    internal override int MinSelections(int options) => 0;
    internal override int MaxSelections(int options) => Math.Min(1, options);

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
    [
        .. state.Zone(ZoneId.Of(ZoneKind.Hand, controller)).Order
            .Where(card => state.Cards.GetDefinition(card).HasType(MagicCardTypes.Land))
            .Select(card => new DecisionOption($"card:{card.Value}", state.Cards.GetDefinition(card).Name, card)),
    ];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen]) return;
        if (Tapped) runtime.MoveCardToBattlefieldTapped(CardOf(chosen));
        else runtime.MoveCard(CardOf(chosen), ZoneId.Battlefield);
    }
}

/// <summary>"untap up to N lands" (any lands, chosen on resolution).</summary>
internal sealed class UntapUpToLandsEffect(int count) : ResolutionChoiceEffect
{
    internal int Count { get; } = count;
    public override string Id => $"untap-up-to-lands:{Count}";
    public override string Describe() => $"untap up to {Count} lands";
    internal override string Prompt(MatchState state, PlayerId controller) => $"Untap up to {Count} lands.";
    internal override int MinSelections(int options) => 0;
    internal override int MaxSelections(int options) => Math.Min(Count, options);

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
    [
        .. state.Battlefields.Where(card => card.IsTapped && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption($"card:{card.Id.Value}", state.Cards.GetDefinition(card.Id).Name, card.Id)),
    ];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        foreach (var chosen in selected) runtime.Untap(CardOf(chosen));
    }
}

/// <summary>
/// Ward—Pay N life / Ward—Discard a card (CR 702.21): the targeting player pays the cost or their spell or ability is
/// countered. The event's player answers.
/// </summary>
internal sealed class WardCostEffect(int life, bool discard) : ResolutionChoiceEffect
{
    internal int Life { get; } = life;
    internal bool Discard { get; } = discard;
    public override string Id => Discard ? "ward-cost:discard" : $"ward-cost:life:{Life}";
    public override string Describe() => Discard ? "ward—discard a card" : $"ward—pay {Life} life";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override PlayerId? ChooserOf(AbilityResolution resolution) => resolution.EventController?.Player;
    internal override string Prompt(MatchState state, PlayerId controller) => Discard
        ? "Ward: discard a card, or your spell or ability is countered."
        : $"Ward: pay {Life} life, or your spell or ability is countered.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
    [
        .. Discard
            ? state.Zone(ZoneId.Of(ZoneKind.Hand, controller)).Order
                .Select(card => new DecisionOption($"card:{card.Value}", $"Discard {state.Cards.GetDefinition(card).Name}", card))
            : state.Player(controller).Life >= Life ? [new DecisionOption("pay", $"Pay {Life} life")] : [],
        new DecisionOption(DecisionOptions.Decline, "Do not pay (it is countered)"),
    ];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is ["pay"]) runtime.LoseLife(controller, Life);
        else if (selected is [var card] && card.StartsWith("card:", StringComparison.Ordinal)) runtime.DiscardCardsTogether([CardOf(card)]);
    }

    /// <summary>The discarded card, as <see cref="Apply"/> discards it (Oathbreaker 906.10's held question).</summary>
    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller, IReadOnlyList<string> selected) =>
        selected is [var card] && card.StartsWith("card:", StringComparison.Ordinal) ? [(CardOf(card), ZoneKind.Graveyard)] : [];

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected is [DecisionOptions.Decline] ? [new CounterWardedTargeterEffect()] : [];
}

/// <summary>
/// "&lt;instructions&gt; or &lt;instructions&gt;" chosen on resolution (Fabricate N, CR 702.123: "put N +1/+1 counters on it or
/// create N 1/1 colorless Servo artifact creature tokens"): the controller picks one side and only that side happens.
/// </summary>
internal sealed class EitherOrEffect(string first, IReadOnlyList<IEffect> firstEffects, string second, IReadOnlyList<IEffect> secondEffects)
    : ResolutionChoiceEffect
{
    internal IReadOnlyList<IEffect> First { get; } = firstEffects;
    internal IReadOnlyList<IEffect> Second { get; } = secondEffects;
    public override string Id => "either-or:" + string.Join("+", First.Select(effect => effect.Id)) + "|" + string.Join("+", Second.Select(effect => effect.Id));
    public override string Describe() => first + " or " + second;
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override string Prompt(MatchState state, PlayerId controller) => $"Choose one: {first}, or {second}.";
    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        [new("first", first), new("second", second)];
    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }
    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected is ["first"] ? First : selected is ["second"] ? Second : [];
}
