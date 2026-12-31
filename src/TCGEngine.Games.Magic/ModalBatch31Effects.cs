// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Shared target specs for the batch 31 modal modes.</summary>
internal static class ModalBatch31Targets
{
    internal static readonly TargetSpec CaveCardInYourGraveyard = new("target Cave card in your graveyard",
        (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard, IsToken: false } card
            && card.Owner == chooser
            && state.Cards.GetDefinition(id).Types.Any(type => type.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Any(word => word.Equals("Cave", StringComparison.OrdinalIgnoreCase))));

    internal static readonly TargetSpec MulticoloredPermanentManaValueThreeOrLessInYourGraveyard =
        new("target multicolored permanent card with mana value 3 or less in your graveyard",
            (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard, IsToken: false } card
                && card.Owner == chooser
                && MagicCardTypes.IsPermanent(state.Cards.GetDefinition(id).Types)
                && state.Cards.GetDefinition(id) is var definition
                && MagicPermanentManaValue.OfDefinition(definition) <= 3
                && MagicRules.CurrentColorSymbols(state, id).Count > 1);

    internal static readonly TargetSpec HistoricPermanentInYourGraveyard = new("target historic permanent card in your graveyard",
        (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard, IsToken: false } card
            && card.Owner == chooser
            && state.Cards.GetDefinition(id) is var definition
            && MagicCardTypes.IsPermanent(definition.Types)
            && (definition.HasType(MagicCardTypes.Artifact) || definition.HasType("Legendary")
                || definition.HasType("Saga") || definition.Types.Any(type => type.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Contains("Saga", StringComparer.OrdinalIgnoreCase))));

    internal static readonly TargetSpec OwnCreatureCardPowerAtMostTwoInGraveyard =
        new("target creature card with power 2 or less in your graveyard",
            (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard, IsToken: false } card
                && card.Owner == chooser
                && state.Cards.GetDefinition(id) is var definition
                && definition.HasType(MagicCardTypes.Creature)
                && definition.Stats.Power <= 2);

    internal static readonly TargetSpec CreatureYouDontControl = new("target creature you don't control",
        (state, chooser, id) => MagicTargets.Creature.IsLegalTarget(state, id, chooser)
            && state.Cards.TryGet(id) is { } card && card.Controller != chooser);

    internal static readonly TargetSpec CreatureOrEnchantmentYouOwn = new("target creature or enchantment you own",
        (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
            && card.Owner == chooser
            && (MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
                || MagicRules.HasCurrentType(state, id, MagicCardTypes.Enchantment)));
}

/// <summary>Token specs named by batch 31 modal modes.</summary>
internal static class ModalBatch31Tokens
{
    internal static readonly TokenDefinitionSpec PhyrexianMite =
        TokenDefinitionReader.Read("Create a 1/1 colorless Phyrexian Mite artifact creature token with toxic 1 and \"This creature can't block.\"")!;
}

/// <summary>"Destroy all battles." (Final Act).</summary>
internal sealed class DestroyAllBattlesEffect : EffectComponent
{
    public override string Id => "destroy-all-battles";
    public override string Describe() => "destroy all battles";

    public override void Resolve(EffectContext context)
    {
        var battles = context.State.Battlefields
            .Where(card => MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Battle))
            .Select(card => card.Id).ToArray();
        foreach (var id in battles)
            context.Runtime.DestroyPermanent(id, Describe());
        var destroyed = battles.Count(id => context.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield });
        if (destroyed > 0) context.Log($"{destroyed} battle(s) were destroyed.");
    }
}

/// <summary>"Each opponent loses all counters." (Final Act).</summary>
internal sealed class EachOpponentLosesAllCountersEffect : EffectComponent
{
    private static readonly string[] PlayerCounterKeys =
        [MagicCounters.Poison, MagicCounters.Experience, Energy.Key, "rad"];

    public override string Id => "each-opponent-loses-all-counters";
    public override string Describe() => "each opponent loses all counters";

