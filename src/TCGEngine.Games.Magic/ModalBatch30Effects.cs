// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class ModalBatch30Targets
{
    internal static readonly TargetSpec PlaneswalkerYouControl = new("target planeswalker you control",
        (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
            && card.Controller == chooser && MagicRules.HasCurrentType(state, id, MagicCardTypes.Planeswalker));

    internal static readonly TargetSpec NonlandPermanent = new("target nonland permanent",
        (state, _, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
            && MagicCardTypes.IsPermanent(MagicRules.CurrentTypeSymbols(state, id))
            && !MagicRules.HasCurrentType(state, id, MagicCardTypes.Land));

    internal static readonly TargetSpec CreatureWithNoCounters = new("target creature with no counters on it",
        (state, chooser, id) => MagicTargets.Creature.IsLegalTarget(state, id, chooser)
            && state.Cards.TryGet(id) is { } card && !card.Counters.Any(counter => counter.Amount > 0));

    internal static readonly TargetSpec PirateCardInYourGraveyard = new("target Pirate card in your graveyard",
        (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard, IsToken: false } card
            && card.Owner == chooser
            && CountSubtypePermanents.HasSubtype(state.Cards.GetDefinition(id), "Pirate"));
}

/// <summary>Token specs named by batch 30 modal modes.</summary>
internal static class ModalBatch30Tokens
{
    internal static readonly TokenDefinitionSpec Scion = TokenDefinitionReader.Read(
        "Create a 1/1 colorless Eldrazi Scion creature token with \"Sacrifice this creature: Add {C}.\"")!;
    internal static readonly TokenDefinitionSpec Warrior =
        TokenDefinitionReader.Read("Create a 1/1 red Warrior creature token.")!;
}

/// <summary>"Remove up to three counters from target creature." (Heartless Act).</summary>
internal sealed class RemoveUpToThreeCountersChoiceEffect : ResolutionChoiceEffect
{
    private CardInstanceId _target;

    public override string Id => "remove-up-to-three-counters";
    public override string Describe() => "remove up to three counters from target creature";
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Choose the counters to remove from that creature.";
    internal override int MinSelections(int options) => 1;
    internal override int MaxSelections(int options) => 1;

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        _target = resolution.Targets.Count > 0 ? resolution.Targets[0] : CardInstanceId.None;
        if (_target == CardInstanceId.None || state.Cards.TryGet(_target) is not { Zone.Kind: ZoneKind.Battlefield } card)
            return [];
        var types = card.Counters.Where(counter => counter.Amount > 0)
            .GroupBy(counter => counter.Type, StringComparer.Ordinal)
            .Select(group => (Type: group.Key, Amount: group.Sum(counter => counter.Amount)))
            .OrderBy(item => item.Type, StringComparer.Ordinal)
            .ToArray();
        if (types.Length == 0) return [];
        var options = new List<DecisionOption>
        {
            new(DecisionOptions.Decline, "Remove no counters"),
        };
        var counts = new int[types.Length];
        void Enumerate(int index, int remaining)
        {
            if (index == types.Length)
            {
                if (counts.Sum() == 0) return;
                var parts = types.Select((type, i) => counts[i] > 0 ? $"{type.Type}={counts[i].ToString(CultureInfo.InvariantCulture)}" : null)
                    .Where(part => part is not null).ToArray();
                var label = "Remove " + string.Join(" and ", types.Select((type, i) =>
                    counts[i] > 0 ? $"{counts[i]} {type.Type}" : null).Where(part => part is not null)) + " counter(s)";
                options.Add(new DecisionOption("remove:" + string.Join(";", parts), label));
                return;
            }
            for (var amount = 0; amount <= Math.Min(types[index].Amount, remaining); amount++)
            {
                counts[index] = amount;
                Enumerate(index + 1, remaining - amount);
            }
            counts[index] = 0;
        }
        Enumerate(0, 3);
        return options.ToArray();
    }

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var choice] || choice == DecisionOptions.Decline || _target == CardInstanceId.None) return;
        if (!choice.StartsWith("remove:", StringComparison.Ordinal)
            || state.Cards.TryGet(_target) is not { Zone.Kind: ZoneKind.Battlefield } card) return;
        var removed = 0;
        foreach (var part in choice["remove:".Length..].Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = part.LastIndexOf('=');
            if (equals <= 0 || !int.TryParse(part[(equals + 1)..], NumberStyles.None, CultureInfo.InvariantCulture,
                    out var count) || count <= 0) continue;
            var type = part[..equals];
            var take = Math.Min(count, card.CounterTotal(type));
            if (take <= 0) continue;
            new RemoveCountersCost(type, take).Pay(card);
            removed += take;
        }
        if (removed > 0) runtime.Log($"Removed {removed} counter(s) from {state.Cards.GetDefinition(card.Id).Name}.");
    }
}

