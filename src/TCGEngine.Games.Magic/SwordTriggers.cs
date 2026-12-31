// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever equipped creature deals combat damage to a player, ..." (the Sword cycle) and the Aura
/// twin "Whenever enchanted creature deals combat damage to a player, ...": TriggerType.OnCombatDamageDealt
/// collected by MagicRules.CollectOwnCombatHit for the Equipment/Aura attached to the fighting creature
/// (CR 603.2). Untargeted bodies come from ExactTriggerBody, single-target bodies from TargetedTriggerBody.
/// </summary>
internal static partial class AttachedCombatDamageTriggers
{
    private static readonly string[] Heads =
        ["Whenever equipped creature deals combat damage to a player, ", "Whenever enchanted creature deals combat damage to a player, "];

    private static string? BodyOf(string text) =>
        Heads.FirstOrDefault(head => text.StartsWith(head, StringComparison.Ordinal)) is { } head ? text[head.Length..] : null;

    internal static TriggeredAbility? Read(XmageCard card, string line, int index)
    {
        var text = line.Trim();
        if (BodyOf(text) is not { } body) return null;
        var id = $"{card.Id}:event{index}";
        // "Sword of War and Peace deals damage to that player equal to the number of cards in their
        // hand and you gain 1 life for each card in your hand."
        if (body == $"{card.Name} deals damage to that player equal to the number of cards in their hand and you gain 1 life for each card in your hand.")
            return new TriggeredAbility(id, text[..text.IndexOf(',')], TriggerType.OnCombatDamageDealt, [], [],
                [new WarPeaceEffect()], text,
                [new AttachedCombatDamageCondition()], needsOnBattlefield: true, step: "");
        // "you put a 2/2 green Wolf creature token onto the battlefield and that player puts the top ten
        // cards of their library into their graveyard" (Sword of Body and Mind).
        if (body == "you put a 2/2 green Wolf creature token onto the battlefield and that player puts the top ten cards of their library into their graveyard."
            && TokenDefinitionReader.Read("Create a 2/2 green Wolf creature token.") is { } wolf)
            return new TriggeredAbility(id, text[..text.IndexOf(',')], TriggerType.OnCombatDamageDealt, [], [],
                [new CreateTokenEffect(wolf.DefinitionId), new EventPlayerMillsEffect(10)], text,
                [new AttachedCombatDamageCondition()], needsOnBattlefield: true, step: "");
        // "that player discards a card and you untap all lands you control" (Sword of Feast and Famine).
        if (body == "that player discards a card and you untap all lands you control.")
            return new TriggeredAbility(id, text[..text.IndexOf(',')], TriggerType.OnCombatDamageDealt, [], [],
                [new DiscardEffect(1, DrawCardsEffect.EventPlayer), new UntapAllLandsYouControlEffect()], text,
                [new AttachedCombatDamageCondition()], needsOnBattlefield: true, step: "");
        // "destroy up to one target planeswalker and up to one target artifact" (Sword of Sinew and Steel).
        if (body == "destroy up to one target planeswalker and up to one target artifact.")
            return new TriggeredAbility(id, text[..text.IndexOf(',')], TriggerType.OnCombatDamageDealt, [], [],
                [new DestroyUpToOneEachEffect()],
                text, [new AttachedCombatDamageCondition()], needsOnBattlefield: true, step: "");
        // "put a +1/+1 counter on a creature you control, then proliferate" (Sword of Truth and Justice).
        if (body == "put a +1/+1 counter on a creature you control, then proliferate.")
            return new TriggeredAbility(id, text[..text.IndexOf(',')], TriggerType.OnCombatDamageDealt, [], [],
                [new PutCounterOnCreatureYouControlEffect()], text,
                [new AttachedCombatDamageCondition()], needsOnBattlefield: true, step: "");
        // "that player loses half their life" / "that player sacrifices a land" are the damaged
        // player's event bodies (PlayerDamageTriggers, collected at ApplyPlayerDamage); this reader
        // must not claim them with its own condition.
        if (Regex.IsMatch(body, @"\bthat player\b", RegexOptions.IgnoreCase)) return null;
        // "Sword of Fire and Ice deals 2 damage to any target and you draw a card."
        if (body == $"{card.Name} deals 2 damage to any target and you draw a card.")
            return TargetedTriggerBody.Expand(new TriggeredAbility(id, text[..text.IndexOf(',')], TriggerType.OnCombatDamageDealt, [], [],
                [new TargetedBody(new DamageTargetSpec(), [new DamageTargetEffect(2), new DrawCardsEffect(1)])], text,
                [new AttachedCombatDamageCondition()], needsOnBattlefield: true, step: ""));
        // "you gain 3 life and you may return up to one target creature card from your graveyard to your hand."
        if (body == "you gain 3 life and you may return up to one target creature card from your graveyard to your hand.")
            return new TriggeredAbility(id, text[..text.IndexOf(',')], TriggerType.OnCombatDamageDealt, [], [],
                [new ChangeLifeEffect(3), new ReturnUpToOneCreatureFromGraveyardEffect()], text,
                [new AttachedCombatDamageCondition()], needsOnBattlefield: true, step: "");
        if (Regex.IsMatch(body, @"\bit\b", RegexOptions.IgnoreCase) && !ExactTriggerBody.PronounIsInternal(body)) return null;
        if (ExactTriggerBody.Read(body, card.Name) is { Count: > 0 } effects && !ExactTriggerBody.HasUnanswerableScry(effects))
            return new TriggeredAbility(id, text[..text.IndexOf(',')], TriggerType.OnCombatDamageDealt, [], [], effects, text,
                [new AttachedCombatDamageCondition()], needsOnBattlefield: true, step: "");
        if (TargetedTriggerBody.Read(body, card.Name, another: true) is { } targeted)
            return TargetedTriggerBody.Expand(new TriggeredAbility(id, text[..text.IndexOf(',')], TriggerType.OnCombatDamageDealt, [], [], [targeted],
                text, [new AttachedCombatDamageCondition()], needsOnBattlefield: true, step: ""));
        return null;
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnCombatDamageDealt, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [AttachedCombatDamageCondition] }
        && Read(new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText }, ability.Text, 0)
            is { } again
        && again.Targets.Count == ability.Targets.Count
        && again.Effects.Count == ability.Effects.Count
        && again.Effects.Zip(ability.Effects).All(pair => pair.First.Id == pair.Second.Id)
        && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text);

    internal static bool IsAttachedTo(MatchState state, CardInstanceId source, CardInstanceId creature) =>
        state.Cards.TryGet(source) is { AttachedTo: { } host } && host == creature;
}