    public override void Resolve(EffectContext context)
    {
        var changed = 0;
        foreach (var opponent in context.State.OpponentsOf(context.Controller).Where(player => !player.HasLost).ToArray())
        {
            var removed = false;
            foreach (var key in PlayerCounterKeys)
            {
                var before = opponent.Resources[key];
                if (before <= 0) continue;
                opponent.Resources.Set(key, 0);
                context.Runtime.Emit(new ResourceChangedEvent(opponent.Id, key, before, 0));
                removed = true;
                changed++;
            }
            if (removed) context.Log($"{opponent.Id} loses all counters.");
        }
        if (changed == 0) context.Log("Each opponent had no counters to lose.");
    }
}

/// <summary>
/// "Return target ... card from your graveyard to the battlefield [tapped] [with a +1/+1 counter / with two
/// additional +1/+1 counters on it if it's a creature]." One bounded reanimation instruction used by several
/// single-mode spells and modal modes.
/// </summary>
internal sealed class ReturnGraveyardCardToBattlefieldEffect(TargetSpec spec, bool tapped = false,
    int plusOneCountersIfCreature = 0) : EffectComponent
{
    internal TargetSpec Spec { get; } = spec;
    internal bool Tapped { get; } = tapped;
    internal int PlusOneCountersIfCreature { get; } = plusOneCountersIfCreature;

    public override string Id => FormattableString.Invariant(
        $"return-graveyard-card-to-battlefield:{Spec.Describe()}:{Tapped}:{PlusOneCountersIfCreature}");
    public override string Describe() => "return the target card from your graveyard to the battlefield"
        + (Tapped ? " tapped" : "")
        + (PlusOneCountersIfCreature > 0 ? $" with {PlusOneCountersIfCreature} additional +1/+1 counter(s) on it if it's a creature" : "");

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { } target || !Spec.IsLegalTarget(context.State, target.Id, context.Controller))
        {
            context.Log("The target card is no longer in a legal graveyard.");
            return;
        }
        var definition = context.State.Cards.GetDefinition(target.Id);
        var creature = definition.HasType(MagicCardTypes.Creature);
        target.Controller = target.Owner;
        if (creature && PlusOneCountersIfCreature > 0)
            context.Runtime.MoveCardToBattlefieldWithCounters(target.Id,
                [(MagicCounters.PlusOnePlusOne, PlusOneCountersIfCreature)]);
        else if (Tapped)
            context.Runtime.MoveCardToBattlefieldTapped(target.Id);
        else
            context.Runtime.MoveCard(target.Id, ZoneId.Battlefield);
        if (Tapped && creature && PlusOneCountersIfCreature > 0 && target.Zone.Kind == ZoneKind.Battlefield)
            context.Runtime.Tap(target.Id);
        if (target.Zone.Kind != ZoneKind.Battlefield) target.Controller = target.Owner;
        context.Log($"Return {definition.Name} to the battlefield{(Tapped ? " tapped" : "")}.");
    }
}

/// <summary>"Return target creature you control and all Auras you control attached to it to their owner's hand." (Orzhov Charm).</summary>
internal sealed class ReturnTargetCreatureAndControlledAurasToHandEffect : EffectComponent
{
    public override string Id => "return-target-creature-and-controlled-auras-to-hand";
    public override string Describe() => "return target creature you control and all Auras you control attached to it to their owner's hand";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var auras = context.State.Battlefields
            .Where(card => card.AttachedTo == target.Id && card.Controller == context.Controller
                && AuraAttachment.IsAura(MagicRules.CurrentTypeSymbols(context.State, card.Id)))
            .Select(card => card.Id).ToArray();
        foreach (var aura in auras)
        {
            if (context.State.Cards.TryGet(aura) is not { } auraCard || auraCard.Zone.Kind != ZoneKind.Battlefield) continue;
            context.Runtime.MoveCard(aura, ZoneId.Of(ZoneKind.Hand, auraCard.Owner));
        }
        context.Runtime.MoveCard(target.Id, ZoneId.Of(ZoneKind.Hand, target.Owner));
        context.Log($"Return {MagicCardNames.Name(context, target)} and {auras.Length} Aura(s) to their owners' hands.");
    }
}