/// <summary>"Destroy all artifacts with mana value 3 or less." (Brotherhood's End).</summary>
internal sealed class DestroyArtifactsManaValueOrLessEffect(int maximumManaValue) : EffectComponent
{
    internal int MaximumManaValue { get; } = maximumManaValue;
    public override string Id => FormattableString.Invariant($"destroy-artifacts-mana-value-or-less:{MaximumManaValue}");
    public override string Describe() => $"destroy all artifacts with mana value {MaximumManaValue} or less";

    public override void Resolve(EffectContext context)
    {
        var artifacts = context.State.Battlefields
            .Where(card => MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Artifact)
                && MagicPermanentManaValue.Of(context.State, card) <= MaximumManaValue)
            .Select(card => card.Id)
            .ToArray();
        foreach (var id in artifacts)
            context.Runtime.DestroyPermanent(id, Describe());
        var destroyed = artifacts.Count(id => context.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield });
        if (destroyed > 0) context.Log($"{destroyed} artifact(s) were destroyed.");
    }
}

/// <summary>"Target planeswalker you control deals damage equal to its loyalty to target creature or planeswalker an opponent controls." (Compel Brutality).</summary>
internal sealed class PlaneswalkerLoyaltyDamageEffect : EffectComponent
{
    public override string Id => "planeswalker-loyalty-damage";
    public override string Describe() =>
        "The first target planeswalker deals damage equal to its loyalty to the second target.";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } source
            || context.TargetOrNull(1) is not { Zone.Kind: ZoneKind.Battlefield } recipient
            || source.Id == recipient.Id
            || !MagicRules.HasCurrentType(context.State, source.Id, MagicCardTypes.Planeswalker)
            || !CreaturePowerDamageEffect.IsRecipientType(context.State, recipient.Id, allowsPlaneswalker: true)) return;
        var loyalty = source.CounterTotal(MagicCounters.Loyalty);
        if (loyalty <= 0) return;
        MagicRules.DealSourceDamageToPermanent(context.State, context.Runtime, source.Id, recipient.Id, loyalty, Describe());
    }
}

/// <summary>"Target player mills five cards, then puts each Goblin card milled this way into their hand." (Grub's Command).</summary>
internal sealed class TargetPlayerMillsFiveTakeGoblinsEffect : EffectComponent
{
    public override string Id => "target-player-mill-five-take-goblins";
    public override string Describe() =>
        "target player mills five cards, then puts each Goblin card milled this way into their hand";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { HasLost: false } target) return;
        var top = context.State.Zone(ZoneId.Of(ZoneKind.Library, target.Id)).Order.Take(5)
            .Where(id => context.State.Cards.TryGet(id) is { IsToken: false }).ToArray();
        if (top.Length == 0) return;
        var goblins = top.Where(id => CountSubtypePermanents.HasSubtype(
            context.State.Cards.GetDefinition(id), "Goblin")).ToArray();
        context.Runtime.MillCardsTogether(target.Id, top);
        foreach (var id in goblins)
        {
            if (context.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Graveyard } card) continue;
            context.Runtime.MoveCard(id, ZoneId.Of(ZoneKind.Hand, target.Id));
        }
        context.Log($"{target.Id} mills {top.Length} card(s) and puts {goblins.Length} Goblin card(s) into their hand.");
    }
}

/// <summary>"Discard your hand, then draw cards equal to the number of cards in target opponent's hand." (Borrowed Knowledge).</summary>
internal sealed class DiscardHandDrawTargetOpponentHandEffect : EffectComponent
{
    public override string Id => "discard-hand-draw-target-opponent-hand";
    public override string Describe() =>
        "discard your hand, then draw cards equal to the number of cards in target opponent's hand";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { HasLost: false } target) return;
        var hand = context.State.Cards.InZone(ZoneId.Of(ZoneKind.Hand, context.Controller))
            .Where(card => !card.IsToken).Select(card => card.Id).ToArray();
        if (hand.Length > 0) context.Runtime.DiscardCardsTogether(hand);
        var draw = context.State.Zone(ZoneId.Of(ZoneKind.Hand, target.Id)).Count;
        if (draw > 0) context.Runtime.DrawCard(context.Controller, draw);
        context.Log($"{context.Controller} discards {hand.Length} card(s) and draws {draw} card(s).");
    }
}