/// <summary>The creature this Equipment or Aura is attached to is the one that dealt the combat damage.</summary>
internal sealed class AttachedCombatDamageCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "the equipped or enchanted creature deals combat damage to a player";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) =>
        context.State.Cards.TryGet(context.Resolution.Source) is { AttachedTo: { } host } && subjects.Contains(host);
}

/// <summary>"you may return up to one target creature card from your graveyard to your hand" (Sword of Light and Shadow).</summary>
internal sealed class ReturnUpToOneCreatureFromGraveyardEffect : ResolutionChoiceEffect
{
    public override string Id => "return-up-to-one-creature-from-graveyard";
    public override string Describe() => "you may return up to one target creature card from your graveyard to your hand";
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Return a creature card from your graveyard to your hand?";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var options = state.Zone(ZoneId.Of(ZoneKind.Graveyard, controller)).Order
            .Where(id => MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature))
            .Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id))
            .ToArray();
        return [.. options, new DecisionOption(DecisionOptions.Decline, "Do nothing")];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen] || chosen == DecisionOptions.Decline) return;
        var card = CardOf(chosen);
        if (state.Cards.TryGet(card) is { Zone.Kind: ZoneKind.Graveyard } buried && buried.Owner == controller)
            runtime.MoveCard(card, ZoneId.Of(ZoneKind.Hand, controller));
    }
}