/// <summary>"Destroy target creature and you lose life equal to its toughness." (Orzhov Charm).</summary>
internal sealed class DestroyTargetAndLoseToughnessEffect : EffectComponent
{
    public override string Id => "destroy-target-and-lose-toughness-life";
    public override string Describe() => "destroy target creature; you lose life equal to its toughness";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var lastToughness = MagicRules.ToughnessOf(context.State, target);
        context.Runtime.DestroyPermanent(target.Id, "destroy target creature");
        var toughness = target.Zone.Kind == ZoneKind.Battlefield
            ? MagicRules.ToughnessOf(context.State, target) : lastToughness;
        if (toughness > 0) context.Runtime.LoseLife(context.Controller, toughness);
    }
}

/// <summary>"Target opponent exiles two cards from their hand." (Aim for the Head).</summary>
internal sealed class TargetOpponentExilesTwoFromHandEffect : ResolutionChoiceEffect
{
    public override string Id => "target-opponent-exiles-two-from-hand";
    public override string Describe() => "target opponent exiles two cards from their hand";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Choose two cards from your hand to exile.";

    internal override int MinSelections(int options) => Math.Min(2, options);
    internal override int MaxSelections(int options) => Math.Min(2, options);
    internal override bool AutoSingle => true;
    internal override PlayerId? ChooserOf(AbilityResolution resolution) =>
        resolution.PlayerTargets is [var target, ..] ? target : resolution.Controller;

    private static PlayerId? TargetOf(MatchState state, AbilityResolution resolution) =>
        resolution.PlayerTargets is [var target, ..] && state.TryGetPlayer(target, out var player) && !player.HasLost
            ? target : null;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];
    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        if (TargetOf(state, resolution) is not { } target) return [];
        return state.Zone(ZoneId.Of(ZoneKind.Hand, target)).Order
            .Where(id => state.Cards.TryGet(id) is { IsToken: false })
            .OrderBy(id => id.Value)
            .Select(id => new DecisionOption($"card:{id.Value.ToString(CultureInfo.InvariantCulture)}",
                state.Cards.GetDefinition(id).Name, id))
            .ToArray();
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        var cards = selected.Select(CardOf).ToArray();
        if (cards.Length == 0 || cards.Any(id => state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Hand }))
            return;
        runtime.ExileCardsTogether(cards);
        runtime.Log($"{controller} exiles {cards.Length} card(s) from their hand.");
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller,
        IReadOnlyList<string> selected) =>
        selected.Select(option => (CardOf(option), ZoneKind.Exile));

    internal override void NoOptions(EffectContext context) => context.Log("The targeted opponent has no cards in hand to exile.");
}

/// <summary>"Exile up to three target cards from a single graveyard." (Ebony Charm); "up to two" (Unlicensed Hearse).</summary>
internal sealed class CardsInSingleGraveyardTargetSpec(int maximum = 3) : ITargetSpec
{
    internal int Maximum { get; } = maximum;

    public string Describe() => Maximum == 3 ? "up to three target cards from a single graveyard"
        : $"up to {Maximum} target cards from a single graveyard";

    public IReadOnlyList<CardInstanceId> GetLegalTargets(MatchState state, PlayerId chooser) =>
        state.Cards.All()
            .Where(card => card.Zone.Kind == ZoneKind.Graveyard && !card.IsToken)
            .OrderBy(card => card.Zone.Owner?.Value ?? 0).ThenBy(card => card.Id.Value)
            .Select(card => card.Id).ToArray();

    internal static bool IsLegalCard(MatchState state, CardInstanceId id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard, IsToken: false };

    internal static bool HasShape(MatchState state, IReadOnlyList<CardInstanceId> cards,
        IReadOnlyList<StackItemId> stack, IReadOnlyList<PlayerId> players, int maximum = 3)
    {
        if (stack.Count != 0 || players.Count != 0 || cards.Count > maximum || cards.Distinct().Count() != cards.Count)
            return false;
        if (cards.Count == 0) return true;
        if (cards.Any(id => !IsLegalCard(state, id))) return false;
        return cards.Select(id => state.Cards.Get(id).Zone).Distinct().Count() == 1;
    }
}

/// <summary>"Exchange control of two target creatures/artifacts/enchantments." (Shifting Grift).</summary>
internal sealed class ExchangeControlOfTwoTargetsEffect : EffectComponent
{
    public override string Id => "exchange-control-of-two-targets";
    public override string Describe() => "exchange control of the two targets";

