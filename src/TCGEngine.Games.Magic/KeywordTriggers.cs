// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Keyword abilities that are triggers of the creature itself, read as the sentence their rule spells out:
/// Dethrone (CR 702.105: "Whenever this creature attacks the player with the most life or tied for most life, put a +1/+1 counter
/// on it."), Training (CR 702.149: "Whenever this creature attacks with another creature with greater power, put a +1/+1 counter
/// on this creature.") and Ingest (CR 702.115: "Whenever this creature deals combat damage to a player, that player exiles the top
/// card of their library.").
/// </summary>
internal static partial class KeywordTriggers
{
    [GeneratedRegex(@"\A(?<kw>Dethrone|Training|Ingest|Extort)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Keyword();

    // Firebending N (Avatar): "Whenever this creature attacks, add N {R}. Until end of combat, you
    // don't lose this mana as steps end." The mana rides the stack like every triggered mana ability
    // here, and pools still empty at step boundaries - the float-to-end-of-combat half is not modelled.
    [GeneratedRegex(@"\AFirebending (?<n>\d+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex FirebendingLine();

    // "Firebending X, where X is this creature's power." (Firebending Student): the red mana equals
    // the source's power as the trigger resolves.
    [GeneratedRegex(@"\AFirebending X, where X is (?<who>.+?)'s power\.(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex FirebendingDynamicLine();

    internal static TriggeredAbility? Read(XmageCard card, string line, int index)
    {
        if (FirebendingDynamicLine().Match(line.Trim()) is { Success: true } dynamicFirebending)
        {
            var who = dynamicFirebending.Groups["who"].Value;
            if (who != card.Name && who != "this creature") return null;
            if (!card.Types.Any(type => type.Equals(MagicCardTypes.Creature, StringComparison.OrdinalIgnoreCase))
                && !card.Types.Any(type => type.Equals("Vehicle", StringComparison.OrdinalIgnoreCase))) return null;
            if (ExactTriggerFallback.Read(card, $"Whenever {card.Name} attacks, add {{R}}.", index) is not { } fireBased) return null;
            return new TriggeredAbility(fireBased.Id, "Firebending", fireBased.Trigger, fireBased.Costs, fireBased.Targets,
                [new ScaledManaEffect(MagicColors.Red, new SourcePowerValue())], line.Trim(), fireBased.Conditions,
                needsOnBattlefield: fireBased.NeedsOnBattlefield, step: fireBased.Step);
        }
        if (FirebendingLine().Match(line.Trim()) is { Success: true } firebending)
        {
            if (!card.Types.Any(type => type.Equals(MagicCardTypes.Creature, StringComparison.OrdinalIgnoreCase))
                && !card.Types.Any(type => type.Equals("Vehicle", StringComparison.OrdinalIgnoreCase))) return null;
            var n = int.Parse(firebending.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture);
            var fireSentence = $"Whenever {card.Name} attacks, add {string.Concat(Enumerable.Repeat("{R}", n))}.";
            if (ExactTriggerFallback.Read(card, fireSentence, index) is not { } fireBased) return null;
            return new TriggeredAbility(fireBased.Id, "Firebending", fireBased.Trigger, fireBased.Costs, fireBased.Targets,
                fireBased.Effects, line.Trim(), fireBased.Conditions, needsOnBattlefield: fireBased.NeedsOnBattlefield, step: fireBased.Step);
        }
        if (Keyword().Match(line.Trim()) is not { Success: true } keyword) return null;
        var kw = keyword.Groups["kw"].Value;
        // Extort (CR 702.101) is on permanents of any type; the others are creatures' abilities.
        if (kw != "Extort" && !card.Types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase)
            || kw == "Extort" && !MagicCardTypes.IsPermanent(card.Types)) return null;
        var sentence = kw switch
        {
            "Ingest" => $"Whenever {card.Name} deals combat damage to a player, that player exiles the top card of their library.",
            "Extort" => "Whenever you cast a spell, you may pay {W/B}. If you do, each opponent loses 1 life and you gain that much life.",
            _ => $"Whenever {card.Name} attacks, put a +1/+1 counter on {card.Name}.",
        };
        if (ExactTriggerFallback.Read(card, sentence, index) is not { } based) return null;
        ICondition? extra = kw switch { "Dethrone" => new DethroneCondition(), "Training" => new TrainingCondition(), _ => null };
        return new TriggeredAbility(based.Id, kw, based.Trigger, based.Costs, based.Targets, based.Effects, line.Trim(),
            extra is null ? based.Conditions : [.. based.Conditions, extra], needsOnBattlefield: based.NeedsOnBattlefield, step: based.Step);
    }

    internal static bool IsKeyword(TriggeredAbility ability) =>
        ability.Name is "Dethrone" or "Training" or "Ingest" or "Extort" && Keyword().IsMatch(ability.Text)
        || ability.Name == "Firebending" && (FirebendingLine().IsMatch(ability.Text) || FirebendingDynamicLine().IsMatch(ability.Text));

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        IsKeyword(ability) && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text)
        && Read(new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText }, ability.Text, 0) is { } again
        && again.Trigger == ability.Trigger && again.Targets.Count == 0 && ability.Targets.Count == 0
        && again.Conditions.Select(condition => condition.GetType()).SequenceEqual(ability.Conditions.Select(condition => condition.GetType()))
        && again.Effects.Count == ability.Effects.Count && again.Effects.Zip(ability.Effects).All(pair => pair.First.Id == pair.Second.Id);
}

/// <summary>Dethrone: this creature attacks a player (not a planeswalker) who has the most life or is tied for it.</summary>
internal sealed class DethroneCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "this creature attacks the player with the most life or tied for most life";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> attackers) =>
        attackers.Contains(context.Resolution.Source)
        && context.State.PhaseContext is MagicCombatContext combat
        && MagicRules.AttackedPlaneswalker(context.State, combat, context.Resolution.Source) is null
        // CR 702.105a / 802.2a: the player this creature attacks.
        && context.State.TryGetPlayer(combat.DefenderOf(context.Resolution.Source), out var defender)
        && context.State.Players.Where(player => !player.HasLost).All(player => player.Life <= defender.Life);
}

/// <summary>Training: another attacking creature has greater power than this one.</summary>
internal sealed class TrainingCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "this creature attacks with another creature with greater power";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> attackers) =>
        attackers.Contains(context.Resolution.Source) && context.State.Cards.TryGet(context.Resolution.Source) is { } source
        && attackers.Any(other => other != source.Id && context.State.Cards.TryGet(other) is { } attacker
            && MagicRules.PowerOf(context.State, attacker) > MagicRules.PowerOf(context.State, source));
}

/// <summary>"that player exiles the top card(s) of their library" (Ingest; the damaged player).</summary>
internal sealed class EventPlayerExilesTopEffect(int count = 1) : EffectComponent, IEventPlayerEffect
{
    internal int Count { get; } = count;
    public override string Id => Count == 1 ? "event-player-exiles-top" : $"event-player-exiles-top:{Count}";
    public override string Describe() => Count == 1 ? "that player exiles the top card of their library" : $"that player exiles the top {Count} cards of their library";
    public override void Resolve(EffectContext ctx)
    {
        if (EventPlayer.Of(ctx) is not { } player) return;
        var cards = ctx.State.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.Take(Count).ToArray();
        foreach (var card in cards)
            ctx.Runtime.MoveCard(card, ZoneId.Of(ZoneKind.Exile, player));
    }
}
