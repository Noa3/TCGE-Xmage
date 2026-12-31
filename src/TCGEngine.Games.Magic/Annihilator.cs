// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Annihilator N (CR 702.86): "Whenever this creature attacks, defending player sacrifices N permanents." An own-attack
/// trigger; the defending player chooses through the standard sacrifice question (SacrificeRequest).
/// </summary>
internal static partial class Annihilator
{
    [GeneratedRegex(@"\AAnnihilator (?<n>\d{1,2})(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static int? Amount(string line) =>
        Line().Match(line.Trim()) is { Success: true } match && int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            && n > 0 ? n : null;

    internal static TriggeredAbility? Read(XmageCard card, string line, string id) =>
        Amount(line) is { } n && card.Types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase)
            ? new TriggeredAbility(id, $"Whenever {card.Name} attacks", TriggerType.OnAttacks, [], [], [new DefendingPlayerSacrificesEffect(n)],
                line.Trim(), [new BattleCryRecipe.SelfDeclaredAttackCondition()])
            : null;

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnAttacks, Costs.Count: 0, Targets.Count: 0, Effects: [DefendingPlayerSacrificesEffect effect],
            Conditions: [BattleCryRecipe.SelfDeclaredAttackCondition] }
        && Amount(ability.Text) == effect.Count && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text);
}

/// <summary>"defending player sacrifices N permanents": the player this creature attacks chooses N permanents they control.</summary>
internal sealed class DefendingPlayerSacrificesEffect(int count) : EffectComponent
{
    internal int Count { get; } = count;
    public override string Id => $"defending-player-sacrifices:{Count}";
    public override string Describe() => $"defending player sacrifices {Count} permanent{(Count == 1 ? "" : "s")}";

    public override void Resolve(EffectContext ctx)
    {
        // CR 702.86a / 802.2a: the player this creature attacks.
        var defending = DefendingPlayer.Of(ctx) ?? PlayerId.None;
        if (!defending.IsValid || !ctx.State.TryGetPlayer(defending, out var player) || player.HasLost) return;
        var options = ctx.State.Zone(ZoneId.Battlefield).Order.Select(id => ctx.State.Cards.Get(id))
            .Where(card => card.Controller == defending && card.Zone.Kind == ZoneKind.Battlefield)
            .Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                card.IsFaceDown ? "Face-down permanent" : ctx.State.Cards.GetDefinition(card.Id).Name, card.Id))
            .ToArray();
        if (options.Length == 0) return;
        if (options.Length <= Count)
        {
            var all = options.Select(option => option.Card!.Value).ToArray();
            if (all.Length == 1) Sacrifices.One(ctx.Runtime, all[0]);
            else Sacrifices.Together(ctx.Runtime, all);
            return;
        }
        ctx.Runtime.CreateDecision(new DecisionRequest(ctx.Runtime.NewDecisionId(), defending, DecisionKind.ChooseCard,
            $"Sacrifice {Count} permanents.", options, Count, Count, SacrificeEffect.KeyFor(ctx)));
    }
}