    public override void Resolve(EffectContext context)
    {
        if (context.Targets is not [var firstId, var secondId] || firstId == secondId) return;
        if (context.State.Cards.TryGet(firstId) is not { Zone.Kind: ZoneKind.Battlefield } first
            || context.State.Cards.TryGet(secondId) is not { Zone.Kind: ZoneKind.Battlefield } second) return;
        var firstController = first.Controller;
        var secondController = second.Controller;
        first.Controller = secondController;
        second.Controller = firstController;
        first.HasSummoningSickness = true;
        second.HasSummoningSickness = true;
        context.Log($"{context.Controller} exchanges control of {context.State.Cards.GetDefinition(first.Id).Name} and {context.State.Cards.GetDefinition(second.Id).Name}.");
    }
}

/// <summary>"Destroy all artifacts and creatures." (What Must Be Done).</summary>
internal sealed class DestroyAllArtifactsAndCreaturesEffect : EffectComponent
{
    public override string Id => "destroy-all-artifacts-and-creatures";
    public override string Describe() => "destroy all artifacts and creatures";

    public override void Resolve(EffectContext context)
    {
        var victims = context.State.Battlefields
            .Where(card => MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Artifact)
                || MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature))
            .Select(card => card.Id).ToArray();
        foreach (var id in victims)
            context.Runtime.DestroyPermanent(id, Describe());
        var destroyed = victims.Count(id => context.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield });
        context.Log($"{destroyed} artifact(s) and/or creature(s) were destroyed.");
    }
}

internal enum HandDiscardMatch { ColorlessNonland, Multicolored }

/// <summary>"Target opponent reveals their hand and discards all colorless nonland cards / all multicolored cards." (Shatter Assumptions).</summary>
internal sealed class TargetOpponentDiscardsMatchingHandEffect(HandDiscardMatch match) : EffectComponent
{
    internal HandDiscardMatch Match { get; } = match;

    public override string Id => "target-opponent-discards-hand:" + Match;
    public override string Describe() => "target opponent reveals their hand and discards all "
        + (Match == HandDiscardMatch.ColorlessNonland ? "colorless nonland cards" : "multicolored cards");

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { HasLost: false } target) return;
        var hand = context.State.Zone(ZoneId.Of(ZoneKind.Hand, target.Id)).Order
            .Where(id => context.State.Cards.TryGet(id) is { IsToken: false }).ToArray();
        context.Log($"{target.Id} reveals their hand: "
            + (hand.Length == 0 ? "no cards" : string.Join(", ", hand.Select(id => context.State.Cards.GetDefinition(id).Name))) + ".");
        var matches = hand.Where(id =>
        {
            var definition = context.State.Cards.GetDefinition(id);
            var colors = MagicRules.CurrentColorSymbols(context.State, id).Count;
            return Match switch
            {
                HandDiscardMatch.ColorlessNonland => colors == 0 && !definition.HasType(MagicCardTypes.Land),
                HandDiscardMatch.Multicolored => colors > 1,
                _ => false,
            };
        }).ToArray();
        if (matches.Length > 0) context.Runtime.DiscardCardsTogether(matches);
    }
}

/// <summary>"Look at the top three cards of target player's library, then put one back and the rest into that player's graveyard." (Dimir Charm).</summary>
internal sealed class DimirCharmKeepOneTopRestGraveyardEffect : ResolutionChoiceEffect
{
    public override string Id => "dimir-charm-keep-one-top-rest-graveyard";
    public override string Describe() =>
        "look at the top three cards of target player's library, then put one back and the rest into that player's graveyard";
    internal override DecisionKind Kind => DecisionKind.ChooseCard;
    internal override bool LooksAtLibrary => true;
    internal override bool AutoSingle => true;

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Choose one of the top cards to put back on top; the rest go to that player's graveyard.";

