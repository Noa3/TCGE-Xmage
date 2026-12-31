// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    private static readonly TargetSpec Batch54Land = new("target land",
        (state, _, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
            && MagicRules.HasCurrentType(state, id, MagicCardTypes.Land));

    private static bool IsBatch54SpellShape(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && definition.Types.Count == 1;

    private static bool TryReadBatch54Spell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!IsBatch54SpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return false;
        if (ProgramText(definition) is not { } program) return false;
        var text = program.Trim();
        ActivatedAbility Program(ITargetSpec[] targets, IEffect[] effects) =>
            new($"{definition.Id}:spell", $"Cast {definition.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
                targets, effects, definition.OracleText);

        if (text == "Put all creatures on the bottom of their owners' libraries.")
        {
            ability = Program([], [new PutAllCreaturesOnBottomOfOwnersLibrariesEffect()]);
            return true;
        }
        if (text == "Put two target lands on top of their owners' libraries.")
        {
            var slot = MultiTargetGroup.Group(Batch54Land);
            ability = Program([slot, slot], [new PutTwoTargetLandsOnTopOfOwnersLibrariesEffect()]);
            return true;
        }
        if (text == "Add {B} for each creature card in your graveyard.")
        {
            ability = Program([], [new SongsOfTheDamnedManaEffect()]);
            return true;
        }
        return false;
    }
}

/// <summary>"Put all creatures on the bottom of their owners' libraries." (Hallowed Burial).</summary>
internal sealed class PutAllCreaturesOnBottomOfOwnersLibrariesEffect : EffectComponent
{
    public override string Id => "put-all-creatures-bottom-owners-libraries";
    public override string Describe() => "put all creatures on the bottom of their owners' libraries";

    public override void Resolve(EffectContext context)
    {
        var creatures = context.State.Battlefields
            .Where(card => MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)).ToArray();
        foreach (var creature in creatures)
            context.Runtime.MoveCard(creature.Id, ZoneId.Of(ZoneKind.Library, creature.Owner));
        context.Log($"Put {creatures.Length} creature(s) on the bottom of their owners' libraries.");
    }
}

/// <summary>"Put two target lands on top of their owners' libraries." (Plow Under).</summary>
internal sealed class PutTwoTargetLandsOnTopOfOwnersLibrariesEffect : EffectComponent
{
    public override string Id => "put-two-target-lands-top-owners-libraries";
    public override string Describe() => "put two target lands on top of their owners' libraries";

    public override void Resolve(EffectContext context)
    {
        foreach (var id in context.Resolution.Targets)
        {
            if (context.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } land
                || !MagicRules.HasCurrentType(context.State, id, MagicCardTypes.Land)) continue;
            context.Runtime.MoveCardToLibraryTop(land.Id, land.Owner);
        }
    }
}

/// <summary>"Add {B} for each creature card in your graveyard." (Songs of the Damned).</summary>
internal sealed class SongsOfTheDamnedManaEffect : EffectComponent
{
    public override string Id => "add-black-mana-for-each-creature-card-in-graveyard";
    public override string Describe() => "add {B} for each creature card in your graveyard";

    public override void Resolve(EffectContext context)
    {
        var count = context.State.Zone(ZoneId.Of(ZoneKind.Graveyard, context.Controller)).Order
            .Count(id => context.State.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature));
        if (count <= 0) return;
        MagicMana.AddProduced(context.State, context.Controller, context.Resolution.Source, MagicColors.Black, count, context.Runtime);
        context.Log($"{context.Controller} adds {count} {{B}} mana.");
    }
}
