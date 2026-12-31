// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Necromantic Selection: "Destroy all creatures, then return a creature card put into a graveyard this way to the
/// battlefield under your control. It's a black Zombie in addition to its other colors and types. Exile Necromantic
/// Selection." An exact program bound to the whole printed text. The sweep is the shared destroy-all (regeneration and
/// indestructible apply, CR 701.8); the caster then chooses one creature card the sweep put into ANY graveyard (not a
/// token, which has ceased to exist, CR 111.7), and that card enters under the caster's control, black and a Zombie
/// for as long as it stays (CR 611.2c, AddedCharacteristics). The spell goes to exile instead of its owner's graveyard.
/// </summary>
internal static class NecromanticSelectionProgram
{
    internal const string Text =
        "Destroy all creatures, then return a creature card put into a graveyard this way to the battlefield under your control. It's a black Zombie in addition to its other colors and types.";

    internal static ICardAbility? ReadSpell(CardDefinition own, MagicMana.ManaCost? cost, string? programText) =>
        own.HasType(MagicCardTypes.Sorcery) && !own.HasType(MagicCardTypes.Instant)
        && programText?.Trim() == Text + $" Exile {own.Name}."
            ? new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
                Array.Empty<ITargetSpec>(),
                [new SweepCreaturesEffect(BoardSweepMode.Destroy), new ReturnSweptCreatureAsZombieEffect(), new ExileSelfSpellEffect()],
                own.OracleText)
            : null;
}

/// <summary>"return a creature card put into a graveyard this way to the battlefield under your control. It's a black Zombie
/// in addition to its other colors and types." The return is not optional: when the sweep put a creature card into a
/// graveyard, the controller chooses one.</summary>
internal sealed class ReturnSweptCreatureAsZombieEffect : ResolutionChoiceEffect
{
    public override string Id => "return-swept-creature-as-black-zombie";
    public override string Describe() =>
        "return a creature card put into a graveyard this way to the battlefield under your control; it's a black Zombie in addition to its other colors and types";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Return a creature card put into a graveyard this way to the battlefield under your control.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        var tag = FormattableString.Invariant($"{SweepCreaturesEffect.RemovedTagPrefix}{resolution.Id.Value}");
        return state.Cards.All()
            .Where(card => card.Zone.Kind == ZoneKind.Graveyard && !card.IsToken && card.Tags.Contains(tag)
                && state.Cards.GetDefinition(card.Id).HasType(MagicCardTypes.Creature))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(card.Id).Name, card.Id))
            .ToArray();
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected.Count == 0) return;
        var card = state.Cards.Get(CardOf(selected[0]));
        if (card.Zone.Kind != ZoneKind.Graveyard) return;
        card.Controller = controller;
        runtime.MoveCard(card.Id, ZoneId.Battlefield);
        if (state.Cards.TryGet(card.Id) is not { Zone.Kind: ZoneKind.Battlefield } entered) return;
        entered.Tags.Add(AddedCharacteristics.ColorPrefix + "Black");
        entered.Tags.Add(AddedCharacteristics.TypePrefix + "Zombie");
        runtime.Log($"{state.Cards.GetDefinition(card.Id).Name} returns to the battlefield as a black Zombie.");
    }

    internal override void NoOptions(EffectContext context) => context.Log("No creature card was put into a graveyard this way.");
}

public static partial class SpellInterpreter
{
    private static ICardAbility? WithNecromanticSelection(CardDefinition own, MagicMana.ManaCost? cost) =>
        NecromanticSelectionProgram.ReadSpell(own, cost, ProgramText(own));
}