    private static PlayerId? TargetOf(MatchState state, AbilityResolution resolution) =>
        resolution.PlayerTargets is [var target, ..] && state.TryGetPlayer(target, out var player) && !player.HasLost
            ? target : null;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];
    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        if (TargetOf(state, resolution) is not { } target) return [];
        return state.Zone(ZoneId.Of(ZoneKind.Library, target)).Order.Take(3)
            .Select(id => new DecisionOption($"card:{id.Value.ToString(CultureInfo.InvariantCulture)}",
                state.Cards.GetDefinition(id).Name, id))
            .ToArray();
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var option]) return;
        var chosenId = CardOf(option);
        if (state.Cards.TryGet(chosenId) is not { Zone.Kind: ZoneKind.Library } chosen) return;
        var owner = chosen.Owner;
        var prefix = state.Zone(ZoneId.Of(ZoneKind.Library, owner)).Order.Take(3).ToArray();
        if (!prefix.Contains(chosenId)) return;
        var rest = prefix.Where(id => id != chosenId).ToArray();
        if (rest.Length > 0) runtime.MoveLibraryCardsToGraveyardTogether(owner, rest);
        runtime.Log($"{owner} puts one card back on top of their library and the rest into their graveyard.");
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller,
        IReadOnlyList<string> selected)
    {
        if (selected is not [var option]) yield break;
        var chosenId = CardOf(option);
        if (state.Cards.TryGet(chosenId) is not { Zone.Kind: ZoneKind.Library } chosen) yield break;
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Library, chosen.Owner)).Order.Take(3))
            if (id != chosenId) yield return (id, ZoneKind.Graveyard);
    }

    internal override void NoOptions(EffectContext context) => context.Log("The target player's library is empty.");
}

/// <summary>"Target creature becomes the creature type of your choice until end of turn." (Trickery Charm).</summary>
internal static class CreatureTypeOverride
{
    internal const string Prefix = "magic.creature-type-becomes:";

    internal static void Set(CardInstance card, string type, int turn)
    {
        card.TurnBound.RemoveAll(effect => effect.Kind.StartsWith(Prefix, StringComparison.Ordinal));
        card.TurnBound.Add(new TurnBoundEffect(Prefix + type, type, turn));
    }

    internal static string? Of(MatchState state, CardInstance card)
    {
        for (var index = card.TurnBound.Count - 1; index >= 0; index--)
        {
            var effect = card.TurnBound[index];
            if (effect.Kind.StartsWith(Prefix, StringComparison.Ordinal)
                && (effect.ExpiresOnTurn is null || effect.ExpiresOnTurn >= state.TurnNumber))
                return effect.Kind[Prefix.Length..];
        }
        return null;
    }
}

internal sealed class TrickeryCharmCreatureTypeChoiceEffect : ResolutionChoiceEffect
{
    private CardInstanceId _target = CardInstanceId.None;
    public override string Id => "trickery-charm-creature-type-choice";
    public override string Describe() => "target creature becomes the creature type of your choice until end of turn";
    internal override string Prompt(MatchState state, PlayerId controller) => "Choose a creature type.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        CreatureTypes.All.Select(type => new DecisionOption(type, type)).ToArray();

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        _target = resolution.Targets is [var target, ..] ? target : CardInstanceId.None;
        return base.Options(state, resolution, chooser);
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen]
            || state.Cards.TryGet(_target) is not { Zone.Kind: ZoneKind.Battlefield } target
            || !MagicRules.HasCurrentType(state, target.Id, MagicCardTypes.Creature)) return;
        CreatureTypeOverride.Set(target, chosen, state.TurnNumber);
        runtime.Log($"{state.Cards.GetDefinition(target.Id).Name} becomes {chosen} until end of turn.");
    }
}

/// <summary>"Search your library for a creature or land card and reveal it..." (Archdruid's Charm).</summary>
internal sealed class ArchdruidCharmSearchEffect : ResolutionChoiceEffect
{
    public override string Id => "archdruid-charm-search-creature-or-land";
    public override string Describe() =>
        "search your library for a creature or land card, reveal it, put it onto the battlefield tapped if it's a land card, otherwise put it into your hand, then shuffle";
    internal override bool LooksAtLibrary => true;

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Search your library for a creature or land card.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order
            .Where(id => state.Cards.GetDefinition(id) is var definition
                && (definition.HasType(MagicCardTypes.Creature) || definition.HasType(MagicCardTypes.Land)))
            .Select(id => new DecisionOption($"card:{id.Value.ToString(CultureInfo.InvariantCulture)}",
                state.Cards.GetDefinition(id).Name, id))
            .ToArray();

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is [var option])
        {
            var id = CardOf(option);
            if (state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Library } card && card.Owner == controller)
            {
                var definition = state.Cards.GetDefinition(id);
                if (!definition.HasType(MagicCardTypes.Creature) && !definition.HasType(MagicCardTypes.Land)) return;
                runtime.Log($"Reveal {definition.Name} from {controller}'s library.");
                if (definition.HasType(MagicCardTypes.Land)) runtime.MoveCardToBattlefieldTapped(id);
                else runtime.MoveCard(id, ZoneId.Of(ZoneKind.Hand, controller));
            }
        }
        runtime.Shuffle(ZoneId.Of(ZoneKind.Library, controller));
    }

    internal override void NoOptions(EffectContext context)
    {
        context.Log($"{context.Controller} fails to find a creature or land card.");
        context.Runtime.Shuffle(ZoneId.Of(ZoneKind.Library, context.Controller));
    }
}

