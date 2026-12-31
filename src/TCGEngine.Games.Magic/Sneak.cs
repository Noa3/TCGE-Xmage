// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Sneak {cost} (CR 702.190): "Any time you could cast an instant during your declare blockers step, you may cast this spell by
/// paying [cost] and returning an unblocked creature you control to its owner's hand rather than paying this spell's mana cost."
/// A permanent spell cast this way enters tapped and attacking (CR 702.190b; never declared, so no attack triggers). The cast is
/// the choice magic.sneak with the returned attacker as its chosen cost card.
/// </summary>
internal static partial class Sneak
{
    internal const string Choice = "magic.sneak";
    internal const string Tag = "magic.sneaked";

    /// <summary>The key of a sneaked permanent's recorded attack target (<see cref="MagicRules.RecordEntryAttackTarget"/>).</summary>
    internal const string Key = "sneak";

    [GeneratedRegex(@"\ASneak (?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    internal static MagicMana.ManaCost? CostOf(CardDefinition definition)
    {
        if (!definition.OracleText.Contains("Sneak ", StringComparison.Ordinal) || definition.HasType(MagicCardTypes.Land)) return null;
        foreach (var field in definition.OracleText.Split('$'))
            if (Line().Match(field.Trim()) is { Success: true } match)
            {
                var generic = 0;
                var colors = new List<MagicColors>();
                foreach (Match symbol in Regex.Matches(match.Groups["cost"].Value, @"\{(\d{1,2}|[WUBRG])\}"))
                {
                    var text = symbol.Groups[1].Value;
                    if (char.IsDigit(text[0])) generic += int.Parse(text, CultureInfo.InvariantCulture);
                    else colors.Add(text[0] switch
                    {
                        'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black, 'R' => MagicColors.Red, _ => MagicColors.Green,
                    });
                }
                return new MagicMana.ManaCost(generic, colors);
            }
        return null;
    }

    /// <summary>Your declare blockers step after blockers were declared.</summary>
    internal static bool IsWindow(MatchState state, PlayerId player) =>
        state.IsActivePlayer(player) && state.PhaseContext is MagicCombatContext { Current: CombatStep.BeforeDamagePriority } combat
        && combat.OnAttackingSide(player);

    internal static bool IsUnblockedAttacker(MatchState state, PlayerId player, CardInstanceId id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield, IsAttacking: true, HasBeenBlocked: false } card
        && card.BlockedBy.Count == 0 && card.Controller == player;
}

/// <summary>
/// Web-slinging {cost}: "You may cast this spell for {cost} if you also return a tapped creature you control to its owner's hand."
/// An alternative cost from the hand with the card's usual timing; the cast is the choice magic.web-slinging with the returned
/// creature as its chosen cost card.
/// </summary>
internal static partial class WebSlinging
{
    internal const string Choice = "magic.web-slinging";

    [GeneratedRegex(@"\AWeb-slinging (?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    internal static MagicMana.ManaCost? CostOf(CardDefinition definition)
    {
        if (!definition.OracleText.Contains("Web-slinging ", StringComparison.Ordinal) || definition.HasType(MagicCardTypes.Land)) return null;
        foreach (var field in definition.OracleText.Split('$'))
            if (Line().Match(field.Trim()) is { Success: true } match)
            {
                var generic = 0;
                var colors = new List<MagicColors>();
                foreach (Match symbol in Regex.Matches(match.Groups["cost"].Value, @"\{(\d{1,2}|[WUBRG])\}"))
                {
                    var text = symbol.Groups[1].Value;
                    if (char.IsDigit(text[0])) generic += int.Parse(text, CultureInfo.InvariantCulture);
                    else colors.Add(text[0] switch
                    {
                        'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black, 'R' => MagicColors.Red, _ => MagicColors.Green,
                    });
                }
                return new MagicMana.ManaCost(generic, colors);
            }
        return null;
    }
}

/// <summary>
/// Borderpost alternative cost: "You may pay {1} and return a basic land you control to its owner's hand
/// rather than pay ~'s mana cost." An alternative cost from the hand with the spell's usual timing; the cast
/// is the choice magic.borderpost with the returned basic land as its chosen cost card.
/// </summary>
internal static partial class BorderpostAltCost
{
    internal const string Choice = "magic.borderpost";

    [GeneratedRegex(@"\AYou may pay (?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+) and return a basic land you control to its owner's hand rather than pay (?<name>.+?)'s mana cost\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    internal static MagicMana.ManaCost? CostOf(CardDefinition definition)
    {
        if (!definition.OracleText.Contains("rather than pay ", StringComparison.Ordinal)) return null;
        foreach (var field in definition.OracleText.Split('$'))
            if (Line().Match(field.Trim()) is { Success: true } match && match.Groups["name"].Value == definition.Name)
            {
                var generic = 0;
                var colors = new List<MagicColors>();
                foreach (Match symbol in Regex.Matches(match.Groups["cost"].Value, @"\{(\d{1,2}|[WUBRG])\}"))
                {
                    var text = symbol.Groups[1].Value;
                    if (char.IsDigit(text[0])) generic += int.Parse(text, CultureInfo.InvariantCulture);
                    else colors.Add(text[0] switch
                    {
                        'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black, 'R' => MagicColors.Red, _ => MagicColors.Green,
                    });
                }
                return new MagicMana.ManaCost(generic, colors);
            }
        return null;
    }
}

public sealed partial class MagicRules
{
    private static string? BorderpostError(MatchState state, PlayerId player, CardInstanceId source, IReadOnlyList<CardInstanceId> chosen) =>
        chosen is [var returned] && returned != source && state.Cards.TryGet(returned) is { Zone.Kind: ZoneKind.Battlefield } card
        && card.Controller == player && MagicBasicLands.Is(state.Cards.GetDefinition(returned))
            ? null : "The Borderpost alternative cost returns one basic land you control.";

    private IEnumerable<LegalAction> GetBorderpostActions(MatchState state, PlayerId player)
    {
        var basics = state.Battlefields.Where(card => card.Controller == player && MagicBasicLands.Is(state.Cards.GetDefinition(card.Id)))
            .Select(card => card.Id).ToArray();
        if (basics.Length == 0) yield break;
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray())
        {
            var def = state.Cards.GetDefinition(id);
            if (BorderpostAltCost.CostOf(def) is null || RequiresX(def)) continue;
            foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(def), Teams, id))
                foreach (var returned in basics)
                {
                    var cast = new PlayCardAction { Player = player, Card = id, Targets = target.Cards, StackTargets = target.Stack,
                        PlayerTargets = target.Players, ChosenModes = [BorderpostAltCost.Choice], ChosenCostCards = [returned] };
                    if (Validate(state, cast).Accepted)
                        yield return new LegalAction(cast, $"Borderpost {def.Name} (return {state.Cards.GetDefinition(returned).Name})", def.Name);
                }
        }
    }

    private static string? WebSlingingError(MatchState state, PlayerId player, CardInstanceId source, IReadOnlyList<CardInstanceId> chosen) =>
        chosen is [var returned] && returned != source && state.Cards.TryGet(returned) is { Zone.Kind: ZoneKind.Battlefield, IsTapped: true } card
        && card.Controller == player && HasCurrentType(state, returned, MagicCardTypes.Creature)
            ? null : "Web-slinging returns one tapped creature you control.";

    private IEnumerable<LegalAction> GetWebSlingingActions(MatchState state, PlayerId player)
    {
        var tapped = state.Battlefields.Where(card => card.Controller == player && card.IsTapped && HasCurrentType(state, card.Id, MagicCardTypes.Creature))
            .Select(card => card.Id).ToArray();
        if (tapped.Length == 0) yield break;
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray())
        {
            var def = state.Cards.GetDefinition(id);
            if (WebSlinging.CostOf(def) is null || RequiresX(def)) continue;
            foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(def), Teams, id))
                foreach (var returned in tapped)
                {
                    var cast = new PlayCardAction { Player = player, Card = id, Targets = target.Cards, StackTargets = target.Stack,
                        PlayerTargets = target.Players, ChosenModes = [WebSlinging.Choice], ChosenCostCards = [returned] };
                    if (Validate(state, cast).Accepted)
                        yield return new LegalAction(cast, $"Web-sling {def.Name} (return {state.Cards.GetDefinition(returned).Name})", def.Name);
                }
        }
    }

