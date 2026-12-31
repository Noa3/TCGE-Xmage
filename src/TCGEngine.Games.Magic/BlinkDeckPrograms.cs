// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Equipped creature gets +P/+T and is goaded." on an Equipment without an Equip ability (Bloodthirsty Blade): the stats and
/// the goad apply while it is attached (CR 301.5c, 701.15b); its own activation attaches it to an opponent's creature.
/// </summary>
internal static partial class GoadingEquipment
{
    [GeneratedRegex(@"\AEquipped creature gets (?<p>\+\d)/(?<t>\+\d) and is goaded\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static EquipmentAttachment.Rules? RulesOf(CardDefinition definition)
    {
        if (!EquipmentAttachment.IsEquipment(definition) || !definition.OracleText.Contains("is goaded", StringComparison.Ordinal)) return null;
        foreach (var field in definition.OracleText.Split('$'))
            if (Line().Match(field.Trim()) is { Success: true } match)
                return new EquipmentAttachment.Rules(0, int.Parse(match.Groups["p"].Value[1..]), int.Parse(match.Groups["t"].Value[1..])) { Goaded = true };
        return null;
    }

    /// <summary>The whole card: the goad grant line and its own attach activation, nothing else (no Equip, no keywords).</summary>
    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        RulesOf(definition) is not null && definition.Keywords.Count == 0
        && definition.OracleText.Split('$').Count(field => field.Trim().Length > 0) == 2
        && pool.GetAbilities(definition).Count(ability => ability is not TriggeredAbility) == 1
        && pool.GetAbilities(definition).OfType<ActivatedAbility>().SingleOrDefault() is
            { Effects: [AttachSourceToTargetEffect], Targets: [EntryPermanentTargetSpec { Subject: "creature an opponent controls" }], IsManaAbility: false };

    /// <summary>The attached goading Equipment of this creature.</summary>
    internal static IEnumerable<CardInstance> Attached(MatchState state, CardInstance creature) => state.Battlefields.Where(equipment =>
        !equipment.IsFaceDown && equipment.AttachedTo == creature.Id && equipment.Id != creature.Id
        && RulesOf(state.Cards.GetDefinition(equipment.Id)) is { Goaded: true });
}

internal static partial class ExactActivationBody
{
    [GeneratedRegex(@"\AAttach (?<who>.+?) to target creature an opponent controls\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex AttachToOpponentsCreature();

    private static (IReadOnlyList<ITargetSpec> Targets, IReadOnlyList<IEffect> Effects)? ReadBlinkDeckBodies(string name, string body)
    {
        var text = body.Trim();
        if (AttachToOpponentsCreature().Match(text) is { Success: true } attach && attach.Groups["who"].Value == name)
            return ([new EntryPermanentTargetSpec("creature an opponent controls")], [new AttachSourceToTargetEffect()]);
        if (text == "Choose another target creature. Its controller may exile it with an aegis counter on it.")
            return ([new EntryPermanentTargetSpec("creature").AsAnother()], [new AegisExileEffect()]);
        if (text == "Exile this creature, then return it to the battlefield under your control.")
            return ([], [new SelfFlickerNowEffect()]);
        if (text == "Return all exiled cards with aegis counters on them to the battlefield under their owners' control.")
            return ([], [new ReturnAegisCardsEffect()]);
        return null;
    }
}

/// <summary>"Attach ~ to target creature an opponent controls." (the Equipment's own activation).</summary>
internal sealed class AttachSourceToTargetEffect : EffectComponent
{
    public override string Id => "attach-source-to-target";
    public override string Describe() => "attach this Equipment to target creature an opponent controls";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } host) return;
        EquipmentAttachment.AttachByEffect(ctx.State, ctx.Resolution.Source, host.Id);
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source)?.AttachedTo == host.Id)
            ctx.Log($"{MagicCardNames.Name(ctx, ctx.State.Cards.Get(ctx.Resolution.Source))} is attached to {MagicCardNames.Name(ctx, host)}.");
    }
}

/// <summary>
/// "Choose another target creature. Its controller may exile it with an aegis counter on it." (Livio, Oathsworn Sentinel): the
/// target's controller answers (CR 608.2d); the exiled card carries the aegis mark (a counter on a card in exile, CR 122.1).
/// </summary>
internal sealed class AegisExileEffect : ResolutionChoiceEffect
{
    internal const string Tag = "magic.counter:aegis";
    private const string Yes = "aegis:yes:";

    public override string Id => "aegis-exile";
    public override string Describe() => "its controller may exile it with an aegis counter on it";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override string Prompt(MatchState state, PlayerId controller) => "Exile your creature with an aegis counter on it?";
    internal override PlayerId? ChooserOf(MatchState state, AbilityResolution resolution) =>
        resolution.Targets is [var target, ..] && state.Cards.TryGet(target) is { Zone.Kind: ZoneKind.Battlefield } card ? card.Controller : null;
    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];
    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser) =>
        resolution.Targets is [var target, ..] && state.Cards.TryGet(target) is { Zone.Kind: ZoneKind.Battlefield } card && card.Controller == chooser
        && (target != resolution.Source)
            ? [new DecisionOption(Yes + target.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), $"Exile {state.Cards.GetDefinition(target).Name}", target),
                new DecisionOption(DecisionOptions.Decline, "Keep it")]
            : [];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var answer] || !answer.StartsWith(Yes, StringComparison.Ordinal)
            || !long.TryParse(answer.AsSpan(Yes.Length), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value)) return;
        if (state.Cards.TryGet(new CardInstanceId(value)) is not { Zone.Kind: ZoneKind.Battlefield } card || card.Controller != controller) return;
        var exile = ZoneId.Of(ZoneKind.Exile, card.Owner);
        runtime.MoveCard(card.Id, exile);
        if (card.Zone == exile) card.Tags.Add(Tag);
        runtime.Log($"{state.Cards.GetDefinition(card.Id).Name} is exiled with an aegis counter on it.");
    }
}

