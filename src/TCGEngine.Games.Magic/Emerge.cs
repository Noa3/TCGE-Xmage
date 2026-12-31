// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Emerge {cost} (CR 702.119): "You may cast this spell by sacrificing a creature and paying the emerge cost reduced by that
/// creature's mana value." The cast is the choice magic.emerge:&lt;creature&gt; (the sacrificed creature is also its chosen cost
/// card), so SpellCostFor can price the reduction; only the generic part is reduced (CR 601.2f).
/// </summary>
internal static partial class Emerge
{
    internal const string ChoicePrefix = "magic.emerge:";

    [GeneratedRegex(@"\AEmerge (?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+)(?:\s*(?:<i>)?\(+[^()]*\)?\)?(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static string Choice(CardInstanceId creature) => ChoicePrefix + creature.Value.ToString(CultureInfo.InvariantCulture);

    internal static bool IsChoice(string choice) => choice.StartsWith(ChoicePrefix, StringComparison.Ordinal);

    internal static CardInstanceId? CreatureIn(IReadOnlyList<string>? choices) =>
        choices?.FirstOrDefault(IsChoice) is { } choice && long.TryParse(choice[ChoicePrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            ? new CardInstanceId(id) : null;

    internal static MagicMana.ManaCost? CostOf(CardDefinition definition)
    {
        if (!definition.OracleText.Contains("Emerge ", StringComparison.Ordinal) || definition.HasType(MagicCardTypes.Land)) return null;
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

public sealed partial class MagicRules
{
    private static string? EmergeError(MatchState state, PlayerId player, CardInstanceId source, IReadOnlyList<string> choices,
        IReadOnlyList<CardInstanceId> chosen) =>
        Emerge.CreatureIn(choices) is { } creature && chosen is [var victim] && victim == creature && victim != source
        && state.Cards.TryGet(victim) is { Zone.Kind: ZoneKind.Battlefield } card && card.Controller == player
        && HasCurrentType(state, victim, MagicCardTypes.Creature)
            ? null : "Emerge sacrifices one creature you control.";

    private IEnumerable<LegalAction> GetEmergeActions(MatchState state, PlayerId player)
    {
        var creatures = state.Battlefields.Where(card => card.Controller == player && HasCurrentType(state, card.Id, MagicCardTypes.Creature))
            .Select(card => card.Id).ToArray();
        if (creatures.Length == 0) yield break;
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray())
        {
            var def = state.Cards.GetDefinition(id);
            if (Emerge.CostOf(def) is null || RequiresX(def)) continue;
            foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(def), Teams, id))
                foreach (var victim in creatures)
                {
                    var cast = new PlayCardAction { Player = player, Card = id, Targets = target.Cards, StackTargets = target.Stack,
                        PlayerTargets = target.Players, ChosenModes = [Emerge.Choice(victim)], ChosenCostCards = [victim] };
                    if (Validate(state, cast).Accepted)
                        yield return new LegalAction(cast, $"Emerge {def.Name} (sacrifice {state.Cards.GetDefinition(victim).Name})", def.Name);
                }
        }
    }

    private bool PayEmergeSacrifice(MatchState state, CardInstanceId source, IReadOnlyList<CardInstanceId> cards, IEffectRuntime runtime)
    {
        if (state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == source) is not { } entry
            || Emerge.CreatureIn(entry.Resolution.ChosenModes) is null) return false;
        var victims = cards.Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }).ToArray();
        if (victims.Length > 0) Sacrifices.Together(runtime, victims);
        return true;
    }
}
