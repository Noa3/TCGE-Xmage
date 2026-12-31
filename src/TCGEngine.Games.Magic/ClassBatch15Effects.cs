// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Choose a nonlegendary creature that saddled it this turn and create a tapped and attacking
/// token that's a copy of it. Sacrifice that token at the beginning of the next end step. Repeat
/// this process once." (Calamity, Galloping Inferno): both choices asked as one pair question.
/// </summary>
internal sealed class CalamityCopyChoiceEffect : ResolutionChoiceEffect
{
    public override string Id => "calamity-copy-choice";

    public override string Describe() => "choose a nonlegendary creature that saddled it this turn and create a tapped and attacking token that's a copy of it; sacrifice that token at the beginning of the next end step; repeat this process once";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Choose a nonlegendary creature that saddled it this turn, twice.";

    internal override bool AutoSingle => true;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var riders = Saddle.SaddledBy(state, source)
            .Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
                && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
                && !MagicRules.HasCurrentSupertype(state, id, "Legendary"))
            .OrderBy(id => id.Value)
            .ToArray();
        var options = new List<DecisionOption>();
        foreach (var first in riders)
            foreach (var second in riders)
                options.Add(new DecisionOption(
                    $"pair:{first.Value.ToString(CultureInfo.InvariantCulture)}:{second.Value.ToString(CultureInfo.InvariantCulture)}",
                    $"{state.Cards.GetDefinition(first).Name} and {state.Cards.GetDefinition(second).Name}", first));
        return options.ToArray();
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen] || !chosen.StartsWith("pair:", StringComparison.Ordinal)) return;
        var parts = chosen.Split(':');
        if (parts.Length != 3
            || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var firstId)
            || !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var secondId)) return;
        var dueTurn = state.Phase is nameof(MagicPhase.End) or nameof(MagicPhase.Cleanup) ? state.TurnNumber + 1 : state.TurnNumber;
        foreach (var riderId in new[] { new CardInstanceId(firstId), new CardInstanceId(secondId) })
        {
            if (state.Cards.TryGet(riderId) is not { Zone.Kind: ZoneKind.Battlefield } rider) continue;
            var token = runtime.CreateToken(rider.DefinitionId, controller, ZoneId.Battlefield);
            token.Tags.Add(GraveyardTokenCopyEffect.SacrificePrefix + dueTurn.ToString(CultureInfo.InvariantCulture));
            runtime.Tap(token.Id);
            if (state.PhaseContext is MagicCombatContext combat)
                MagicRules.PutOntoBattlefieldAttacking(state, token, new AttackTarget(combat.DefendingPlayer), runtime);
            runtime.Log($"Create a tapped and attacking token that's a copy of {state.Cards.GetDefinition(rider.Id).Name}.");
        }
    }
}

/// <summary>
/// "At end of combat, exile it and up to one creature that saddled it this turn, then return
/// those cards to the battlefield under their owner's control." (Fortune, Loyal Steed): the
/// optional rider is chosen as the attack trigger resolves; the exile-and-return is scheduled
/// as an end-of-combat delayed ability (EndOfCombatDelayed.ExileReturn).
/// </summary>
internal sealed class FortuneChoiceEffect : ResolutionChoiceEffect
{
    public override string Id => "fortune-exile-return-choice";

    public override string Describe() => "at end of combat, exile it and up to one creature that saddled it this turn, then return those cards to the battlefield under their owner's control";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Exile up to one creature that saddled it this turn with it at end of combat?";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var riders = Saddle.SaddledBy(state, source)
            .Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield })
            .OrderBy(id => id.Value)
            .Select(id => new DecisionOption($"card:{id.Value.ToString(CultureInfo.InvariantCulture)}",
                state.Cards.GetDefinition(id).Name, id))
            .ToArray();
        return [.. riders, new DecisionOption("none", "Exile only Fortune")];
    }

    // The scheduling happens in the follow-up effect, which resolves with the full resolution context.
    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected is ["none"] ? [] : [new FortuneScheduleEffect(selected[0])];
}

/// <summary>Schedules Fortune's end-of-combat exile-and-return for the source and the chosen rider.</summary>
internal sealed class FortuneScheduleEffect(string riderChoice) : EffectComponent
{
    internal string RiderChoice { get; } = riderChoice;