    private static string? SneakError(MatchState state, PlayerId player, CardInstanceId source, IReadOnlyList<CardInstanceId> chosen) =>
        Sneak.IsWindow(state, player) && chosen is [var returned] && returned != source && Sneak.IsUnblockedAttacker(state, player, returned)
            ? null : "Sneak returns one unblocked attacker you control during your declare blockers step.";

    private IEnumerable<LegalAction> GetSneakActions(MatchState state, PlayerId player)
    {
        if (!Sneak.IsWindow(state, player)) yield break;
        var attackers = state.Battlefields.Where(card => Sneak.IsUnblockedAttacker(state, player, card.Id)).Select(card => card.Id).ToArray();
        if (attackers.Length == 0) yield break;
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order
                     .Concat(state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order).ToArray())
        {
            var def = state.Cards.GetDefinition(id);
            // Printed sneak from the hand; Ninja Teen level 3 grants it in the graveyard.
            if (NinjaTeenSneak.CostFor(state, state.Cards.Get(id), def, player) is null || RequiresX(def)) continue;
            foreach (var program in CastPrograms(def))
                foreach (var target in EnumerateTargetCombinations(state, program.Targets, Teams, id))
                    foreach (var returned in attackers)
                    {
                        var cast = new PlayCardAction { Player = player, Card = id, Targets = target.Cards, StackTargets = target.Stack,
                            PlayerTargets = target.Players, ChosenModes = [.. program.Modes, Sneak.Choice], ChosenCostCards = [returned] };
                        if (Validate(state, cast).Accepted)
                            yield return new LegalAction(cast, program.Label.Length == 0
                                ? $"Sneak {def.Name} (return {state.Cards.GetDefinition(returned).Name})"
                                : $"Sneak {def.Name}: {program.Label} (return {state.Cards.GetDefinition(returned).Name})", def.Name);
                    }
        }
    }

    // The returned attacker is paid with the casting costs; a permanent spell is marked to enter tapped and attacking.
    private bool PaySneakReturn(MatchState state, CardInstanceId source, IReadOnlyList<CardInstanceId> cards, IEffectRuntime runtime)
    {
        if (state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == source) is not { } entry
            || !Sneak.IsChosen(entry.Resolution.ChosenModes) && !WebSlinging.IsChosen(entry.Resolution.ChosenModes)
            && !BorderpostAltCost.IsChosen(entry.Resolution.ChosenModes)) return false;
        if (WebSlinging.IsChosen(entry.Resolution.ChosenModes) || BorderpostAltCost.IsChosen(entry.Resolution.ChosenModes))
        {
            foreach (var id in cards.Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }).ToArray())
                runtime.MoveCard(id, ZoneId.Of(ZoneKind.Hand, state.Cards.Get(id).Owner));
            return true;
        }
        CaptureSneakTarget(state, source, cards);
        foreach (var id in cards.Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }).ToArray())
            runtime.MoveCard(id, ZoneId.Of(ZoneKind.Hand, state.Cards.Get(id).Owner));
        if (MagicCardTypes.IsPermanent(state.Cards.GetDefinition(source).Types)) state.Cards.Get(source).Tags.Add(Sneak.Tag);
        return true;
    }

    /// <summary>
    /// Casting hook of <see cref="PaySneakReturn"/>, before the returned attacker leaves: the permanent will attack the
    /// player or planeswalker that creature was attacking (CR 702.190b).
    /// </summary>
    private static void CaptureSneakTarget(MatchState state, CardInstanceId source, IReadOnlyList<CardInstanceId> cards)
    {
        if (state.PhaseContext is MagicCombatContext combat && cards is [var returned]
            && state.Cards.TryGet(returned) is { Zone.Kind: ZoneKind.Battlefield } && MagicCardTypes.IsPermanent(state.Cards.GetDefinition(source).Types))
            RecordEntryAttackTarget(combat, state.Cards.Get(source), Sneak.Key, AttackTargetOf(combat, returned));
    }

    // CR 702.190b: the permanent enters tapped and attacking what the returned creature attacked; the mark goes with any other move.
    private static void TrackSneaked(MatchState state, CardInstanceId id, ZoneId to, IEffectRuntime runtime)
    {
        if (state.Cards.TryGet(id) is not { } card || !card.Tags.Contains(Sneak.Tag)) return;
        if (to.Kind == ZoneKind.Stack) return;
        card.Tags.Remove(Sneak.Tag);
        var target = TakeEntryAttackTarget(state.PhaseContext as MagicCombatContext, card, Sneak.Key);
        if (to.Kind != ZoneKind.Battlefield) return;
        runtime.Tap(id);
        if (state.PhaseContext is MagicCombatContext combat && combat.AttackingPlayer == card.Controller && target is { } aimed
            && HasCurrentType(state, id, MagicCardTypes.Creature) && PutOntoBattlefieldAttacking(state, card, aimed, runtime))
            runtime.Log("A sneaked creature enters tapped and attacking.");
    }
}
