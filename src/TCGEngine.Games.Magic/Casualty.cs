// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Casualty N (CR 702.153): "As you cast this spell, you may sacrifice a creature with power N or greater. When you do, copy this
/// spell." The sacrifice is the choice magic.casualty with the creature as its chosen cost card (paid with the casting costs); the
/// reflexive cast trigger copies the instant or sorcery once (keeping its targets, a permitted choice).
/// </summary>
internal static partial class Casualty
{
    internal const string Choice = "magic.casualty";
    internal const string Tag = "magic.casualty-paid";

    [GeneratedRegex(@"\ACasualty (?<n>\d{1,2})(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static int? PowerOf(string line) => Line().Match(line.Trim()) is { Success: true } match
        ? int.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture) : null;

    internal static bool IsLine(string line) => PowerOf(line) is not null;

    internal static int? PowerOf(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && definition.OracleText.Contains("Casualty", StringComparison.Ordinal)
            ? definition.OracleText.Split('$').Select(PowerOf).FirstOrDefault(power => power is not null) : null;

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    internal static TriggeredAbility Ability(string cardId, string text) =>
        new($"{cardId}:casualty", "Casualty", TriggerType.OnSpellCast, [], [], [new CasualtyCopyEffect()], text,
            [new SelfCastOnlyCondition()], needsOnBattlefield: false, step: "");

    internal static bool IsCasualty(TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnSpellCast, Effects: [CasualtyCopyEffect], Conditions: [SelfCastOnlyCondition], Targets.Count: 0 };

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        IsCasualty(ability) && definition.OracleText.Split('$').Any(field => IsLine(field) && field.Trim() == ability.Text);
}

/// <summary>
/// Conspire (CR 702.78): "As you cast this spell, you may tap two untapped creatures you control that share a color with it. When you
/// do, copy it." The tapping is the choice magic.conspire with the two creatures as chosen cost cards; the copy is Casualty's.
/// </summary>
internal static partial class Conspire
{
    internal const string Choice = "magic.conspire";

    [GeneratedRegex(@"\AConspire(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool Has(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && definition.OracleText.Contains("Conspire", StringComparison.Ordinal) && definition.OracleText.Split('$').Any(IsLine);

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    internal static TriggeredAbility Ability(string cardId, string text) =>
        new($"{cardId}:conspire", "Conspire", TriggerType.OnSpellCast, [], [], [new CasualtyCopyEffect()], text,
            [new SelfCastOnlyCondition()], needsOnBattlefield: false, step: "");

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        Casualty.IsCasualty(ability) && definition.OracleText.Split('$').Any(field => IsLine(field) && field.Trim() == ability.Text);
}

internal sealed class CasualtyCopyEffect : EffectComponent
{
    public override string Id => "casualty-copy";
    public override string Describe() => "copy this spell";
    public override void Resolve(EffectContext context) =>
        throw new InvalidOperationException("Casualty copies are put on the stack by the Magic rules module.");
}

public sealed partial class MagicRules
{
    private string? CasualtyError(MatchState state, PlayerId player, CardInstanceId source, IReadOnlyList<CardInstanceId> chosen) =>
        Casualty.PowerOf(state.Cards.GetDefinition(source)) is { } power && chosen is [var victim] && victim != source
        && state.Cards.TryGet(victim) is { Zone.Kind: ZoneKind.Battlefield } card && card.Controller == player
        && HasCurrentType(state, victim, MagicCardTypes.Creature) && CurrentPower(state, victim) >= power
            ? null : "Casualty sacrifices one creature you control with enough power.";

    private string? ConspireError(MatchState state, PlayerId player, CardInstanceId source, IReadOnlyList<CardInstanceId> chosen)
    {
        var colors = CurrentColorSymbols(state, source).ToHashSet();
        return Conspire.Has(state.Cards.GetDefinition(source)) && colors.Count > 0 && chosen.Count == 2 && chosen.Distinct().Count() == 2
            && chosen.All(id => id != source && state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield, IsTapped: false } card
                && card.Controller == player && HasCurrentType(state, id, MagicCardTypes.Creature) && CurrentColorSymbols(state, id).Any(colors.Contains))
                ? null : "Conspire taps two untapped creatures you control that share a color with the spell.";
    }

    private static int CurrentPower(MatchState state, CardInstanceId id) => PowerOf(state, state.Cards.Get(id));

    // A casualty variant beside every plain cast offer: one per creature that can be sacrificed.
    private IEnumerable<LegalAction> WithCasualtyOffers(MatchState state, IEnumerable<LegalAction> offers)
    {
        foreach (var offer in offers)
        {
            yield return offer;
            if (offer.Action is not PlayCardAction { ChosenModes.Count: 0, ChosenCostCards.Count: 0 } play || state.Cards.TryGet(play.Card) is null
                || Casualty.PowerOf(state.Cards.GetDefinition(play.Card)) is null) continue;
            foreach (var victim in state.Battlefields.Where(card => card.Controller == play.Player).Select(card => card.Id).ToArray())
            {
                if (CasualtyError(state, play.Player, play.Card, [victim]) is not null) continue;
                var paid = play with { ChosenModes = [Casualty.Choice], ChosenCostCards = [victim] };
                if (Validate(state, paid).Accepted)
                    yield return offer with { Action = paid, Label = offer.Label + $" (casualty: {state.Cards.GetDefinition(victim).Name})" };
            }
        }
    }

    // A conspire variant beside every plain cast offer: the first two eligible creatures, in battlefield order.
    private IEnumerable<LegalAction> WithConspireOffers(MatchState state, IEnumerable<LegalAction> offers)
    {
        foreach (var offer in offers)
        {
            yield return offer;
            if (offer.Action is not PlayCardAction { ChosenModes.Count: 0, ChosenCostCards.Count: 0 } play || state.Cards.TryGet(play.Card) is null
                || !Conspire.Has(state.Cards.GetDefinition(play.Card))) continue;
            var eligible = state.Battlefields.Where(card => card.Controller == play.Player && !card.IsTapped
                    && HasCurrentType(state, card.Id, MagicCardTypes.Creature)).Select(card => card.Id).ToArray();
            for (var first = 0; first < eligible.Length; first++)
                for (var second = first + 1; second < eligible.Length; second++)
                {
                    if (ConspireError(state, play.Player, play.Card, [eligible[first], eligible[second]]) is not null) continue;
                    var paid = play with { ChosenModes = [Conspire.Choice], ChosenCostCards = [eligible[first], eligible[second]] };
                    if (Validate(state, paid).Accepted)
                    {
                        yield return offer with { Action = paid, Label = offer.Label + " (conspire)" };
                        goto next;
                    }
                }
            next: ;
        }
    }

    // The conspire creatures are tapped with the casting costs; the spell is marked for its copy trigger.
    private bool PayConspireTap(MatchState state, CardInstanceId source, IReadOnlyList<CardInstanceId> cards, IEffectRuntime runtime)
    {
        if (state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == source) is not { } entry
            || !Conspire.IsChosen(entry.Resolution.ChosenModes)) return false;
        var creatures = cards.Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield, IsTapped: false }).ToArray();
        foreach (var id in creatures) runtime.Tap(id);
        if (creatures.Length == 2) state.Cards.Get(source).Tags.Add(Casualty.Tag);
        return true;
    }

