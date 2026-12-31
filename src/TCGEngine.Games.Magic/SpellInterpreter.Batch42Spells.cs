// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\A(?<who>.+?) deals 4 damage to target player and each creature they control\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch42FlameWave();

    [GeneratedRegex(@"\A(?<who>.+?) deals 1 damage to each creature target opponent controls\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch42Simoon();

    [GeneratedRegex(@"\A(?<who>.+?) deals 4 damage to each creature and each planeswalker\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch42StormsWrath();

    [GeneratedRegex(@"\A(?<who>.+?) deals damage to any target equal to the number of Mountains you control\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch42SpireBarrage();

    [GeneratedRegex(@"\A(?<who>.+?) deals damage equal to the number of Goblins you control to target player\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch42GoblinWarStrike();

    [GeneratedRegex(@"\APut two \+1/\+1 counters on target creature and untap it\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch42DragonscaleBoon();

    [GeneratedRegex(@"\ADraw two cards, then shuffle a card from your hand into your library\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch42SeeBeyond();

    [GeneratedRegex(@"\ATarget player draws three cards, loses 3 life, and gets three poison counters\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch42CaressOfPhyrexia();

    [GeneratedRegex(@"\AUntap target permanent and gain control of it until end of turn\. It gains haste until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch42WordOfSeizing();

    private static readonly TargetSpec Batch42AnyPermanent = new("target permanent", (state, _, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield });

    private static bool IsBatch42SpellShape(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && (definition.Types.Count == 1 || definition.Types.Count == 2 && definition.HasType("Arcane"));

    private static bool TryReadBatch42Spell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!IsBatch42SpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return false;
        if (ProgramText(definition) is not { } program) return false;
        var text = program.Trim();
        ActivatedAbility Program(ITargetSpec[] targets, IEffect[] effects) =>
            new($"{definition.Id}:spell", $"Cast {definition.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
                targets, effects, definition.OracleText);

        if (Batch42FlameWave().Match(text) is { Success: true } wave && IsBatch22Source(wave.Groups["who"].Value, definition.Name))
        {
            ability = Program([new PlayerTargetSpec()], [new DamageTargetPlayerAndControlledCreaturesEffect(4, 4)]);
            return true;
        }
        if (Batch42Simoon().Match(text) is { Success: true } simoon && IsBatch22Source(simoon.Groups["who"].Value, definition.Name))
        {
            ability = Program([new PlayerTargetSpec(opponentsOnly: true)], [new DamageEachCreatureOfTargetPlayerEffect(1)]);
            return true;
        }
        if (Batch42StormsWrath().Match(text) is { Success: true } wrath && IsBatch22Source(wrath.Groups["who"].Value, definition.Name))
        {
            ability = Program([], [new DamageEachCreatureAndPlaneswalkerEffect(new StaticValue(4))]);
            return true;
        }
        if (Batch42SpireBarrage().Match(text) is { Success: true } barrage && IsBatch22Source(barrage.Groups["who"].Value, definition.Name))
        {
            ability = Program([MagicTargets.DamageTarget], [new DamageTargetEffect(new CountBattlefieldLands(MagicBasicLands.Mountain))]);
            return true;
        }
        if (Batch42GoblinWarStrike().Match(text) is { Success: true } strike && IsBatch22Source(strike.Groups["who"].Value, definition.Name))
        {
            ability = Program([new PlayerTargetSpec()], [new DamageTargetEffect(new CountSubtypePermanents("Goblin"))]);
            return true;
        }
        if (Batch42DragonscaleBoon().IsMatch(text))
        {
            ability = Program([MagicTargets.Creature], [new AddCounterEffect(MagicCounters.PlusOnePlusOne, 2), new UntapTargetEffect()]);
            return true;
        }
        if (Batch42SeeBeyond().IsMatch(text))
        {
            ability = Program([], [new DrawCardsEffect(2), new ShuffleOneCardFromHandIntoLibraryEffect()]);
            return true;
        }
        if (Batch42CaressOfPhyrexia().IsMatch(text))
        {
            ability = Program([new PlayerTargetSpec()],
                [new DrawTargetPlayerEffect(3), new LoseLifeTargetPlayerEffect(3), new GiveTargetPlayerPoisonCountersEffect(3)]);
            return true;
        }
        if (Batch42WordOfSeizing().IsMatch(text))
        {
            ability = Program([Batch42AnyPermanent], [new UntapGainControlAndHasteEffect()]);
            return true;
        }
        return false;
    }
}

internal sealed class GiveTargetPlayerPoisonCountersEffect(int amount) : EffectComponent
{
    internal int Amount { get; } = amount;
    public override string Id => $"give-target-player-poison:{Amount}";
    public override string Describe() => $"target player gets {Amount} poison counters";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is { HasLost: false } player)
            PoisonDamage.Give(context.State, context.Runtime, player.Id, Amount);
    }
}

/// <summary>"Untap target permanent and gain control of it until end of turn. It gains haste until end of turn." (Word of Seizing).</summary>
internal sealed class UntapGainControlAndHasteEffect : EffectComponent
{
    public override string Id => "untap-gain-control-and-haste";
    public override string Describe() => "untap target permanent, gain control of it until end of turn, and it gains haste until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        context.Runtime.Untap(target.Id);
        ControlUntilEndOfTurn.Take(context.State, target, context.Controller, tapWhenControlEnds: false);
        new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.Haste).Resolve(context);
        context.Log($"{context.Controller} untaps and gains control of {MagicCardNames.Name(context, target)} until end of turn.");
    }
}

/// <summary>"Draw two cards, then shuffle a card from your hand into your library." (See Beyond).</summary>
internal sealed class ShuffleOneCardFromHandIntoLibraryEffect : ResolutionChoiceEffect
{
    public override string Id => "shuffle-card-from-hand-into-library";
    public override string Describe() => "shuffle a card from your hand into your library";
    internal override string Prompt(MatchState state, PlayerId controller) => "Choose a card from your hand to shuffle into your library.";
    internal override DecisionKind Kind => DecisionKind.ChooseCard;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        [.. state.Zone(ZoneId.Of(ZoneKind.Hand, controller)).Order
            .Select(id => new DecisionOption(FormattableString.Invariant($"card:{id.Value}"),
                state.Cards.GetDefinition(id).Name, id))];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var choice] || state.Cards.TryGet(CardOf(choice)) is not { Zone.Kind: ZoneKind.Hand } card
            || card.Controller != controller) return;
        var library = ZoneId.Of(ZoneKind.Library, controller);
        runtime.MoveCard(card.Id, library);
        runtime.Shuffle(library);
        runtime.Log($"{controller} shuffles a card from their hand into their library.");
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller,
        IReadOnlyList<string> selected) => selected is [var choice] ? [(CardOf(choice), ZoneKind.Library)] : [];

    internal override void NoOptions(EffectContext context) =>
        context.Log("No card in hand to shuffle into the library.");
}
