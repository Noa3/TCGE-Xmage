// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    private static bool IsBatch51SpellShape(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && (definition.Types.Count == 1 || definition.Types.Count == 3
            && (definition.HasType("Tribal") || definition.HasType("Kindred")));

    private static bool TryReadBatch51Spell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!IsBatch51SpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return false;
        if (ProgramText(definition) is not { } program) return false;
        var text = program.Trim();
        ActivatedAbility Program(ITargetSpec[] targets, IEffect[] effects) =>
            new($"{definition.Id}:spell", $"Cast {definition.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
                targets, effects, definition.OracleText);

        if (text == "Reveal cards from the top of your library until you reveal a nonland card, then put all cards revealed this way into your hand.")
        {
            ability = Program([], [new RevealUntilNonlandToHandEffect()]);
            return true;
        }
        if (text is "Each player sacrifices all colored permanents they control."
            or "Each player sacrifices all permanents they control that are one or more colors.")
        {
            ability = Program([], [new EachPlayerSacrificesAllColoredPermanentsEffect()]);
            return true;
        }
        if (text == "Remove all counters from all permanents and exile all tokens.")
        {
            ability = Program([], [new RemoveAllCountersAndExileTokensEffect()]);
            return true;
        }
        return false;
    }
}

/// <summary>"Reveal cards from the top of your library until you reveal a nonland card, then put all cards revealed this
/// way into your hand." (Treasure Hunt): the revealed cards enter the hand together.</summary>
internal sealed class RevealUntilNonlandToHandEffect : EffectComponent
{
    public override string Id => "reveal-until-nonland-to-hand";
    public override string Describe() => "reveal cards from the top of your library until you reveal a nonland card, then put all revealed cards into your hand";

    internal static IReadOnlyList<CardInstance> Revealed(MatchState state, PlayerId player)
    {
        var revealed = new List<CardInstance>();
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Library, player)).Order)
        {
            if (state.Cards.TryGet(id) is not { } card) continue;
            revealed.Add(card);
            if (!state.Cards.GetDefinition(id).HasType(MagicCardTypes.Land)) break;
        }
        return revealed;
    }

    public override void Resolve(EffectContext context)
    {
        var revealed = Revealed(context.State, context.Controller);
        if (revealed.Count == 0) return;
        context.Log($"{context.Controller} reveals {string.Join(", ", revealed.Select(card => context.State.Cards.GetDefinition(card.Id).Name))}.");
        foreach (var card in revealed)
            context.Runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Hand, context.Controller));
    }
}

/// <summary>"Each player sacrifices all colored permanents they control" / "all permanents ... that are one or more
/// colors." (All Is Dust): every colored permanent is sacrificed together.</summary>
internal sealed class EachPlayerSacrificesAllColoredPermanentsEffect : EffectComponent
{
    public override string Id => "each-player-sacrifices-all-colored-permanents";
    public override string Describe() => "each player sacrifices all colored permanents they control";

    public override void Resolve(EffectContext context)
    {
        var victims = context.State.Battlefields
            .Where(card => MagicRules.CurrentColorSymbols(context.State, card.Id).Count > 0)
            .Select(card => card.Id).ToArray();
        if (victims.Length > 0) Sacrifices.Together(context.Runtime, victims);
        context.Log($"{victims.Length} colored permanent(s) sacrificed.");
    }
}

/// <summary>"Remove all counters from all permanents and exile all tokens." (Aether Snap).</summary>
internal sealed class RemoveAllCountersAndExileTokensEffect : EffectComponent
{
    public override string Id => "remove-all-counters-and-exile-all-tokens";
    public override string Describe() => "remove all counters from all permanents and exile all tokens";

    public override void Resolve(EffectContext context)
    {
        var permanents = context.State.Battlefields.ToArray();
        var counters = 0;
        foreach (var permanent in permanents)
        {
            counters += permanent.Counters.Sum(counter => counter.Amount);
            permanent.Counters.Clear();
        }
        var tokens = permanents.Where(card => card.IsToken
            && context.State.Cards.TryGet(card.Id) is { Zone.Kind: ZoneKind.Battlefield }).ToArray();
        foreach (var token in tokens)
            context.Runtime.MoveCard(token.Id, ZoneId.Of(ZoneKind.Exile, token.Owner));
        context.Log($"Removed {counters} counter(s) and exiled {tokens.Length} token(s).");
    }
}
