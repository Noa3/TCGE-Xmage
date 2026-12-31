// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Cascade (CR 702.85a): "When you cast this spell, exile cards from the top of your library until you exile a nonland card
/// whose mana value is less than this spell's mana value. You may cast it without paying its mana cost. Put the exiled cards
/// on the bottom of your library in a random order." The trigger is bound to the spell as it is cast (MagicRules.CompleteSpellCast)
/// and never collected from the battlefield. The free cast is a validated resolution choice whose options are the hit card's
/// legal casts; MagicRules.ApplyResolutionChoice casts it during the resolution (CR 608.2g).
/// </summary>
internal static partial class Cascade
{
    [GeneratedRegex(@"\A[Dd]iscover (?<n>\d{1,2})\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex DiscoverSentence();

    /// <summary>"Discover N." as a whole body.</summary>
    internal static CascadeEffect? ReadDiscover(string body) => DiscoverSentence().Match(body.Trim()) is { Success: true } match
        ? new CascadeEffect(int.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture)) : null;

    internal const string FreeCastChoice = "magic.free-cast";
    internal const string ExiledPrefix = "magic.cascade-exiled:";
    internal const string OfferPrefix = "magic.free-cast-offer:";

    [GeneratedRegex(@"\ACascade(?<more>(?:, cascade)*)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    /// <summary>"Cascade, cascade" is two instances (CR 702.85c), each its own trigger.</summary>
    internal static int Instances(string line) => Line().Match(line.Trim()) is { Success: true } match
        ? 1 + match.Groups["more"].Value.Split(", cascade").Length - 1 : 0;

    internal static TriggeredAbility Ability(string cardId, int index, string text, int instance = 0) =>
        new(instance == 0 ? $"{cardId}:cascade{index}" : $"{cardId}:cascade{index}-{instance}", "Cascade", TriggerType.OnSpellCast, [], [], [new CascadeEffect()], text,
            [new SelfCastOnlyCondition()], needsOnBattlefield: false, step: "");

    internal static bool IsCascade(TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnSpellCast, Effects: [CascadeEffect], Conditions: [SelfCastOnlyCondition], Targets.Count: 0 };

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        IsCascade(ability) && definition.OracleText.Split('$').Any(field => IsLine(field) && field.Trim() == ability.Text);

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(FreeCastChoice, StringComparer.Ordinal) == true;

    internal static bool IsOffered(CardInstance card) => card.Zone.Kind == ZoneKind.Exile
        && card.Tags.Any(tag => tag.StartsWith(OfferPrefix, StringComparison.Ordinal));

    internal static string Exiled(CardInstanceId source) => ExiledPrefix + source.Value.ToString(CultureInfo.InvariantCulture);
    internal static string Offer(CardInstanceId source) => OfferPrefix + source.Value.ToString(CultureInfo.InvariantCulture);

    internal static CardInstance? Hit(MatchState state, PlayerId controller, CardInstanceId source) =>
        state.Cards.InZone(ZoneId.Of(ZoneKind.Exile, controller)).FirstOrDefault(card => card.Tags.Contains(Offer(source)));

    /// <summary>The legal casts of a card offered for free: no targets, or one card or player target (CR 601.2c).</summary>
    internal static List<DecisionOption> CastOptions(MatchState state, PlayerId controller, CardInstanceId card)
    {
        var options = new List<DecisionOption>();
        var definition = state.Cards.GetDefinition(card);
        if (SilenceOpponentsThisTurnEffect.Bars(state, controller)
            || AuraAttachment.IsAura(definition) || definition.HasType(MagicCardTypes.Land)) return options;
        var specs = definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery)
            ? SpellInterpreter.Read(definition, new MagicMana.ManaCost(0, Array.Empty<MagicColors>()))?.Targets
            : Array.Empty<ITargetSpec>();
        switch (specs)
        {
            case null: break;
            case []: options.Add(new DecisionOption("cast", $"Cast {definition.Name}", card)); break;
            case [var spec]:
                foreach (var target in spec.GetLegalTargets(state, controller))
                    options.Add(new DecisionOption(FormattableString.Invariant($"cast:card:{target.Value}"),
                        $"Cast {definition.Name} targeting {state.Cards.GetDefinition(target).Name}", card));
                var players = spec switch
                {
                    DamageTargetSpec damage => damage.GetLegalPlayerTargets(state, controller),
                    PlayerTargetSpec player => player.GetLegalPlayerTargets(state, controller),
                    _ => [],
                };
                foreach (var player in players)
                    options.Add(new DecisionOption(FormattableString.Invariant($"cast:player:{player.Value}"),
                        $"Cast {definition.Name} targeting {player}", card));
                break;
        }
        return options;
    }

    /// <summary>The targets of a chosen "cast" option, or null for any other option.</summary>
    internal static (IReadOnlyList<CardInstanceId> Targets, IReadOnlyList<PlayerId> Players)? TargetsOf(IReadOnlyList<string> selected)
    {
        if (selected is not [var option] || !option.StartsWith("cast", StringComparison.Ordinal)) return null;
        if (option == "cast") return ([], []);
        var parts = option.Split(':');
        if (parts.Length != 3 || !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var value)) return null;
        return parts[1] == "player" ? ([], [new PlayerId((int)value)]) : ([new CardInstanceId(value)], []);
    }

    /// <summary>The chosen cast: the hit card and its targets, or null for "decline".</summary>
    internal static (CardInstanceId Card, IReadOnlyList<CardInstanceId> Targets, IReadOnlyList<PlayerId> Players)? CastOf(
        MatchState state, PlayerId controller, CardInstanceId source, IReadOnlyList<string> selected)
    {
        if (selected is not [var option] || !option.StartsWith("cast", StringComparison.Ordinal) || Hit(state, controller, source) is not { } hit)
            return null;
        if (option == "cast") return (hit.Id, [], []);
        var parts = option.Split(':');
        if (parts.Length != 3 || !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var value)) return null;
        return parts[1] == "player" ? (hit.Id, [], [new PlayerId((int)value)]) : (hit.Id, [new CardInstanceId(value)], []);
    }
}