/// <summary>"Put a +1/+1 counter on target creature you control. It deals damage equal to its power to target creature you don't control." (Archdruid's Charm).</summary>
internal sealed class ArchdruidCharmCounterThenDamageEffect : EffectComponent
{
    public override string Id => "archdruid-charm-counter-then-damage";
    public override string Describe() =>
        "put a +1/+1 counter on the targeted creature you control; it deals damage equal to its power to the targeted creature you don't control";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } mine
            || context.TargetOrNull(1) is not { Zone.Kind: ZoneKind.Battlefield } other
            || mine.Id == other.Id) return;
        context.Runtime.AddCounter(mine.Id, MagicCounters.PlusOnePlusOne, 1);
        var power = MagicRules.PowerOf(context.State, mine);
        if (power > 0)
            MagicRules.DealSourceDamageToPermanent(context.State, context.Runtime, mine.Id, other.Id, power, Describe());
        context.Log($"{context.State.Cards.GetDefinition(mine.Id).Name} deals {power} damage to {context.State.Cards.GetDefinition(other.Id).Name}.");
    }
}

/// <summary>"Create a token that's a copy of target creature you control. It gains haste. Sacrifice it at the beginning of the next end step." (Cabaretti Confluence).</summary>
internal sealed class CreateTokenCopyWithHasteSacrificeEffect : EffectComponent
{
    public override string Id => "create-token-copy-haste-sacrifice-end-step";
    public override string Describe() =>
        "create a token that's a copy of target creature you control; it gains haste; sacrifice it at the beginning of the next end step";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } copied || copied.IsFaceDown) return;
        var token = context.Runtime.CreateToken(copied.DefinitionId, context.Controller, ZoneId.Battlefield);
        token.TurnBound.Add(new TurnBoundEffect(
            GrantKeywordUntilEndOfTurnEffect.KindFor(MagicKeywords.Haste), MagicKeywords.Haste, null));
        var due = context.State.Phase is nameof(MagicPhase.End) or nameof(MagicPhase.Cleanup)
            ? context.State.TurnNumber + 1 : context.State.TurnNumber;
        token.Tags.Add(GraveyardTokenCopyEffect.SacrificePrefix + due.ToString(CultureInfo.InvariantCulture));
        context.Log($"Create a token that's a copy of {context.State.Cards.GetDefinition(copied.Id).Name}; it gains haste and is sacrificed at the beginning of the next end step.");
    }
}

/// <summary>"Counter all other spells." (Reverse the Polarity).</summary>
internal sealed class CounterAllOtherSpellsEffect : EffectComponent
{
    public override string Id => "counter-all-other-spells";
    public override string Describe() => "counter all other spells";

    public override void Resolve(EffectContext context)
    {
        var countered = 0;
        foreach (var entry in context.State.Stack
            .Where(item => item.Kind == StackItemKind.Spell && !item.Countered)
            .OrderBy(item => item.Id.Value).ToArray())
        {
            if (SpellRestrictionRecipe.PreventsCounter(context.State, entry)) continue;
            if (context.State.Counter(entry.Id))
            {
                countered++;
                context.Log($"{context.Controller} counters '{entry.Description}'.");
            }
        }
        context.Log($"{countered} other spell(s) were countered.");
    }
}

/// <summary>"Switch each creature's power and toughness until end of turn." (Reverse the Polarity).</summary>
internal sealed class SwitchAllCreaturesPowerToughnessEffect : EffectComponent
{
    public override string Id => "switch-all-creatures-power-toughness";
    public override string Describe() => "switch each creature's power and toughness until end of turn";

