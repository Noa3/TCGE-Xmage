// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Kinship (Morningtide): "At the beginning of your upkeep, you may look at the top card of your
/// library. If it shares a creature type with ~, you may reveal it. If you do, &lt;tail&gt;."
/// The look is private; only a sharing top card offers the reveal question, and the tail runs
/// through the ordinary resolution path when the card is revealed.
/// </summary>
internal static partial class KinshipTrigger
{
    [GeneratedRegex(@"\AKinship - At the beginning of your upkeep, you may look at the top card of your library\. If it shares a creature type with (?<name>[^,]+), you may reveal it\. If you do, (?<tail>.+)\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static TriggeredAbility? Read(XmageCard card, string text, int index)
    {
        var line = text.Trim();
        if (Line().Match(line) is not { Success: true } match) return null;
        if (!IsSelf(match.Groups["name"].Value, card.Name)) return null;
        var tailText = match.Groups["tail"].Value;
        if (ReadTail(tailText, card.Name) is not { Count: > 0 } tail) return null;
        // The stored text drops the ability word so step collection reads "your upkeep" as the
        // controller's own turn (MagicRules.CollectStepTriggers).
        return new TriggeredAbility($"{card.Id}:trigger{index}", "Kinship", TriggerType.OnTurnStart,
            [], [], [new KinshipRevealEffect(tail, tailText.Trim().TrimEnd('.'))], AbilityWords.Strip(line),
            [], needsOnBattlefield: true, step: nameof(MagicPhase.Upkeep));
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnTurnStart, Step: nameof(MagicPhase.Upkeep), Targets.Count: 0, Costs.Count: 0,
            Effects: [KinshipRevealEffect reveal] }
        && definition.OracleText.Split('$').Select(field => field.Trim()).Any(field =>
            Line().Match(field) is { Success: true } match
            && AbilityWords.Strip(field) == ability.Text
            && IsSelf(match.Groups["name"].Value, definition.Name)
            && ReadTail(match.Groups["tail"].Value, definition.Name) is { Count: > 0 } tail
            && reveal.Tail.Select(effect => effect.Id).SequenceEqual(tail.Select(effect => effect.Id)));

    private static bool IsSelf(string named, string cardName) =>
        named == cardName
        || cardName.IndexOf(',') is var comma && comma > 0 && cardName[..comma] == named;

    /// <summary>The "If you do, ..." sentence as ordinary trigger/spell instructions.</summary>
    internal static IReadOnlyList<IEffect>? ReadTail(string tail, string cardName)
    {
        var body = tail.Trim();
        if (ExactTriggerBody.Read(body, cardName) is { Count: > 0 } exact) return exact;
        var sentence = char.ToUpperInvariant(body[0]) + body[1..];
        if (!sentence.EndsWith('.')) sentence += ".";
        return SpellInterpreter.ReadBody(sentence) is { Targets.Count: 0, Effects.Count: > 0 } program
            ? program.Effects : null;
    }

    /// <summary>Whether the top card shares a creature type with the source (changeling counts on either side).</summary>
    internal static bool Shares(MatchState state, CardInstanceId source, CardInstanceId top)
    {
        if (state.Cards.TryGet(source) is not { } sourceCard
            || state.Cards.TryGet(top) is null) return false;
        var sourceDefinition = state.Cards.GetDefinition(source);
        var topDefinition = state.Cards.GetDefinition(top);
        if (!topDefinition.HasType(MagicCardTypes.Creature)) return false;
        if (CreatureTypes.Read(sourceDefinition.Types).Count > 0
            && topDefinition.HasKeyword(MagicKeywords.Changeling)) return true;
        // A creature type printed on the top card that the source currently has (its own types,
        // a granted changeling, or Maskwood Nexus all count).
        return CreatureTypes.Read(topDefinition.Types)
            .Any(type => CountSubtypePermanents.MatchesSubtype(sourceCard, sourceDefinition, type, state));
    }
}

/// <summary>"you may look at the top card of your library. If it shares a creature type with this
/// creature, you may reveal it": the reveal question, with the kinship tail as its follow-up.</summary>
internal sealed class KinshipRevealEffect(IReadOnlyList<IEffect> tail, string tailText) : ResolutionChoiceEffect
{
    internal IReadOnlyList<IEffect> Tail { get; } = tail;
    internal string TailText { get; } = tailText;

    public override string Id => "kinship:reveal:" + string.Join("|", Tail.Select(effect => effect.Id));
    public override string Describe() =>
        $"look at the top card of your library; if it shares a creature type with this creature, you may reveal it. If you do, {TailText}";

    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "The top card of your library shares a creature type with this creature. Reveal it?";

    private static CardInstanceId? Top(MatchState state, PlayerId player) =>
        state.Zone(ZoneId.Of(ZoneKind.Library, player)).Order is { Count: > 0 } library ? library[0] : null;

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser) =>
        Top(state, chooser) is { } top && KinshipTrigger.Shares(state, resolution.Source, top)
            ? [
                new DecisionOption($"reveal:{top.Value}", $"Reveal {state.Cards.GetDefinition(top).Name}", top),
                new DecisionOption(DecisionOptions.Decline, "Don't reveal it"),
            ]
            : [];

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    internal override void NoOptions(EffectContext context)
    {
        if (Top(context.State, context.Controller) is not null)
            context.Log($"{context.Controller} looks at the top card of their library; it shares no creature type with this creature.");
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected.Count > 0 && selected[0].StartsWith("reveal:", StringComparison.Ordinal))
            runtime.Log($"{controller} reveals {state.Cards.GetDefinition(CardOf(selected[0])).Name}.");
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected.Count > 0 && selected[0].StartsWith("reveal:", StringComparison.Ordinal) ? Tail : [];
}
