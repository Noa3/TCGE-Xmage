// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When ~ enters, target creature you control deals damage equal to its power to target creature you
/// don't control." (Hunter's Talent): a two-target entry trigger. The placement flow asks one target
/// question, so the pair is chosen as one resolution question over legal (first, second) pairs - the
/// targets are chosen a moment later than CR 603.3d puts them on the stack, the damage is the same.
/// </summary>
internal static partial class PowerFightTriggers
{
    [GeneratedRegex(@"\Atarget (?<first>.+?) deals damage equal to its power to target (?<second>.+?)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Body();

    internal static TriggeredAbility? Read(XmageCard card, string text, int index)
    {
        var subjects = card.Name.Contains(',') ? new[] { card.Name, card.Name[..card.Name.IndexOf(',')] } : new[] { card.Name };
        string? head = null;
        foreach (var subject in subjects)
            foreach (var phrase in new[] { " enters the battlefield, ", " enters, " })
                if (text.StartsWith($"When {subject}{phrase}", StringComparison.Ordinal))
                    head = $"When {subject}{phrase}";
        if (head is null || Body().Match(text[head.Length..]) is not { Success: true } body) return null;
        var first = body.Groups["first"].Value;
        var second = body.Groups["second"].Value;
        if (!PermanentSubject.IsCreatureSubject(first) || !PermanentSubject.IsCreatureSubject(second)
            || PermanentSubject.Read(first) is null || PermanentSubject.Read(second) is null) return null;
        return new TriggeredAbility($"{card.Id}:event{index}", head.TrimEnd(' ', ','), TriggerType.OnEnterBattlefield, [], [],
            [new PowerFightChoiceEffect(first, second)], text, [], needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        if (ability is not { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: 0,
                Effects: [PowerFightChoiceEffect], NeedsOnBattlefield: true, Step.Length: 0 }
            || ability.Conditions.Count != 0) return false;
        var card = new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText };
        return Read(card, ability.Text, 0) is { } again
            && again.Effects.Count == ability.Effects.Count
            && again.Effects.Zip(ability.Effects).All(pair => pair.First.Id == pair.Second.Id);
    }
}

/// <summary>"Target creature <first> deals damage equal to its power to target creature <second>" as one pair question.</summary>
internal sealed class PowerFightChoiceEffect(string first, string second) : ResolutionChoiceEffect
{
    internal string First { get; } = first;
    internal string Second { get; } = second;

    public override string Id => $"power-fight:{First}|{Second}";

    public override string Describe() => $"target {First} deals damage equal to its power to target {Second}";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        $"Choose a {First} to deal damage equal to its power to a {Second}.";

    internal override bool AutoSingle => true;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        if (PermanentSubject.Read(First) is not { } firstTest || PermanentSubject.Read(Second) is not { } secondTest) return [];
        var firsts = state.Battlefields
            .Where(card => card.Controller == controller && firstTest(state, card, controller))
            .OrderBy(card => card.Id.Value).ToArray();
        var seconds = state.Battlefields
            .Where(card => card.Controller != controller && secondTest(state, card, controller))
            .OrderBy(card => card.Id.Value).ToArray();
        var options = new List<DecisionOption>();
        foreach (var one in firsts)
            foreach (var two in seconds)
                if (one.Id != two.Id)
                    options.Add(new DecisionOption(
                        $"pair:{one.Id.Value.ToString(CultureInfo.InvariantCulture)}:{two.Id.Value.ToString(CultureInfo.InvariantCulture)}",
                        $"{state.Cards.GetDefinition(one.Id).Name} deals damage equal to its power to {state.Cards.GetDefinition(two.Id).Name}", one.Id));
        return options.ToArray();
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen] || !chosen.StartsWith("pair:", StringComparison.Ordinal)) return;
        var parts = chosen.Split(':');
        if (parts.Length != 3
            || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var firstId)
            || !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var secondId)) return;
        var first = new CardInstanceId(firstId);
        var second = new CardInstanceId(secondId);
        if (state.Cards.TryGet(first) is not { Zone.Kind: ZoneKind.Battlefield } attacker
            || state.Cards.TryGet(second) is not { Zone.Kind: ZoneKind.Battlefield } target
            || attacker.Id == target.Id
            || !MagicRules.HasCurrentType(state, first, MagicCardTypes.Creature)
            || !MagicRules.HasCurrentType(state, second, MagicCardTypes.Creature)) return;
        var power = Math.Max(0, MagicRules.PowerOf(state, attacker));
        if (power > 0)
            MagicRules.DealSourceDamageToPermanent(state, runtime, first, second, power, Describe());
    }
}
