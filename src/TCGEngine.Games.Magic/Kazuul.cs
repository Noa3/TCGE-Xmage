// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever a creature an opponent controls attacks, if you're the defending player, put a 3/3 red
/// Ogre creature token onto the battlefield unless that creature's controller pays {3}."
/// (Kazuul, Tyrant of the Cliffs): collected per attacker at declaration (the CreatureAttackTriggers
/// loop), with the attacking creature's controller as the payment's payer.
/// </summary>
internal static partial class KazuulTriggers
{
    // Both wordings ("put a token onto the battlefield" / "create a token"), including the C16
    // catalogue typos "ataccks"/"Oger".
    [GeneratedRegex(@"\AWhenever a creature an opponent controls (?:attacks|ataccks), if you're the defending player, (?:put a|create a) (?<stats>\d+/\d+) (?<cols>[a-z ]+?) (?<subtype>[A-Z][A-Za-z]+) creature token(?: onto the battlefield)? unless that creature's controller pays (?<cost>(?:\{[0-9WUBRG]\})+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    internal static TriggeredAbility? Read(XmageCard card, string line, int index)
    {
        var text = line.Trim();
        var subtype = Sentence().Match(text) is { Success: true } early ? early.Groups["subtype"].Value : "";
        if (subtype == "Oger") subtype = "Ogre";
        if (Sentence().Match(text) is not { Success: true } match
            || TokenDefinitionReader.Read($"Create a {match.Groups["stats"].Value} {match.Groups["cols"].Value} {subtype} creature token.") is not { } token
            || OptionalPaymentEffect.ParseCost(match.Groups["cost"].Value) is not { } cost)
            return null;
        var payment = new OptionalPaymentEffect(cost, match.Groups["cost"].Value,
            [new CreateTokenEffect(token.DefinitionId)], unless: true, eventPayer: true);
        return new TriggeredAbility($"{card.Id}:event{index}", "Whenever a creature an opponent controls attacks, if you're the defending player",
            TriggerType.OnAttacks, [], [], [payment], text,
            [new KazuulAttackCondition()], needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnAttacks, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [KazuulAttackCondition] }
        && Read(new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText }, ability.Text, 0)
            is { } again
        && again.Text == ability.Text
        && again.Effects.Select(effect => effect.Id).SequenceEqual(ability.Effects.Select(effect => effect.Id))
        && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text);
}

/// <summary>An opponent's creature attacks this permanent's controller.</summary>
internal sealed class KazuulAttackCondition : IEventAwareCondition, IEventPlayerCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "a creature an opponent controls attacks you";

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) =>
        context.State.PhaseContext is MagicCombatContext combat
        && subjects.Any(id => context.State.Cards.TryGet(id) is { } attacker
            && attacker.Controller != context.Controller && combat.DefenderOf(id) == context.Controller);
}