    public override void Resolve(EffectContext context)
    {
        var creatures = context.State.Battlefields
            .Where(card => MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature))
            .ToArray();
        foreach (var creature in creatures) SwitchPowerToughness.Switch(context.State, creature);
        context.Log($"Switched power and toughness of {creatures.Length} creature(s) until end of turn.");
    }
}

/// <summary>"Creatures can't be blocked this turn." (Reverse the Polarity).</summary>
internal sealed class AllCreaturesCantBeBlockedThisTurnEffect : EffectComponent
{
    internal const string Key = "magic.all-creatures-cant-be-blocked.turn";
    public override string Id => "all-creatures-cant-be-blocked-until-eot";
    public override string Describe() => "creatures can't be blocked this turn";

    public override void Resolve(EffectContext context)
    {
        var player = context.State.Player(context.Controller);
        var before = player.Resources[Key];
        var turn = context.State.TurnNumber;
        if (before != turn)
        {
            player.Resources.Set(Key, turn);
            context.Runtime.Emit(new ResourceChangedEvent(player.Id, Key, before, turn));
        }
        context.Log("Creatures can't be blocked this turn.");
    }

    internal static bool Applies(MatchState state) =>
        state.TurnNumber > 0 && state.Players.Any(player => player.Resources[Key] == state.TurnNumber);

    internal static void Expire(MatchState state, IEffectRuntime runtime)
    {
        foreach (var player in state.Players)
        {
            var before = player.Resources[Key];
            if (before <= 0 || before > state.TurnNumber) continue;
            player.Resources.Set(Key, 0);
            runtime.Emit(new ResourceChangedEvent(player.Id, Key, before, 0));
        }
    }
}

/// <summary>"Until end of turn, creatures you control gain / target creature gains \"...\"." (Stir the Pride, Trash the Town).</summary>
internal sealed class GrantTriggerUntilEndOfTurnEffect(string triggerText, bool targetOnly = false) : EffectComponent
{
    internal string TriggerText { get; } = triggerText;
    internal bool TargetOnly { get; } = targetOnly;
    public override string Id => "grant-trigger-until-eot:" + (TargetOnly ? "target" : "controlled-creatures") + ":" + TriggerText;
    public override string Describe() => (TargetOnly ? "target creature gains" : "creatures you control gain")
        + $" \"{TriggerText}\" until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (TargetOnly)
        {
            if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target
                || !MagicRules.HasCurrentType(context.State, target.Id, MagicCardTypes.Creature)) return;
            GrantedAbilities.GrantTurnTrigger(target, TriggerText, context.State.TurnNumber);
            context.Log($"{context.State.Cards.GetDefinition(target.Id).Name} gains \"{TriggerText}\" until end of turn.");
            return;
        }
        var recipients = context.State.Battlefields
            .Where(card => card.Controller == context.Controller
                && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)).ToArray();
        foreach (var creature in recipients)
            GrantedAbilities.GrantTurnTrigger(creature, TriggerText, context.State.TurnNumber);
        context.Log($"{recipients.Length} creature(s) gain \"{TriggerText}\" until end of turn.");
    }
}

/// <summary>"Destroy target creature if no other creature has greater power." (Getaway Glamer).</summary>
internal sealed class DestroyTargetIfNoGreaterPowerEffect : EffectComponent
{
    public override string Id => "destroy-target-if-no-other-creature-has-greater-power";
    public override string Describe() => "destroy target creature if no other creature has greater power";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target
            || !MagicRules.HasCurrentType(context.State, target.Id, MagicCardTypes.Creature)) return;
        var targetPower = MagicRules.PowerOf(context.State, target);
        if (context.State.Battlefields.Any(card => card.Id != target.Id
                && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)
                && MagicRules.PowerOf(context.State, card) > targetPower))
        {
            context.Log($"Another creature has greater power; {context.State.Cards.GetDefinition(target.Id).Name} is not destroyed.");
            return;
        }
        context.Runtime.DestroyPermanent(target.Id, Describe());
    }
}