    public override string Id => "fortune-schedule:" + RiderChoice;

    public override string Describe() => "at end of combat, exile it and the chosen creature, then return them";

    public override void Resolve(EffectContext context)
    {
        var objects = new List<CardInstance>();
        if (context.State.Cards.TryGet(context.Resolution.Source) is { } source) objects.Add(source);
        var riderId = ResolutionChoiceEffect.CardOf(RiderChoice);
        if (context.State.Cards.TryGet(riderId) is { } rider && rider.Id != context.Resolution.Source) objects.Add(rider);
        EndOfCombatDelayed.Schedule(context, EndOfCombatDelayed.ExileReturn, objects);
    }
}

/// <summary>Gitrog's combat-damage trigger support: collected by MagicRules.CollectOwnCombatHit.</summary>
internal static class GitrogTrigger
{
    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        if (ability is not { Trigger: TriggerType.OnCombatDamageDealt, Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0, NeedsOnBattlefield: true, Step.Length: 0, Effects: [GitrogSacrificeChoiceEffect] })
            return false;
        var subjects = definition.Name.Contains(',')
            ? new[] { definition.Name, definition.Name[..definition.Name.IndexOf(',')] }
            : new[] { definition.Name };
        var head = subjects.Select(subject => $"Whenever {subject} deals combat damage to a player, ")
            .FirstOrDefault(h => ability.Text.StartsWith(h, StringComparison.Ordinal));
        return head is not null && ExactTriggerBody.Matches(ability.Text[head.Length..], definition.Name, ability.Effects);
    }
}

/// <summary>
/// "Target &lt;kind&gt; card in your graveyard gains flashback until end of turn. The flashback cost
/// is equal to its mana cost." (Snapcaster Mage, Recoup) - and Archmage's Newt's variant, where
/// the grant is free instead while the Newt is saddled.
/// </summary>
internal sealed class GrantFlashbackEffect(bool freeIfSaddled) : EffectComponent
{
    internal bool FreeIfSaddled { get; } = freeIfSaddled;

    public override string Id => FreeIfSaddled ? "grant-flashback:saddled" : "grant-flashback:mana";

    public override string Describe() => FreeIfSaddled
        ? "target card in your graveyard gains flashback {0} until end of turn instead if this creature is saddled, otherwise flashback equal to its mana cost"
        : "target card in your graveyard gains flashback until end of turn; the flashback cost is equal to its mana cost";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Graveyard } target) return;
        var free = FreeIfSaddled && Saddle.IsSaddled(context.State, context.Resolution.Source);
        Flashback.Grant(target, context.State.TurnNumber, free);
        context.Log($"{context.State.Cards.GetDefinition(target.Id).Name} gains flashback {(free ? "{0}" : "equal to its mana cost")} until end of turn.");
    }
}

/// <summary>"Each instant and sorcery card in your graveyard gains flashback until end of turn..." (Past in Flames).</summary>
internal sealed class GrantFlashbackAllEffect : EffectComponent
{
    public override string Id => "grant-flashback-all:mana";

    public override string Describe() => "each instant and sorcery card in your graveyard gains flashback until end of turn; the flashback cost is equal to its mana cost";

    public override void Resolve(EffectContext context)
    {
        foreach (var id in context.State.Zone(ZoneId.Of(ZoneKind.Graveyard, context.Controller)).Order.ToArray())
        {
            var definition = context.State.Cards.GetDefinition(id);
            if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) continue;
            if (context.State.Cards.TryGet(id) is { } card) Flashback.Grant(card, context.State.TurnNumber, free: false);
        }
    }
}

/// <summary>
/// "You may sacrifice a creature that saddled it this turn. If you do, draw X cards, then put up
/// to X land cards from your hand onto the battlefield tapped, where X is the sacrificed
/// creature's power." (The Gitrog, Ravenous Ride): sacrifice and draw on the answer, the land
/// drop as the follow-up question; X rides on the sacrificed card's tag.
/// </summary>
internal sealed class GitrogSacrificeChoiceEffect : ResolutionChoiceEffect
{
    internal const string XTagPrefix = "magic.gitrog-x:";

