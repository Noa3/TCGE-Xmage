// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    private static readonly TargetSpec Batch45ArtifactOrLand = new("target artifact or land", (state, chooser, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
        && (MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact)
            || MagicRules.HasCurrentType(state, id, MagicCardTypes.Land)));

    [GeneratedRegex(@"\APrevent all damage a source of your choice would deal this turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch45PayNoHeed();

    [GeneratedRegex(@"\APut a \+1/\+1 counter on target creature, then put a \+1/\+1 counter on each creature you control with a \+1/\+1 counter on it\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch45LifecraftersGift();

    [GeneratedRegex(@"\ADraw two cards[.] Then discard a card unless you attacked this turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch45ChartACourse();

    [GeneratedRegex(@"\AScry 4, then draw two cards[.]\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch45ScryFourDrawTwo();

    [GeneratedRegex(@"\ADestroy target land\. Creatures without flying can't block this turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch45TectonicRift();

    [GeneratedRegex(@"\ADestroy target artifact or land\. Creatures without flying can't block this turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch45FireOfOrthanc();

    [GeneratedRegex(@"\ACounter target spell\. Its controller (?:(?<mills>mills|puts the top) (?<millCount>one|two|three|four|five|\d+) cards?(?: of their library into their graveyard)?)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch45CounterThenMill();

    [GeneratedRegex(@"\ACounter target spell\. Its controller can't cast spells this turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch45RenderSilent();

    [GeneratedRegex(@"\ACounter target spell\. Its controller discards a card\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch45DismalFailure();

    [GeneratedRegex(@"\ADestroy all enchantments or all nonwhite enchantments\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch45EssenceFilter();

    [GeneratedRegex(@"\AReturn all lands to their owner's hands\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch45Sunder();

    private static int Batch45Number(string word) => word switch
    {
        "one" or "a" or "an" => 1,
        "two" => 2,
        "three" => 3,
        "four" => 4,
        "five" => 5,
        _ => int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0 ? number : 0,
    };

    private static bool TryReadBatch45Spell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!IsBatch44SpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return false;
        if (ProgramText(definition) is not { } program) return false;
        var text = program.Trim();
        ActivatedAbility Program(ITargetSpec[] targets, IEffect[] effects) =>
            new($"{definition.Id}:spell", $"Cast {definition.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
                targets, effects, definition.OracleText);

        if (Batch45PayNoHeed().IsMatch(text))
        {
            ability = Program([], [new ChoosePreventAllDamageSourceEffect()]);
            return true;
        }
        if (Batch45LifecraftersGift().IsMatch(text))
        {
            ability = Program([MagicTargets.Creature],
                [new AddCounterEffect(MagicCounters.PlusOnePlusOne), new CounterOnEachCreatureEffect(CounterEachScope.WithCounter)]);
            return true;
        }
        if (Batch45ChartACourse().IsMatch(text))
        {
            ability = Program([], [new DrawCardsEffect(2), new DiscardUnlessAttackedThisTurnEffect()]);
            return true;
        }
        if (Batch45ScryFourDrawTwo().IsMatch(text))
        {
            ability = Program([], [new ScryChoiceEffect(4, then: [new DrawCardsEffect(2)])]);
            return true;
        }
        if (Batch45TectonicRift().IsMatch(text))
        {
            ability = Program([new BattlefieldLandTargetSpec()],
                [new DestroyEffect(), new GroundBlockRestrictionEffect()]);
            return true;
        }
        if (Batch45FireOfOrthanc().IsMatch(text))
        {
            ability = Program([Batch45ArtifactOrLand],
                [new DestroyEffect(), new GroundBlockRestrictionEffect()]);
            return true;
        }
        if (Batch45CounterThenMill().Match(text) is { Success: true } mill && Batch45Number(mill.Groups["millCount"].Value) is > 0 and var millCount)
        {
            ability = Program([new StackTargetSpec("target spell", (state, entry) => entry.Kind == StackItemKind.Spell)],
                [new CounterTargetSpellEffect(0), new MillStackControllerEffect(millCount)]);
            return true;
        }
        if (Batch45RenderSilent().IsMatch(text))
        {
            ability = Program([new StackTargetSpec("target spell", (state, entry) => entry.Kind == StackItemKind.Spell)],
                [new CounterTargetSpellEffect(0), new SilenceStackControllerThisTurnEffect()]);
            return true;
        }
        if (Batch45DismalFailure().IsMatch(text))
        {
            ability = Program([new StackTargetSpec("target spell", (state, entry) => entry.Kind == StackItemKind.Spell)],
                [new CounterTargetSpellEffect(0), new DiscardEffect(1, "stack controller")]);
            return true;
        }
        if (Batch45EssenceFilter().IsMatch(text))
        {
            ability = Program([],
                [new EitherOrEffect("destroy all enchantments",
                    [new FilteredPermanentSweepEffect(PermanentSweepRestriction.Enchantment)],
                    "destroy all nonwhite enchantments",
                    [new FilteredPermanentSweepEffect(PermanentSweepRestriction.NonwhiteEnchantment)])]);
            return true;
        }
        if (Batch45Sunder().IsMatch(text))
        {
            ability = Program([], [new ReturnAllToHandEffect(ReturnAllGroup.Lands)]);
            return true;
        }
        return false;
    }
}

/// <summary>Chart a Course's "discard a card unless you attacked this turn": no question when you attacked.</summary>
internal sealed class DiscardUnlessAttackedThisTurnEffect : ResolutionChoiceEffect
{
    public override string Id => "discard-unless-attacked-this-turn";
    public override string Describe() => "discard a card unless you attacked this turn";
    internal override string Prompt(MatchState state, PlayerId controller) => "Discard a card.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        if (RaidAltCast.AttackedThisTurn(state, controller)) return [];
        return state.Zone(ZoneId.Of(ZoneKind.Hand, controller)).Order
            .Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id))
            .ToArray();
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is [var chosen] && state.Cards.TryGet(CardOf(chosen)) is { Zone.Kind: ZoneKind.Hand } card)
            runtime.DiscardCardsTogether([card.Id]);
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller, IReadOnlyList<string> selected) =>
        selected is [var chosen] && state.Cards.TryGet(CardOf(chosen)) is { Zone.Kind: ZoneKind.Hand } card
            ? [(card.Id, ZoneKind.Graveyard)] : [];
}

/// <summary>"Its controller mills N cards" after countering a spell: the targeted spell is still on the stack while its
/// controller is read.</summary>
internal sealed class MillStackControllerEffect(int count, int slot = 0) : EffectComponent
{
    internal int Count { get; } = count;
    internal int Slot { get; } = slot;
    public override string Id => $"mill-stack-controller:{Slot}:{Count}";
    public override string Describe() => $"its controller mills {Count} cards";

    public override void Resolve(EffectContext context)
    {
        if (context.StackTargetOrNull(Slot) is not { } target)
        {
            context.Log("Controller mill: the targeted stack object is no longer available.");
            return;
        }
        var player = target.Controller;
        var cards = context.State.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.Take(Count).ToArray();
        if (cards.Length > 0) context.Runtime.MillCardsTogether(player, cards);
        context.Log($"{player} mills {cards.Length} card(s).");
    }
}

/// <summary>"Its controller can't cast spells this turn" after countering a spell: stamp that player's silence resource
/// for this turn. Lands remain playable (CR 305.1).</summary>
internal sealed class SilenceStackControllerThisTurnEffect(int slot = 0) : EffectComponent
{
    internal int Slot { get; } = slot;
    public override string Id => $"silence-stack-controller-this-turn:{Slot}";
    public override string Describe() => "its controller can't cast spells this turn";

    public override void Resolve(EffectContext context)
    {
        if (context.StackTargetOrNull(Slot) is not { } target) return;
        context.State.Player(target.Controller).Resources.Set(SilenceOpponentsThisTurnEffect.ResourceKey, context.State.TurnNumber);
        context.Log($"{target.Controller} can't cast spells this turn.");
    }
}