/// <summary>
/// "Sword of War and Peace deals damage to that player equal to the number of cards in their hand and
/// you gain 1 life for each card in your hand." Both counts read at resolution.
/// </summary>
internal sealed class WarPeaceEffect : EffectComponent, IEventPlayerEffect
{
    public override string Id => "war-and-peace";
    public override string Describe() => "deals damage to that player equal to the number of cards in their hand; gain 1 life for each card in your hand";

    public override void Resolve(EffectContext ctx)
    {
        if (EventPlayer.Of(ctx) is not { } damaged) return;
        var damage = ctx.State.Zone(ZoneId.Of(ZoneKind.Hand, damaged)).Order.Count;
        if (damage > 0)
            ctx.Runtime.DealDamageToPlayer(new PlayerDamage(ctx.Resolution.Source, ctx.Controller, damaged, damage));
        var gain = ctx.State.Zone(ZoneId.Of(ZoneKind.Hand, ctx.Controller)).Order.Count;
        if (gain > 0)
        {
            ctx.Runtime.GainLife(ctx.Controller, gain);
            ctx.Log($"{ctx.Controller} gains {gain} life.");
        }
    }
}

/// <summary>"Untap all lands you control" (Sword of Feast and Famine).</summary>
internal sealed class UntapAllLandsYouControlEffect : EffectComponent
{
    public override string Id => "untap-all-lands-you-control";
    public override string Describe() => "untap all lands you control";

    public override void Resolve(EffectContext ctx)
    {
        foreach (var land in ctx.State.Battlefields.Where(card => card.Controller == ctx.Controller && card.IsTapped
                     && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Land)).ToArray())
            ctx.Runtime.Untap(land.Id);
    }
}

/// <summary>
/// "Destroy up to one target planeswalker and up to one target artifact." (Sword of Sinew and Steel):
/// two sequential questions (planeswalker, then artifact), because trigger placement only binds
/// single-target-spec shapes. Option id prefixes mark the phase ("pw:" / "art:"); the planeswalker
/// choice rides a source tag into the follow-up that destroys both.
/// </summary>
internal sealed class DestroyUpToOneEachEffect : ResolutionChoiceEffect
{
    internal const string PhasePrefix = "magic.sinew-phase:";
    internal const string PlaneswalkerPrefix = "magic.sinew-planeswalker:";

    public override string Id => "destroy-up-to-one-each";
    public override string Describe() => "destroy up to one target planeswalker and up to one target artifact";
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Destroy up to one target planeswalker and up to one target artifact.";

