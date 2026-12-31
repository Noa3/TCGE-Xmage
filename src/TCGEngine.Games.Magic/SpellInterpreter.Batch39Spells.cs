// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\AReturn all permanents of the color of your choice to their owners' hands\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch39WashOut();

    [GeneratedRegex(@"\AChoose a color\. Target player reveals their hand and discards all cards of that color\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch39Persecute();

    [GeneratedRegex(@"\AChoose a color\. White creatures you control gain protection from the chosen color until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch39BraveTheElements();

    [GeneratedRegex(@"\AChoose a creature type\. Creatures that aren't of the chosen type get -3/-3 until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch39CripplingFear();

    [GeneratedRegex(@"\AChoose odd or even\. Exile each creature with (?:converted mana cost of the chosen value|mana value of the chosen quality)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch39ExtinctionEvent();

    [GeneratedRegex(@"\ATarget player reveals their hand and discards all nonland cards\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch39Amnesia();

    [GeneratedRegex(@"\ATarget player reveals their hand and discards all Trap cards\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch39TrapfindersTrick();

    private static bool IsBatch39SpellShape(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && (definition.Types.Count == 1 || definition.Types.Count == 2 && definition.HasType("Arcane"));

    private static bool TryReadBatch39Spell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!IsBatch39SpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return false;
        if (ProgramText(definition) is not { } program) return false;
        var text = program.Trim();
        ActivatedAbility Program(ITargetSpec[] targets, IEffect[] effects) =>
            new($"{definition.Id}:spell", $"Cast {definition.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
                targets, effects, definition.OracleText);

        if (Batch39WashOut().IsMatch(text))
        {
            ability = Program([], [new ChooseColorReturnPermanentsEffect()]);
            return true;
        }
        if (Batch39Persecute().IsMatch(text))
        {
            ability = Program([new PlayerTargetSpec()], [new ChooseColorPersecuteEffect()]);
            return true;
        }
        if (Batch39BraveTheElements().IsMatch(text))
        {
            ability = Program([], [new ChooseColorBraveEffect()]);
            return true;
        }
        if (Batch39CripplingFear().IsMatch(text))
        {
            ability = Program([], [new ChooseCreatureTypeShrinkEffect()]);
            return true;
        }
        if (Batch39ExtinctionEvent().IsMatch(text))
        {
            ability = Program([], [new ChooseOddEvenExileEffect()]);
            return true;
        }
        if (Batch39Amnesia().IsMatch(text))
        {
            ability = Program([new PlayerTargetSpec()], [new RevealAndDiscardMatchingHandEffect(RevealedHandFilter.Nonland)]);
            return true;
        }
        if (Batch39TrapfindersTrick().IsMatch(text))
        {
            ability = Program([new PlayerTargetSpec()], [new RevealAndDiscardMatchingHandEffect(RevealedHandFilter.Trap)]);
            return true;
        }
        return false;
    }
}

internal abstract class ChooseColorFollowUpEffect() : ResolutionChoiceEffect
{
    public override string Id => "choose-color:" + GetType().Name;
    public override string Describe() => "choose a color";
    internal override string Prompt(MatchState state, PlayerId controller) => "Choose a color.";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        [.. ChosenColorProtectionEffect.Colors.Select(color => new DecisionOption(color, color))];
    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }
    protected static bool Valid(IReadOnlyList<string> selected) =>
        selected is [var color] && ChosenColorProtectionEffect.Colors.Contains(color);
}

/// <summary>"Return all permanents of the color of your choice to their owners' hands." (Wash Out).</summary>
internal sealed class ChooseColorReturnPermanentsEffect : ChooseColorFollowUpEffect
{
    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        Valid(selected) ? [new ReturnPermanentsOfColorToHandEffect(selected[0])] : [];
}

internal sealed class ReturnPermanentsOfColorToHandEffect(string color) : EffectComponent
{
    internal string Color { get; } = color;
    public override string Id => "return-permanents-of-color-to-hand:" + Color;
    public override string Describe() => $"return all {Color} permanents to their owners' hands";

    public override void Resolve(EffectContext context)
    {
        var victims = context.State.Battlefields
            .Where(card => MagicRules.HasCurrentColor(context.State, card.Id, Color)).ToArray();
        foreach (var victim in victims)
            context.Runtime.MoveCard(victim.Id, ZoneId.Of(ZoneKind.Hand, victim.Owner));
        context.Log($"Return all {Color} permanents to their owners' hands ({victims.Length}).");
    }
}

/// <summary>"Choose a color. Target player reveals their hand and discards all cards of that color." (Persecute).</summary>
internal sealed class ChooseColorPersecuteEffect : ChooseColorFollowUpEffect
{
    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        Valid(selected) ? [new DiscardColorFromRevealedTargetHandEffect(selected[0])] : [];
}

internal sealed class DiscardColorFromRevealedTargetHandEffect(string color) : EffectComponent
{
    internal string Color { get; } = color;
    public override string Id => "discard-color-from-revealed-hand:" + Color;
    public override string Describe() => $"target player reveals their hand and discards all {Color} cards";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { HasLost: false } target) return;
        var hand = context.State.Zone(ZoneId.Of(ZoneKind.Hand, target.Id)).Order;
        context.Log($"{target.Id} reveals their hand: "
            + (hand.Count == 0 ? "no cards" : string.Join(", ", hand.Select(id => context.State.Cards.GetDefinition(id).Name))) + ".");
        var discarded = hand.Where(id => MagicRules.HasCurrentColor(context.State, id, Color)).ToArray();
        if (discarded.Length > 0) context.Runtime.DiscardCardsTogether(discarded);
    }
}

/// <summary>"Choose a color. White creatures you control gain protection from the chosen color until end of turn." (Brave the Elements).</summary>
internal sealed class ChooseColorBraveEffect : ChooseColorFollowUpEffect
{
    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        Valid(selected) ? [new GrantProtectionFromColorToWhiteCreaturesEffect(selected[0])] : [];
}

internal sealed class GrantProtectionFromColorToWhiteCreaturesEffect(string color) : EffectComponent
{
    internal string Color { get; } = color;
    public override string Id => "grant-protection-from-color-to-white-creatures:" + Color;
    public override string Describe() => $"white creatures you control gain protection from {Color} until end of turn";

    public override void Resolve(EffectContext context)
    {
        var keyword = MagicKeywords.ProtectionColors.From(Color);
        foreach (var card in context.State.Battlefields
                     .Where(card => card.Controller == context.Controller
                         && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)
                         && MagicRules.HasCurrentColor(context.State, card.Id, "white")))
            GrantKeywordUntilEndOfTurnEffect.TryGrant(card, keyword, context.State.TurnNumber);
    }
}

/// <summary>"Choose a creature type. Creatures that aren't of the chosen type get -3/-3 until end of turn." (Crippling Fear).</summary>
internal sealed class ChooseCreatureTypeShrinkEffect : ResolutionChoiceEffect
{
    public override string Id => "choose-creature-type-shrink";
    public override string Describe() => "choose a creature type; creatures not of that type get -3/-3 until end of turn";
    internal override string Prompt(MatchState state, PlayerId controller) => "Choose a creature type.";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        [.. CreatureTypes.All.Select(type => new DecisionOption(type, type))];
    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }
    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected is [var type] && CreatureTypes.Canonical.ContainsKey(CreatureTypes.Normalize(type))
            ? [new ShrinkNonchosenCreaturesEffect(type)] : [];
}

internal sealed class ShrinkNonchosenCreaturesEffect(string chosenType) : EffectComponent
{
    internal string ChosenType { get; } = chosenType;
    public override string Id => "shrink-nonchosen-creatures:" + ChosenType;
    public override string Describe() => $"creatures that aren't {ChosenType} get -3/-3 until end of turn";

    public override void Resolve(EffectContext context)
    {
        foreach (var card in context.State.Battlefields
                     .Where(card => MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)
                         && !MagicRules.HasCurrentSubtype(context.State, card.Id, ChosenType)).ToArray())
            new ModifyStatsEffect(-3, -3, "until end of turn").ApplyTo(context, card);
    }
}

/// <summary>"Choose odd or even. Exile each creature with [converted] mana value of the chosen value." (Extinction Event).</summary>
internal sealed class ChooseOddEvenExileEffect : ResolutionChoiceEffect
{
    public override string Id => "choose-odd-even-exile";
    public override string Describe() => "choose odd or even; exile each creature with mana value of the chosen parity";
    internal override string Prompt(MatchState state, PlayerId controller) => "Choose odd or even.";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        [new DecisionOption("odd", "Odd"), new DecisionOption("even", "Even")];
    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }
    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected is ["odd" or "even"] ? [new ExileCreaturesOfParityEffect(selected[0] == "odd")] : [];
}

internal sealed class ExileCreaturesOfParityEffect(bool odd) : EffectComponent
{
    internal bool Odd { get; } = odd;
    public override string Id => "exile-creatures-of-parity:" + (Odd ? "odd" : "even");
    public override string Describe() => $"exile each creature with {(Odd ? "odd" : "even")} mana value";

    public override void Resolve(EffectContext context)
    {
        var victims = context.State.Battlefields
            .Where(card => MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)
                && (MagicPermanentManaValue.Of(context.State, card) % 2 != 0) == Odd).ToArray();
        foreach (var victim in victims)
            context.Runtime.MoveCard(victim.Id, ZoneId.Of(ZoneKind.Exile, victim.Owner));
        context.Log($"Exile each creature with {(Odd ? "odd" : "even")} mana value ({victims.Length}).");
    }
}

internal enum RevealedHandFilter { Nonland, Trap }

/// <summary>"Target player reveals their hand and discards all nonland / Trap cards." (Amnesia, Trapfinder's Trick).</summary>
internal sealed class RevealAndDiscardMatchingHandEffect(RevealedHandFilter filter) : EffectComponent
{
    internal RevealedHandFilter Filter { get; } = filter;
    public override string Id => "reveal-and-discard-matching-hand:" + Filter;
    public override string Describe() => "target player reveals their hand and discards all "
        + (Filter == RevealedHandFilter.Nonland ? "nonland cards" : "Trap cards");

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { HasLost: false } target) return;
        var hand = context.State.Zone(ZoneId.Of(ZoneKind.Hand, target.Id)).Order;
        context.Log($"{target.Id} reveals their hand: "
            + (hand.Count == 0 ? "no cards" : string.Join(", ", hand.Select(id => context.State.Cards.GetDefinition(id).Name))) + ".");
        var discarded = hand.Where(id => Matches(context.State.Cards.GetDefinition(id))).ToArray();
        if (discarded.Length > 0) context.Runtime.DiscardCardsTogether(discarded);
    }

    private bool Matches(CardDefinition definition) => Filter switch
    {
        RevealedHandFilter.Nonland => !definition.HasType(MagicCardTypes.Land),
        RevealedHandFilter.Trap => definition.Types.Any(type =>
            type.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains("Trap", StringComparer.OrdinalIgnoreCase)),
        _ => false,
    };
}