/// <summary>"Return all exiled cards with aegis counters on them to the battlefield under their owners' control." (Livio).</summary>
internal sealed class ReturnAegisCardsEffect : EffectComponent
{
    public override string Id => "return-aegis-cards";
    public override string Describe() => "return all exiled cards with aegis counters on them to the battlefield under their owners' control";

    public override void Resolve(EffectContext ctx)
    {
        foreach (var card in ctx.State.Cards.All().Where(card => card.Zone.Kind == ZoneKind.Exile && card.Tags.Contains(AegisExileEffect.Tag))
                     .OrderBy(card => card.Id.Value).ToArray())
        {
            card.Tags.Remove(AegisExileEffect.Tag);
            if (ctx.State.Player(card.Owner).HasLost) continue;
            card.Controller = card.Owner;
            ctx.Runtime.MoveCard(card.Id, ZoneId.Battlefield);
            if (card.Zone.Kind != ZoneKind.Battlefield) card.Controller = card.Owner;
        }
    }
}

/// <summary>
/// Paradoxical Outcome: "Return any number of target nonland, nontoken permanents you control to their owners' hands. Draw a card
/// for each card returned to your hand this way." An exact program bound to the whole printed text.
/// </summary>
internal sealed class ParadoxicalOutcomeEffect : EffectComponent
{
    internal const string Text = "Return any number of target nonland, nontoken permanents you control to their owners' hands. Draw a card for each card returned to your hand this way.";
    /// <summary>"any number": no limit (the offers list every set from the largest down, within the offer budget).</summary>
    internal const int MaxTargets = int.MaxValue;

    public override string Id => "paradoxical-outcome";
    public override string Describe() => "return any number of target nonland, nontoken permanents you control to their owners' hands; draw a card for each returned to your hand";

    internal static bool IsLegal(MatchState state, PlayerId chooser, CardInstanceId id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield, IsToken: false } card && card.Controller == chooser
        && !MagicRules.HasCurrentType(state, id, MagicCardTypes.Land);

    internal static ICardAbility? ReadSpell(CardDefinition own, MagicMana.ManaCost? cost, string? programText)
    {
        if (!own.HasType(MagicCardTypes.Instant) || programText is null
            || Regex.Replace(programText.Trim(), @"\s+", " ") != Text) return null;
        var slot = new TargetSpec("target nonland, nontoken permanent you control", (state, chooser, id) => IsLegal(state, chooser, id));
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [new UpToTargetsSpec(slot, MaxTargets, 1)], [new ParadoxicalOutcomeEffect()], own.OracleText);
    }

    public override void Resolve(EffectContext ctx)
    {
        var returned = 0;
        foreach (var target in ctx.Resolution.Targets.Distinct().ToArray())
        {
            if (!IsLegal(ctx.State, ctx.Controller, target)) continue;
            var card = ctx.State.Cards.Get(target);
            var hand = ZoneId.Of(ZoneKind.Hand, card.Owner);
            ctx.Runtime.MoveCard(target, hand);
            if (card.Zone == hand && card.Owner == ctx.Controller) returned++;
        }
        if (returned > 0) ctx.Runtime.DrawCard(ctx.Controller, returned);
        ctx.Log($"{returned} card(s) returned to the hand; draw {returned}.");
    }
}

public static partial class SpellInterpreter
{
    private static ICardAbility? WithParadoxicalOutcome(CardDefinition own, MagicMana.ManaCost? cost) =>
        ParadoxicalOutcomeEffect.ReadSpell(own, cost, ProgramText(own));
}

/// <summary>"it deals N damage to its controller": the triggering attacker is the source of the damage (Vengeful Ancestor).</summary>
internal sealed class EventObjectDamagesItsControllerEffect(int amount) : EffectComponent
{
    internal int Amount { get; } = amount;
    public override string Id => $"event-object-damages-its-controller:{Amount}";
    public override string Describe() => $"that creature deals {Amount} damage to its controller";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.Resolution.EventController is not { Object: var id } || ctx.State.Cards.TryGet(id) is not { } card) return;
        ctx.Runtime.DealDamageToPlayer(new PlayerDamage(card.Id, card.Controller, card.Controller, Amount));
    }
}

/// <summary>"Exile this creature, then return it to the battlefield under your control." (Deadeye Navigator's paired grant).</summary>
internal sealed class SelfFlickerNowEffect : EffectComponent
{
    public override string Id => "self-flicker-now";
    public override string Describe() => "exile this creature, then return it to the battlefield under your control";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } card) return;
        var exile = ZoneId.Of(ZoneKind.Exile, card.Owner);
        ctx.Runtime.MoveCard(card.Id, exile);
        if (card.Zone != exile || !Flicker.CanReturn(ctx.State, card)) return;
        card.Controller = ctx.Controller;
        ctx.Runtime.MoveCard(card.Id, ZoneId.Battlefield);
        if (card.Zone.Kind != ZoneKind.Battlefield) card.Controller = card.Owner;
    }
}