    private static bool InPhaseTwo(MatchState state, AbilityResolution resolution) =>
        state.Cards.TryGet(resolution.Source) is { } source
        && source.Tags.Contains(FormattableString.Invariant($"{PhasePrefix}{resolution.Id.Value}"));

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        var phaseTwo = InPhaseTwo(state, resolution);
        var type = phaseTwo ? MagicCardTypes.Artifact : "Planeswalker";
        var prefix = phaseTwo ? "art" : "pw";
        var options = state.Battlefields
            .Where(card => MagicRules.HasCurrentType(state, card.Id, type))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption($"{prefix}:{card.Id.Value}", state.Cards.GetDefinition(card.Id).Name, card.Id))
            .ToArray();
        return [.. options, new DecisionOption($"{prefix}:none", "Do nothing")];
    }

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        [new DecisionOption("pw:none", "Do nothing")];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        // Phase one only records (FollowUp); phase two destroys the artifact here and the
        // recorded planeswalker in the follow-up.
        if (selected is not [var chosen] || !chosen.StartsWith("art:", StringComparison.Ordinal)) return;
        if (chosen == "art:none") return;
        var artifact = CardOf(chosen);
        if (state.Cards.TryGet(artifact) is { Zone.Kind: ZoneKind.Battlefield })
            runtime.DestroyPermanent(artifact, Describe(), allowRegeneration: true);
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected is [var chosen] && chosen.StartsWith("pw:", StringComparison.Ordinal)
            ? [new RecordPlaneswalkerEffect(chosen), this]
            : [new SinewFinishEffect(selected.FirstOrDefault() ?? "art:none")];

    private sealed class RecordPlaneswalkerEffect(string selected) : EffectComponent
    {
        public override string Id => "sinew-record";
        public override string Describe() => "choose up to one target artifact";
        public override void Resolve(EffectContext context)
        {
            if (context.State.Cards.TryGet(context.Resolution.Source) is not { } source) return;
            source.Tags.Add(FormattableString.Invariant($"{PhasePrefix}{context.Resolution.Id.Value}"));
            if (selected.StartsWith("pw:", StringComparison.Ordinal) && selected != "pw:none"
                && long.TryParse(selected[3..], System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out var id))
                source.Tags.Add(FormattableString.Invariant($"{PlaneswalkerPrefix}{context.Resolution.Id.Value}={id}"));
        }
    }

    private sealed class SinewFinishEffect(string selected) : EffectComponent
    {
        public override string Id => "sinew-finish";
        public override string Describe() => "destroy the chosen permanents";
        public override void Resolve(EffectContext context)
        {
            _ = selected;
            if (context.State.Cards.TryGet(context.Resolution.Source) is not { } source) return;
            var prefix = FormattableString.Invariant($"{PlaneswalkerPrefix}{context.Resolution.Id.Value}=");
            var tag = source.Tags.FirstOrDefault(tag => tag.StartsWith(prefix, StringComparison.Ordinal));
            if (tag is not null
                && long.TryParse(tag[prefix.Length..], System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out var id)
                && context.State.Cards.TryGet(new CardInstanceId(id)) is { Zone.Kind: ZoneKind.Battlefield })
                context.Runtime.DestroyPermanent(new CardInstanceId(id),
                    "destroy up to one target planeswalker and up to one target artifact", allowRegeneration: true);
        }
    }
}

/// <summary>"Put a +1/+1 counter on a creature you control, then proliferate." (Sword of Truth and Justice):
/// the counter's recipient is chosen on resolution; proliferate then adds a counter of each kind to every
/// permanent and player with counters (choosing all recipients, always a legal proliferate choice — the
/// recipient question is the documented deviation, since ProliferateChoice only binds solo programs).</summary>
internal sealed class PutCounterOnCreatureYouControlEffect : ResolutionChoiceEffect
{
    public override string Id => "counter-on-creature-you-control";
    public override string Describe() => "put a +1/+1 counter on a creature you control, then proliferate";
    internal override bool AutoSingle => true;
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Put a +1/+1 counter on a creature you control.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        state.Battlefields.Where(card => card.Controller == controller
                && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption($"card:{card.Id.Value}", state.Cards.GetDefinition(card.Id).Name, card.Id))
            .ToArray();

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is [var chosen])
        {
            var creature = CardOf(chosen);
            if (state.Cards.TryGet(creature) is { Zone.Kind: ZoneKind.Battlefield })
                runtime.AddCounter(creature, MagicCounters.PlusOnePlusOne, 1);
        }
        ProliferateAll(state, runtime);
    }

    internal override void NoOptions(EffectContext context) => ProliferateAll(context.State, context.Runtime);

    private static void ProliferateAll(MatchState state, IEffectRuntime runtime)
    {
        foreach (var card in state.Battlefields.ToArray())
            foreach (var kind in card.Counters.Where(counter => counter.Amount > 0).Select(counter => counter.Type).Distinct())
                runtime.AddCounter(card.Id, kind, 1);
        foreach (var player in state.Players.Where(seat => !seat.HasLost && seat.Resources[MagicCounters.Poison] > 0))
            PoisonDamage.Give(state, runtime, player.Id, 1);
    }
}
