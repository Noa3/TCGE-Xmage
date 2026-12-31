// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Evoke (CR 702.74): "You may cast this spell by paying [cost] rather than its mana cost" and "When this permanent enters,
/// if its evoke cost was paid, its controller sacrifices it." The evoked cast is the selected choice
/// <c>ChosenModes = ["magic.evoked"]</c>; the cast card is tagged, and the printed Evoke line is read as the sacrifice trigger.
/// </summary>
internal static partial class Evoke
{
    internal const string Choice = "magic.evoked";
    internal const string Tag = "magic.evoked";

    [GeneratedRegex(@"\AEvoke (?<cost>(?:\{(?:\d{1,2}|[WUBRG]|[WUBRG2]/[WUBRG])\})+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsEvoked(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    /// <summary>The printed evoke mana cost, or null.</summary>
    internal static string? CostText(CardDefinition definition)
    {
        if (!definition.OracleText.Contains("Evoke ", StringComparison.Ordinal)) return null;
        foreach (var field in definition.OracleText.Split('$'))
            if (Line().Match(field.Trim()) is { Success: true } match) return match.Groups["cost"].Value;
        return null;
    }

    /// <summary>The printed evoke mana cost, or null. A hybrid evoke cost picks its halves from <paramref name="choices"/>.</summary>
    internal static MagicMana.ManaCost? CostOf(CardDefinition definition, IReadOnlyList<string>? choices = null)
    {
        if (CostText(definition) is not { } printed) return null;
        if (HybridMana.Has(printed))
        {
            var choice = HybridMana.ChoiceOf(choices) ?? HybridMana.Choices(printed).FirstOrDefault();
            return choice is null ? null : HybridMana.Cost(printed, choice);
        }
        return Parse(printed);
    }

    private static MagicMana.ManaCost Parse(string cost)
    {
        var generic = 0;
        var colors = new List<MagicColors>();
        foreach (Match symbol in Regex.Matches(cost, @"\{(\d{1,2}|[WUBRG])\}"))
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

    /// <summary>The printed Evoke line as its sacrifice trigger (permanent cards only).</summary>
    internal static TriggeredAbility? ReadTrigger(XmageCard card, string line)
    {
        if (!(Line().IsMatch(line.Trim()) || PitchCast.IsEvokeLine(line)) || !MagicCardTypes.IsPermanent(card.Types)) return null;
        return new TriggeredAbility($"{card.Id}:evoke", "Evoke - sacrifice it", TriggerType.OnEnterBattlefield, [], [],
            [new SacrificeSourceEffect()], line.Trim(), [new EvokedCondition()]);
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnEnterBattlefield, Targets.Count: 0, Costs.Count: 0, Effects: [SacrificeSourceEffect],
            Conditions: [EvokedCondition] }
        && ability.Id == definition.Id + ":evoke" && (Line().IsMatch(ability.Text) || PitchCast.IsEvokeLine(ability.Text))
        && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text);
}

/// <summary>Intervening "if its evoke cost was paid" (CR 702.74a).</summary>
internal sealed class EvokedCondition : ICondition
{
    public bool IsMet(EffectContext context) =>
        context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source && source.Tags.Contains(Evoke.Tag);
    public string Describe() => "its evoke cost was paid";
}

public sealed partial class MagicRules
{
    // CR 702.74a: an evoked cast from hand pays the evoke cost instead of the mana cost, whether or not the mana cost is affordable.
    private IEnumerable<LegalAction> GetEvokeActions(MatchState state, PlayerId player)
    {
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray())
        {
            var definition = state.Cards.GetDefinition(id);
            if (PitchCast.EvokeOf(definition) is { } pitchEvoke)
            {
                foreach (var pitched in GetPitchEvokeActions(state, player, id, definition, pitchEvoke)) yield return pitched;
                continue;
            }
            if (Evoke.CostText(definition) is not { } evokeCost) continue;
            var hybridChoices = HybridMana.Has(evokeCost) ? HybridMana.Choices(evokeCost) : new[] { string.Empty };
            foreach (var hybridChoice in hybridChoices)
            {
                var modes = hybridChoice.Length == 0 ? new[] { Evoke.Choice } : new[] { Evoke.Choice, HybridMana.Prefix + hybridChoice };
                foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(definition), Teams, id))
                {
                    var cast = new PlayCardAction { Player = player, Card = id, ChosenModes = modes, Targets = target.Cards,
                        StackTargets = target.Stack, PlayerTargets = target.Players };
                    if (Validate(state, cast).Accepted)
                        yield return new LegalAction(cast, $"Play {definition.Name} (evoked{(hybridChoice.Length == 0 ? "" : ", " + HybridMana.Describe(evokeCost, hybridChoice))})", definition.Name);
                }
            }
        }
    }

    private static void RecordEvoked(MatchState state, CardInstanceId card)
    {
        if (state.Cards.TryGet(card) is { Zone.Kind: ZoneKind.Stack } spell
            && state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == card) is { } entry
            && Evoke.IsEvoked(entry.Resolution.ChosenModes))
            spell.Tags.Add(Evoke.Tag);
    }

    private static void ForgetEvoked(MatchState state, CardInstanceId card, ZoneId to)
    {
        if (to.Kind is ZoneKind.Battlefield or ZoneKind.Stack) return;
        if (state.Cards.TryGet(card) is { } moved) moved.Tags.Remove(Evoke.Tag);
    }
}