/// <summary>Never met from an event: the cascade trigger is bound to its own spell as that spell is cast.</summary>
public sealed class SelfCastOnlyCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) => false;
    public string Describe() => "you cast this spell";
}

/// <summary>
/// Cascade, or Discover N (CR 701.57a: "exile until a nonland card with mana value N or less; cast it without paying its mana
/// cost or put it into your hand; the rest go to the bottom in a random order").
/// </summary>
internal sealed class CascadeEffect(int? discover = null) : ResolutionChoiceEffect
{
    internal int? Discover { get; } = discover;
    public override string Id => Discover is { } n ? FormattableString.Invariant($"discover:{n}") : "cascade";
    public override string Describe() => Discover is { } n ? FormattableString.Invariant($"discover {n}") : "cascade";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;

    internal override string Prompt(MatchState state, PlayerId controller) => Discover is null
        ? "Cascade: cast the exiled card without paying its mana cost?"
        : "Discover: cast the exiled card without paying its mana cost, or put it into your hand.";

    public override void Resolve(EffectContext context)
    {
        var source = context.Resolution.Source;
        var value = Discover is { } limit ? limit + 1 : context.State.Cards.GetDefinition(source).ManaValue;
        var library = context.State.Zone(ZoneId.Of(ZoneKind.Library, context.Controller));
        while (library.Order.Count > 0)
        {
            var top = library.Order[0];
            context.Runtime.MoveCard(top, ZoneId.Of(ZoneKind.Exile, context.State.Cards.Get(top).Owner));
            var exiled = context.State.Cards.Get(top);
            exiled.Tags.Add(Cascade.Exiled(source));
            var definition = context.State.Cards.GetDefinition(top);
            if (!definition.HasType(MagicCardTypes.Land) && definition.ManaValue < value)
            {
                exiled.Tags.Add(Cascade.Offer(source));
                context.Log($"{(Discover is null ? "Cascade" : "Discover")} exiles {definition.Name}.");
                break;
            }
        }
        base.Resolve(context);
    }

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        if (Cascade.Hit(state, controller, source) is not { } hit) return [];
        var definition = state.Cards.GetDefinition(hit.Id);
        var options = Cascade.CastOptions(state, controller, hit.Id);
        options.Add(Discover is null ? new DecisionOption("decline", "Don't cast it", hit.Id)
            : new DecisionOption(FormattableString.Invariant($"hand:{hit.Id.Value}"), $"Put {definition.Name} into your hand", hit.Id));
        return [.. options];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (Discover is null || selected is not [var option] || !option.StartsWith("hand:", StringComparison.Ordinal)) return;
        var card = CardOf(option);
        if (state.Cards.TryGet(card) is not { Zone.Kind: ZoneKind.Exile } exiled) return;
        exiled.Tags.RemoveWhere(tag => tag.StartsWith(Cascade.OfferPrefix, StringComparison.Ordinal) || tag.StartsWith(Cascade.ExiledPrefix, StringComparison.Ordinal));
        runtime.MoveCard(card, ZoneId.Of(ZoneKind.Hand, exiled.Owner));
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) => [new CascadeBottomEffect()];

    internal override void NoOptions(EffectContext context) => CascadeBottomEffect.PutOnBottom(context);
}

