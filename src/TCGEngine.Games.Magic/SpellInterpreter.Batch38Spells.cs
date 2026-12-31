// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\A(?<who>.+?) deals (?<n>\d+) damage to target (?<target>player|opponent)\. That player discards (?<count>a|an|one|two|three|four|five|\d+) cards?\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch38DamageDiscard();

    [GeneratedRegex(@"\AReturn target creature or land card from a graveyard to its owner's hand\. You gain (?<life>\d+) life\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch38PulseOfMurasa();

    [GeneratedRegex(@"\AEach player loses (?<n>\d+) life for each creature they control\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch38StrongholdDiscipline();

    [GeneratedRegex(@"\AEach player draws a card for each creature card in their graveyard\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch38NaturesResurgence();

    [GeneratedRegex(@"\ADraw a card, then draw cards equal to the number of cards named (?<name>.+) in (?<scope>all graveyards|your graveyard)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch38NamedInventory();

    [GeneratedRegex(@"\AIf target opponent has more cards in hand than you, draw cards equal to the difference\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch38BalanceOfPower();

    [GeneratedRegex(@"\ATarget player reveals their hand\. You gain life equal to the number of cards in that player's hand\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch38SearchWarrant();

    [GeneratedRegex(@"\ADraw two cards, then sacrifice a permanent\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch38PerilousResearch();

    [GeneratedRegex(@"\AThe owner of target nonland permanent shuffles it into their library, then draws two cards\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch38Oblation();

    [GeneratedRegex(@"\AReturn all land cards from your graveyard to the battlefield tapped\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch38SplendidReclamation();

    [GeneratedRegex(@"\ATarget (?<who>opponent|player) reveals their hand\. You choose a green or white creature card from it\. You gain life equal that creature card's toughness, then that player discards that card\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch38TalarasBane();

    private static bool IsBatch38SpellShape(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && (definition.Types.Count == 1 || definition.Types.Count == 2 && definition.HasType("Arcane"));

    private static TargetSpec Batch38CreatureOrLandCardInGraveyard() =>
        new("target creature or land card from a graveyard", (state, chooser, id) =>
            state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard, IsToken: false }
            && state.Cards.GetDefinition(id) is var definition
            && (definition.HasType(MagicCardTypes.Creature) || definition.HasType(MagicCardTypes.Land)));

    private static bool TryReadBatch38Spell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!IsBatch38SpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return false;
        if (ProgramText(definition) is not { } program) return false;
        var text = program.Trim();
        ActivatedAbility Program(ITargetSpec[] targets, IEffect[] effects) =>
            new($"{definition.Id}:spell", $"Cast {definition.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
                targets, effects, definition.OracleText);

        if (Batch38DamageDiscard().Match(text) is { Success: true } damageDiscard
            && IsBatch22Source(damageDiscard.Groups["who"].Value, definition.Name)
            && int.TryParse(damageDiscard.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var damage) && damage > 0
            && Number(damageDiscard.Groups["count"].Value) is var discarded && discarded > 0)
        {
            ability = Program([new PlayerTargetSpec(opponentsOnly: damageDiscard.Groups["target"].Value == "opponent")],
                [new DamageTargetPlayerEffect(damage), new DiscardEffect(discarded, "target player")]);
            return true;
        }
        if (Batch38PulseOfMurasa().Match(text) is { Success: true } pulse
            && int.TryParse(pulse.Groups["life"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var gain) && gain > 0)
        {
            ability = Program([Batch38CreatureOrLandCardInGraveyard()], [new ReturnToHandEffect(), new ChangeLifeEffect(gain)]);
            return true;
        }
        if (Batch38StrongholdDiscipline().Match(text) is { Success: true } discipline
            && int.TryParse(discipline.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var perCreature) && perCreature > 0)
        {
            ability = Program([], [new EachPlayerLosesLifePerCreatureEffect(perCreature)]);
            return true;
        }
        if (Batch38NaturesResurgence().IsMatch(text))
        {
            ability = Program([], [new EachPlayerDrawsPerGraveyardCreatureEffect()]);
            return true;
        }
        if (Batch38NamedInventory().Match(text) is { Success: true } inventory
            && inventory.Groups["name"].Value == definition.Name)
        {
            ability = Program([], [new DrawCardThenPerNamedCardInGraveyardEffect(definition.Name,
                allGraveyards: inventory.Groups["scope"].Value == "all graveyards")]);
            return true;
        }
        if (Batch38BalanceOfPower().IsMatch(text))
        {
            ability = Program([new PlayerTargetSpec(opponentsOnly: true)], [new DrawDifferenceIfOpponentHasMoreCardsEffect()]);
            return true;
        }
        if (Batch38SearchWarrant().IsMatch(text))
        {
            ability = Program([new PlayerTargetSpec()], [new GainLifeEqualToTargetHandSizeEffect()]);
            return true;
        }
        if (Batch38PerilousResearch().IsMatch(text))
        {
            ability = Program([], [new DrawCardsEffect(2), new SacrificeOwnPermanentEffect("permanent", false, 0, false, [])]);
            return true;
        }
        if (Batch38Oblation().IsMatch(text))
        {
            ability = Program([TargetFor("nonland permanent")], [new OwnerShufflesTargetIntoLibraryThenDrawsEffect(2)]);
            return true;
        }
        if (Batch38SplendidReclamation().IsMatch(text))
        {
            ability = Program([], [new GraveyardReturnSweepEffect(GraveyardReturnSweep.OwnLandCardsTapped)]);
            return true;
        }
        if (Batch38TalarasBane().Match(text) is { Success: true } talara)
        {
            ability = Program([new PlayerTargetSpec(opponentsOnly: talara.Groups["who"].Value == "opponent")],
                [new HandPickChoiceEffect(HandPickFilter.GreenOrWhiteCreature, talara.Groups["who"].Value == "opponent",
                    HandPickChoiceMove.Discard, gainLifeEqualToChosenToughness: true)]);
            return true;
        }
        return false;
    }

}

/// <summary>"Each player loses N life for each creature they control." (Stronghold Discipline).</summary>
internal sealed class EachPlayerLosesLifePerCreatureEffect(int perCreature) : EffectComponent
{
    internal int PerCreature { get; } = perCreature;
    public override string Id => $"each-player-loses-per-creature:{PerCreature}";
    public override string Describe() => $"each player loses {PerCreature} life for each creature they control";

    public override void Resolve(EffectContext context)
    {
        var order = context.State.TurnOrder.ToArray();
        var start = Array.IndexOf(order, context.State.ActivePlayer);
        if (start < 0) start = 0;
        for (var offset = 0; offset < order.Length; offset++)
        {
            var player = order[(start + offset) % order.Length];
            if (context.State.Player(player).HasLost) continue;
            var creatures = context.State.Battlefields.Count(card => card.Controller == player
                && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature));
            if (creatures > 0) context.Runtime.LoseLife(player, creatures * PerCreature);
        }
    }
}

/// <summary>"Each player draws a card for each creature card in their graveyard." (Nature's Resurgence).</summary>
internal sealed class EachPlayerDrawsPerGraveyardCreatureEffect : EffectComponent
{
    public override string Id => "each-player-draws-per-graveyard-creature";
    public override string Describe() => "each player draws a card for each creature card in their graveyard";

    public override void Resolve(EffectContext context)
    {
        var order = context.State.TurnOrder.ToArray();
        var start = Array.IndexOf(order, context.State.ActivePlayer);
        if (start < 0) start = 0;
        for (var offset = 0; offset < order.Length; offset++)
        {
            var player = order[(start + offset) % order.Length];
            if (context.State.Player(player).HasLost) continue;
            var count = context.State.Cards.InZone(ZoneId.Of(ZoneKind.Graveyard, player))
                .Count(card => context.State.Cards.GetDefinition(card.Id).HasType(MagicCardTypes.Creature));
            if (count > 0) context.Runtime.DrawCard(player, count);
        }
    }
}

/// <summary>"Draw a card, then draw cards equal to the number of cards named X in [all|your] graveyards."</summary>
internal sealed class DrawCardThenPerNamedCardInGraveyardEffect(string cardName, bool allGraveyards) : EffectComponent
{
    internal string CardName { get; } = cardName;
    internal bool AllGraveyards { get; } = allGraveyards;
    public override string Id => $"draw-one-then-per-named-graveyard:{CardName}:{(AllGraveyards ? "all" : "own")}";
    public override string Describe() => $"draw a card, then draw a card for each card named {CardName} in {(AllGraveyards ? "all graveyards" : "your graveyard")}";

    public override void Resolve(EffectContext context)
    {
        context.Runtime.DrawCard(context.Controller);
        var players = AllGraveyards ? context.State.TurnOrder.ToArray() : [context.Controller];
        var count = players.Sum(player => context.State.Cards.InZone(ZoneId.Of(ZoneKind.Graveyard, player))
            .Count(card => context.State.Cards.GetDefinition(card.Id).Name == CardName));
        if (count > 0) context.Runtime.DrawCard(context.Controller, count);
    }
}

/// <summary>"If target opponent has more cards in hand than you, draw cards equal to the difference." (Balance of Power).</summary>
internal sealed class DrawDifferenceIfOpponentHasMoreCardsEffect : EffectComponent
{
    public override string Id => "draw-difference-if-target-opponent-has-more-cards";
    public override string Describe() => "if the target opponent has more cards in hand, draw the difference";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { HasLost: false } target) return;
        var difference = context.State.Zone(ZoneId.Of(ZoneKind.Hand, target.Id)).Order.Count
            - context.State.Zone(ZoneId.Of(ZoneKind.Hand, context.Controller)).Order.Count;
        if (difference > 0) context.Runtime.DrawCard(context.Controller, difference);
    }
}

/// <summary>"Target player reveals their hand. You gain life equal to the number of cards in that player's hand." (Search Warrant).</summary>
internal sealed class GainLifeEqualToTargetHandSizeEffect : EffectComponent
{
    public override string Id => "gain-life-equal-target-hand-size";
    public override string Describe() => "target player reveals their hand; gain life equal to the number of cards in it";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { HasLost: false } target) return;
        var hand = context.State.Zone(ZoneId.Of(ZoneKind.Hand, target.Id)).Order;
        context.Log($"{target.Id} reveals their hand: "
            + (hand.Count == 0 ? "no cards" : string.Join(", ", hand.Select(id => context.State.Cards.GetDefinition(id).Name))) + ".");
        if (hand.Count > 0) context.Runtime.GainLife(context.Controller, hand.Count);
    }
}

/// <summary>"The owner of target nonland permanent shuffles it into their library, then draws two cards." (Oblation).</summary>
internal sealed class OwnerShufflesTargetIntoLibraryThenDrawsEffect(int draws) : EffectComponent
{
    internal int Draws { get; } = draws;
    public override string Id => $"owner-shuffles-target-then-draws:{Draws}";
    public override string Describe() => Draws > 0
        ? $"the owner of the target shuffles it into their library, then draws {Draws} cards"
        : "the owner of the target shuffles it into their library";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var owner = target.Owner;
        var library = ZoneId.Of(ZoneKind.Library, owner);
        context.Runtime.MoveCard(target.Id, library);
        context.Runtime.Shuffle(library);
        context.Log($"{owner} shuffles {MagicCardNames.Name(context, target)} into their library.");
        if (Draws > 0) context.Runtime.DrawCard(owner, Draws);
    }
}