    // The casualty sacrifice is paid with the casting costs (CR 601.2h); the spell is marked for its copy trigger.
    private bool PayCasualtySacrifice(MatchState state, CardInstanceId source, IReadOnlyList<CardInstanceId> cards, IEffectRuntime runtime)
    {
        if (state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == source) is not { } entry
            || !Casualty.IsChosen(entry.Resolution.ChosenModes)) return false;
        var victims = cards.Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }).ToArray();
        if (victims.Length > 0)
        {
            Sacrifices.Together(runtime, victims);
            state.Cards.Get(source).Tags.Add(Casualty.Tag);
        }
        return true;
    }

    private void BindCasualty(MatchState state, CardInstanceId card, IEffectRuntime runtime)
    {
        if (state.Cards.TryGet(card) is not { Zone.Kind: ZoneKind.Stack, IsFaceDown: false } cast || !cast.Tags.Contains(Casualty.Tag)
            || state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == card) is not { } spell) return;
        cast.Tags.Remove(Casualty.Tag);
        foreach (var ability in _pool.GetTriggeredAbilities(state.Cards.GetDefinition(card)).Where(Casualty.IsCasualty).Take(1))
        {
            var pending = _triggers.BindSelfCast(spell, ability);
            _waitingTriggers.Add(pending);
            runtime.Log($"{pending.Controller} has a waiting trigger: Casualty");
        }
    }

    private void CopyCasualtySpell(EffectContext context)
    {
        var state = context.State;
        if (state.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Stack } card
            || state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == card.Id) is not { } original)
        {
            context.Log("The spell is no longer on the stack; nothing is copied.");
            return;
        }
        PushSpellCopy(state, original, context.Controller, context.Runtime);
        context.Log($"Casualty copies {MagicCardNames.Name(context, card)}.");
    }
}