/// <summary>The cards cascade exiled and did not cast go to the bottom of the library in a random order.</summary>
internal sealed class CascadeBottomEffect : EffectComponent
{
    public override string Id => "cascade-bottom";
    public override string Describe() => "put the exiled cards on the bottom of your library in a random order";
    public override void Resolve(EffectContext context) => PutOnBottom(context);

    internal static void PutOnBottom(EffectContext context)
    {
        var source = context.Resolution.Source;
        var tag = Cascade.Exiled(source);
        var exiled = context.State.Cards.All().Where(card => card.Tags.Contains(tag)).OrderBy(card => card.Id.Value).ToList();
        foreach (var card in exiled)
        {
            card.Tags.Remove(tag);
            card.Tags.Remove(Cascade.Offer(source));
        }
        var remaining = exiled.Where(card => card.Zone.Kind == ZoneKind.Exile).ToList();
        while (remaining.Count > 0)
        {
            var pick = remaining[context.Runtime.Rng.NextUnbiasedInt(remaining.Count)];
            remaining.Remove(pick);
            context.Runtime.MoveCard(pick.Id, ZoneId.Of(ZoneKind.Library, pick.Owner));
        }
    }
}

public sealed partial class MagicRules
{
    // CR 702.85a: the cascade trigger exists once the spell has become cast.
    private void BindCascade(MatchState state, CardInstanceId card, IEffectRuntime runtime)
    {
        if (state.Cards.TryGet(card) is not { Zone.Kind: ZoneKind.Stack, IsFaceDown: false }
            || state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == card) is not { } spell) return;
        foreach (var ability in _pool.GetTriggeredAbilities(state.Cards.GetDefinition(card)).Where(Cascade.IsCascade))
        {
            var pending = _triggers.BindSelfCast(spell, ability);
            _waitingTriggers.Add(pending);
            runtime.Log($"{pending.Controller} has a waiting trigger: Cascade");
        }
    }

    // The free cast a cascade answer chose, cast during that resolution (CR 608.2g).
    private void CastCascadeChoice(MatchState state, DecisionRequest request, StackEntry entry, IReadOnlyList<string> selected, IEffectRuntime runtime)
    {
        if (Cascade.CastOf(state, request.Player, entry.Resolution.Source, selected) is not var (card, targets, players)) return;
        var definition = state.Cards.GetDefinition(card);
        var play = new PlayCardAction
        {
            Player = request.Player, Card = card, Targets = targets, PlayerTargets = players,
            ChosenModes = RequiresX(definition) ? [Cascade.FreeCastChoice, XValue.Choice(0)] : [Cascade.FreeCastChoice],
        };
        if (!ValidateTargets(state, _pool.GetTargetSpecs(definition), play.Targets, [], request.Player, play.PlayerTargets).Accepted) return;
        CastCard(state, play, runtime);
        state.Cards.Get(card).Tags.RemoveWhere(tag => tag.StartsWith(Cascade.OfferPrefix, StringComparison.Ordinal)
            || tag.StartsWith(Cascade.ExiledPrefix, StringComparison.Ordinal));
    }
}