/// <summary>"Discard your hand, then draw cards equal to the number of cards discarded this way." (Borrowed Knowledge).</summary>
internal sealed class DiscardHandDrawDiscardedCountEffect : EffectComponent
{
    public override string Id => "discard-hand-draw-discarded-count";
    public override string Describe() =>
        "discard your hand, then draw cards equal to the number of cards discarded this way";

    public override void Resolve(EffectContext context)
    {
        var hand = context.State.Cards.InZone(ZoneId.Of(ZoneKind.Hand, context.Controller))
            .Where(card => !card.IsToken).Select(card => card.Id).ToArray();
        if (hand.Length > 0) context.Runtime.DiscardCardsTogether(hand);
        if (hand.Length > 0) context.Runtime.DrawCard(context.Controller, hand.Length);
        context.Log($"{context.Controller} discards {hand.Length} card(s) and draws {hand.Length} card(s).");
    }
}

/// <summary>"Exile target nonland permanent, then return it to the battlefield tapped under its owner's control." (Eldrazi Confluence).</summary>
internal sealed class ExileAndReturnTappedEffect : EffectComponent
{
    public override string Id => "exile-and-return-tapped";
    public override string Describe() =>
        "exile target nonland permanent, then return it to the battlefield tapped under its owner's control";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var id = target.Id;
        var exile = ZoneId.Of(ZoneKind.Exile, target.Owner);
        context.Runtime.MoveCard(id, exile);
        if (context.State.Cards.TryGet(id) is not { } card || card.Zone != exile || !Flicker.CanReturn(context.State, card)) return;
        card.Controller = card.Owner;
        context.Runtime.MoveCardToBattlefieldTapped(id);
        if (context.State.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } returned)
            context.Log($"{context.State.Cards.GetDefinition(id).Name} returns tapped.");
    }
}

/// <summary>"Target opponent exiles a creature/enchantment they control." (Debt to the Kami, Early Winter).</summary>
internal sealed class TargetOpponentExilesPermanentEffect(string kind, bool opponentsOnly = true) : ResolutionChoiceEffect
{
    internal string Kind { get; } = kind;
    internal bool OpponentsOnly { get; } = opponentsOnly;
    public override string Id => (OpponentsOnly ? "target-opponent-exiles:" : "target-player-exiles:") + Kind;
    public override string Describe() => $"target {(OpponentsOnly ? "opponent" : "player")} exiles a {Kind} they control";
    internal override string Prompt(MatchState state, PlayerId controller) => $"Choose a {Kind} you control to exile.";
    internal override int MinSelections(int options) => 1;
    internal override int MaxSelections(int options) => 1;
    internal override bool AutoSingle => true;
    internal override PlayerId? ChooserOf(AbilityResolution resolution) =>
        resolution.PlayerTargets is [var target, ..] ? target : resolution.Controller;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        if (PermanentSubject.Read(Kind) is not { } matches) return [];
        return state.Battlefields
            .Where(card => card.Controller == controller && matches(state, card, controller))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption($"card:{card.Id.Value.ToString(CultureInfo.InvariantCulture)}",
                state.Cards.GetDefinition(card.Id).Name, card.Id))
            .ToArray();
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen]) return;
        var id = CardOf(chosen);
        if (state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } card || card.Controller != controller) return;
        runtime.MoveCard(id, ZoneId.Of(ZoneKind.Exile, card.Owner));
        runtime.Log($"{controller} exiles {state.Cards.GetDefinition(id).Name}.");
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller,
        IReadOnlyList<string> selected) =>
        selected is [var chosen] ? [(CardOf(chosen), ZoneKind.Exile)] : [];
}

/// <summary>"Destroy each creature with an odd/even number of words in its name." (Oddly Uneven).</summary>
internal sealed class DestroyCreaturesByNameWordParityEffect(bool odd) : EffectComponent
{
    internal bool Odd { get; } = odd;
    public override string Id => Odd ? "destroy-creatures-odd-word-names" : "destroy-creatures-even-word-names";
    public override string Describe() => $"destroy each creature with an {(Odd ? "odd" : "even")} number of words in its name";

    public override void Resolve(EffectContext context)
    {
        var doomed = context.State.Battlefields
            .Where(card => MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature))
            .Where(card => context.State.Cards.GetDefinition(card.Id).Name
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length % 2 == (Odd ? 1 : 0))
            .Select(card => card.Id)
            .ToArray();
        foreach (var id in doomed)
            context.Runtime.DestroyPermanent(id, Describe());
        var destroyed = doomed.Count(id => context.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield });
        if (destroyed > 0) context.Log($"{destroyed} creature(s) were destroyed.");
    }
}