/// <summary>"Permanents you control can't be the targets of blue or black spells your opponents control this turn." (Display of Dominance).</summary>
internal sealed class PermanentsCantBeTargetedByOpponentSpellColorsEffect(string[] colors) : EffectComponent
{
    internal const string KindPrefix = "magic.cant-be-targeted-by-spell-colors:";
    internal string[] Colors { get; } = colors;
    public override string Id => "permanents-cant-be-targeted-by-opponent-spells:" + string.Join("-", Colors);
    public override string Describe() => "permanents you control can't be the targets of "
        + string.Join(" or ", Colors) + " spells your opponents control this turn";

    public override void Resolve(EffectContext context)
    {
        var kind = KindPrefix + string.Join("-", Colors);
        var marked = 0;
        foreach (var card in context.State.Battlefields.Where(card => card.Controller == context.Controller).ToArray())
        {
            if (!card.TurnBound.Any(effect => effect.Kind == kind && effect.ExpiresOnTurn == context.State.TurnNumber))
            {
                card.TurnBound.Add(new TurnBoundEffect(kind, null, context.State.TurnNumber));
                marked++;
            }
        }
        context.Log($"{marked} permanent(s) can't be the targets of {string.Join(" or ", Colors)} spells your opponents control this turn.");
    }

    internal static bool Applies(MatchState state, CardInstanceId source, CardInstanceId target)
    {
        if (state.Cards.TryGet(source) is not { } sourceCard
            || state.Cards.TryGet(target) is not { Zone.Kind: ZoneKind.Battlefield } targetCard) return false;
        var colors = MagicRules.CurrentColorSymbols(state, source);
        if (colors.Count == 0 || targetCard.Controller == sourceCard.Controller
            || state.TurnTeamOf(sourceCard.Controller)?.Contains(targetCard.Controller) == true
            || !state.OpponentsOf(sourceCard.Controller).Any(player => player.Id == targetCard.Controller)) return false;
        foreach (var effect in targetCard.TurnBound)
        {
            if (!effect.Kind.StartsWith(KindPrefix, StringComparison.Ordinal)
                || effect.ExpiresOnTurn is { } expiry && expiry < state.TurnNumber) continue;
            var protectedColors = effect.Kind[KindPrefix.Length..];
            foreach (var color in colors)
                if (protectedColors.Split('-').Contains(color, StringComparer.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}

/// <summary>"Incubate 2, then transform an Incubator token you control." (Sunder the Gateway).</summary>
internal sealed class TransformIncubatorTokenEffect : EffectComponent
{
    public override string Id => "transform-incubator-token";
    public override string Describe() => "transform an Incubator token you control";

    public override void Resolve(EffectContext context)
    {
        // Incubate already creates the token as Phyrexian (the engine's transformed face); the front-to-back
        // transform changes no characteristic this model reads, but a token is still required to exist.
        if (!context.State.Battlefields.Any(card => card.Controller == context.Controller && IncubateToken.IsIncubatorToken(card)))
            return;
        context.Log("An Incubator token transforms into its Phyrexian face.");
    }
}

/// <summary>"Create three 1/1 red Devil creature tokens with 'When this creature dies, it deals 1 damage to any target.' They gain haste until end of turn." (Burn Down the House).</summary>
internal sealed class CreateDevilTokensWithHasteEffect : EffectComponent, IDeclaresCardDependency
{
    internal static readonly TokenDefinitionSpec Devil = TokenDefinitionReader.Read(
        "Create a 1/1 red Devil creature token with \"When this creature dies, it deals 1 damage to any target.\"")!;
    public IEnumerable<string> DefinitionIds { get { yield return Devil.DefinitionId; } }

    public override string Id => "create-three-devil-tokens-haste";
    public override string Describe() =>
        "create three 1/1 red Devil creature tokens with \"When this creature dies, it deals 1 damage to any target.\"; they gain haste until end of turn";

    public override void Resolve(EffectContext context)
    {
        for (var i = 0; i < 3; i++)
        {
            var token = context.Runtime.CreateToken(Devil.DefinitionId, context.Controller, ZoneId.Battlefield);
            GrantKeywordUntilEndOfTurnEffect.TryGrant(token, MagicKeywords.Haste, context.State.TurnNumber);
        }
        context.Log("Create three 1/1 red Devil creature tokens with haste until end of turn.");
    }
}