    public override string Id => "gitrog-sacrifice-choice";

    public override string Describe() => "you may sacrifice a creature that saddled it this turn; if you do, draw X cards, then put up to X land cards from your hand onto the battlefield tapped, where X is the sacrificed creature's power";

    // One prompt for both questions: Prompt has no source to tell the phases apart by.
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Sacrifice a creature that saddled it this turn?";

    internal override int MinSelections(int options) => 0;

    internal override int MaxSelections(int options) => options;

    internal static int LimitOf(MatchState state, CardInstanceId source)
    {
        if (state.Cards.TryGet(source) is not { } card) return 0;
        var limit = 0;
        foreach (var tag in card.Tags)
            if (tag.StartsWith(XTagPrefix, StringComparison.Ordinal)
                && int.TryParse(tag.AsSpan(XTagPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
                limit = parsed;
        return limit;
    }

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        // Second question (the Gitrog carries the recorded X): land cards from hand, up to X.
        if (state.Cards.TryGet(source) is { } gitrog
            && gitrog.Tags.Any(tag => tag.StartsWith(XTagPrefix, StringComparison.Ordinal)))
        {
            var lands = state.Zone(ZoneId.Of(ZoneKind.Hand, controller)).Order
                .Where(id => state.Cards.TryGet(id) is { } card && MagicRules.HasCurrentType(state, id, MagicCardTypes.Land))
                .Select(id => new DecisionOption($"land:{id.Value.ToString(CultureInfo.InvariantCulture)}",
                    state.Cards.GetDefinition(id).Name, id))
                .ToArray();
            return [.. lands.Take(Math.Max(0, LimitOf(state, source))), new DecisionOption("none", "Put none")];
        }
        var riders = Saddle.SaddledBy(state, source)
            .Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield })
            .OrderBy(id => id.Value)
            .Select(id => new DecisionOption($"card:{id.Value.ToString(CultureInfo.InvariantCulture)}",
                state.Cards.GetDefinition(id).Name, id))
            .ToArray();
        return [.. riders, new DecisionOption("none", "Sacrifice nothing")];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        foreach (var choice in selected)
        {
            if (choice == "none") continue;
            if (choice.StartsWith("land:", StringComparison.Ordinal))
            {
                var land = CardOf(choice);
                if (state.Cards.TryGet(land) is { Zone.Kind: ZoneKind.Hand })
                {
                    runtime.MoveCard(land, ZoneId.Battlefield);
                    runtime.Tap(land);
                }
                continue;
            }
            var riderId = CardOf(choice);
            if (state.Cards.TryGet(riderId) is not { Zone.Kind: ZoneKind.Battlefield } rider) continue;
            var power = Math.Max(0, MagicRules.PowerOf(state, rider));
            rider.Tags.Add(XTagPrefix + power.ToString(CultureInfo.InvariantCulture));
            Sacrifices.Together(runtime, [riderId]);
            if (power > 0) runtime.DrawCard(controller, power);
        }
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected.Count == 1 && selected[0].StartsWith("card:", StringComparison.Ordinal)
            ? [new GitrogRecordXEffect(selected[0]), this]
            : [];
}

/// <summary>Copies the sacrificed rider's X tag onto the Gitrog so its second question can read the limit.</summary>
internal sealed class GitrogRecordXEffect(string riderChoice) : EffectComponent
{
    internal string RiderChoice { get; } = riderChoice;

    public override string Id => "gitrog-record-x:" + RiderChoice;

    public override string Describe() => "record the sacrificed creature's power";

    public override void Resolve(EffectContext context)
    {
        var riderId = ResolutionChoiceEffect.CardOf(RiderChoice);
        if (context.State.Cards.TryGet(riderId) is not { } rider
            || context.State.Cards.TryGet(context.Resolution.Source) is not { } gitrog) return;
        foreach (var tag in rider.Tags.Where(t => t.StartsWith(GitrogSacrificeChoiceEffect.XTagPrefix, StringComparison.Ordinal)))
            if (!gitrog.Tags.Contains(tag)) gitrog.Tags.Add(tag);
    }
}


