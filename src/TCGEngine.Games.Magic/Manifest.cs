// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Who manifests: the ability's controller, or the controller of its target (a permanent, or the countered spell).</summary>
internal enum ManifestWho { Controller, TargetController, StackTargetController }

/// <summary>Manifest (CR 701.62) and manifest dread (CR 701.62a): library cards put onto the battlefield face down as 2/2 creatures.</summary>
internal static class Manifests
{
    internal const string ManifestedTagPrefix = "magic.manifested:";
    internal const string ManifestedByTagPrefix = "magic.manifested-by:";
    /// <summary>Persistent mark of a permanent that entered by manifesting: only those may turn up for their mana cost (CR 701.62b).</summary>
    internal const string PermanentTag = "magic.manifested-permanent";

    internal static PlayerId? PlayerOf(MatchState state, AbilityResolution resolution, ManifestWho who) => who switch
    {
        ManifestWho.Controller => resolution.Controller,
        ManifestWho.TargetController => resolution.Targets.Count > 0
            && state.Cards.TryGet(resolution.Targets[0]) is { } target ? target.Controller : null,
        ManifestWho.StackTargetController => resolution.StackTargets.Count > 0
            && state.Stack.FirstOrDefault(entry => entry.Id == resolution.StackTargets[0]) is { } entry
            ? state.Cards.TryGet(MagicRules.SpellCardOf(entry))?.Controller ?? entry.Controller : null,
        _ => null,
    };

    /// <summary>Puts a library card onto the battlefield face down (set before the move: entry observers must not see its printed face).</summary>
    internal static void PutFaceDown(MatchState state, IEffectRuntime runtime, CardInstanceId card, string? tag)
    {
        var instance = state.Cards.Get(card);
        instance.IsFaceDown = true;
        instance.Tags.Add(PermanentTag);
        if (tag is not null) instance.Tags.Add(tag);
        runtime.MoveCard(card, ZoneId.Battlefield);
    }

    internal static CardInstanceId[] TopOf(MatchState state, PlayerId player, int count) =>
        state.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.Take(count).ToArray();
}

/// <summary>"Manifest the top card(s) of your library": no choice, the top card(s) go face down.</summary>
internal sealed class ManifestTopEffect(int count, ManifestWho who = ManifestWho.Controller) : EffectComponent
{
    internal int Count { get; } = count;
    internal ManifestWho Who { get; } = who;
    public override string Id => $"manifest:{Count}" + (Who == ManifestWho.Controller ? string.Empty : Who == ManifestWho.TargetController ? ":target-controller" : ":stack-controller");
    public override string Describe() => $"manifest the top {(Count == 1 ? "card" : "two cards")} of " + (Who == ManifestWho.Controller ? "your" : "their") + " library";

    public override void Resolve(EffectContext context)
    {
        if (Manifests.PlayerOf(context.State, context.Resolution, Who) is not { } player) return;
        for (var i = 0; i < Count; i++)
        {
            if (Manifests.TopOf(context.State, player, 1) is not [var top]) break;
            Manifests.PutFaceDown(context.State, context.Runtime, top,
                Manifests.ManifestedTagPrefix + context.Resolution.Id.Value.ToString(CultureInfo.InvariantCulture));
            context.Log($"{player} manifests a card face down.");
        }
    }
}

/// <summary>"Manifest dread": look at the top two cards, put one onto the battlefield face down, the other into the graveyard.</summary>
internal sealed class ManifestDreadEffect(ManifestWho who = ManifestWho.Controller, bool attachSource = false) : ResolutionChoiceEffect
{
    private CardInstanceId? _source;
    internal ManifestWho Who { get; } = who;
    internal bool AttachSource { get; } = attachSource;
    public override string Id => "manifest-dread" + (Who == ManifestWho.Controller ? string.Empty : Who == ManifestWho.TargetController ? ":target-controller" : ":stack-controller")
        + (AttachSource ? ":attach-source" : string.Empty);
    public override string Describe() => "manifest dread";
    internal override bool LooksAtLibrary => true;
    internal override bool AutoSingle => true;
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Manifest dread: choose a card to put onto the battlefield face down. The other card goes to your graveyard.";
    internal override PlayerId? ChooserOf(MatchState state, AbilityResolution resolution) =>
        Manifests.PlayerOf(state, resolution, Who);

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        _source = source;
        return [.. Manifests.TopOf(state, controller, 2)
            .Select(card => new DecisionOption($"card:{card.Value}", state.Cards.GetDefinition(card).Name, card))];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen] || chosen == DecisionOptions.Decline) return;
        var manifest = CardOf(chosen);
        var top = Manifests.TopOf(state, controller, 2);
        if (!top.Contains(manifest) || state.Cards.TryGet(manifest) is not { Zone.Kind: ZoneKind.Library }) return;
        Manifests.PutFaceDown(state, runtime, manifest,
            AttachSource && _source is { } source ? Manifests.ManifestedByTagPrefix + source.Value.ToString(CultureInfo.InvariantCulture) : null);
        runtime.Log($"{controller} manifests a card face down (manifest dread).");
        foreach (var other in top.Where(card => card != manifest))
            if (state.Cards.TryGet(other) is { Zone.Kind: ZoneKind.Library } rest)
                runtime.MoveCard(other, ZoneId.Of(ZoneKind.Graveyard, rest.Owner));
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen] || chosen == DecisionOptions.Decline) return [];
        var manifest = CardOf(chosen);
        return [(manifest, ZoneKind.Battlefield),
            .. Manifests.TopOf(state, controller, 2).Where(card => card != manifest).Select(card => (card, ZoneKind.Graveyard))];
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        AttachSource ? [new AttachSourceToManifestedEffect()] : [];
}

/// <summary>"then attach this Equipment to that creature" after manifesting dread with this Equipment (Conductive Machete).</summary>
internal sealed class AttachSourceToManifestedEffect : EffectComponent
{
    public override string Id => "attach-source-to-manifested";
    public override string Describe() => "attach this Equipment to the manifested creature";

    public override void Resolve(EffectContext context)
    {
        var source = context.Resolution.Source;
        if (context.State.Cards.TryGet(source) is not { Zone.Kind: ZoneKind.Battlefield } equipment) return;
        var prefix = Manifests.ManifestedByTagPrefix + source.Value.ToString(CultureInfo.InvariantCulture);
        if (context.State.Battlefields.FirstOrDefault(card => card.Tags.Contains(prefix)) is not { } host) return;
        if (equipment.AttachedTo != host.Id) LoseSourceKeywordEffect.OnAttachmentChanged(equipment);
        equipment.AttachedTo = host.Id;
    }
}

/// <summary>"you may manifest the top card of your library": the controller declines or manifests the top card.</summary>
internal sealed class ManifestMayEffect : ResolutionChoiceEffect
{
    public override string Id => "manifest-may";
    public override string Describe() => "you may manifest the top card of your library";
    internal override bool LooksAtLibrary => true;
    internal override string Prompt(MatchState state, PlayerId controller) => "Manifest the top card of your library?";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        Manifests.TopOf(state, controller, 1) is [var top]
            ? [new DecisionOption("manifest", $"Manifest {state.Cards.GetDefinition(top).Name} face down", top),
                new DecisionOption(DecisionOptions.Decline, "Do not manifest")]
            : [];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not ["manifest"]) return;
        if (Manifests.TopOf(state, controller, 1) is not [var top]) return;
        Manifests.PutFaceDown(state, runtime, top, null);
        runtime.Log($"{controller} manifests a card face down.");
    }
}

/// <summary>"{T}: Manifest a card from your hand" (Scroll of Fate): a card from hand goes face down.</summary>
internal sealed class ManifestFromHandEffect : ResolutionChoiceEffect
{
    public override string Id => "manifest-from-hand";
    public override string Describe() => "manifest a card from your hand";
    internal override bool AutoSingle => true;
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Manifest a card from your hand: choose a card to put onto the battlefield face down.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        [.. state.Zone(ZoneId.Of(ZoneKind.Hand, controller)).Order
            .Select(card => new DecisionOption($"card:{card.Value}", state.Cards.GetDefinition(card).Name, card))];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen]) return;
        var card = CardOf(chosen);
        if (state.Cards.TryGet(card) is not { Zone.Kind: ZoneKind.Hand }) return;
        Manifests.PutFaceDown(state, runtime, card, null);
        runtime.Log($"{controller} manifests a card face down.");
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller, IReadOnlyList<string> selected) =>
        selected is [var chosen] && chosen != DecisionOptions.Decline ? [(CardOf(chosen), ZoneKind.Battlefield)] : [];
}

/// <summary>"then put N +1/+1 counter(s) on it" after manifesting (Formless Nurturing, Fierce Invocation): the manifested permanents of this resolution.</summary>
internal sealed class CounterOnManifestedEffect(int amount) : EffectComponent
{
    internal int Amount { get; } = amount;
    public override string Id => $"counter-manifested:{Amount}";
    public override string Describe() => $"put {Amount} +1/+1 counters on the manifested creature";

    public override void Resolve(EffectContext context)
    {
        var prefix = Manifests.ManifestedTagPrefix + context.Resolution.Id.Value.ToString(CultureInfo.InvariantCulture);
        foreach (var card in context.State.Battlefields.Where(card => card.Tags.Contains(prefix)).ToArray())
            context.Runtime.AddCounter(card.Id, MagicCounters.PlusOnePlusOne, Amount);
    }
}

/// <summary>Turning a manifested creature face up by paying its mana cost (CR 701.62b): a special action, like unmorphing.</summary>
internal static class ManifestTurnUp
{
    internal const string Suffix = ":manifest-turn-up";

    internal static bool IsId(string abilityId) => abilityId.EndsWith(Suffix, StringComparison.Ordinal);

    internal static bool IsTurnUp(ICardAbility ability) =>
        ability is ActivatedAbility { Effects: [ManifestTurnFaceUpEffect] } activated && IsId(activated.Id);

    /// <summary>The turn-face-up special action for a creature card's printed mana cost, or null when it has none usable (X costs are not offered).</summary>
    internal static ActivatedAbility? AbilityOf(CardDefinition definition)
    {
        if (!definition.HasType(MagicCardTypes.Creature) || definition.PrintedManaCost is not { } printed
            || printed.Contains('X') || printed.Contains('E')) return null;
        var colors = definition.ManaColors.Where(name => !IsSnow(name))
            .Select(name => Enum.TryParse<MagicColors>(name, ignoreCase: true, out var parsed) ? parsed : (MagicColors?)null)
            .Where(color => color.HasValue).Select(color => color!.Value).ToList();
        var cost = new MagicMana.ManaCost(definition.ManaValue, colors, definition.ManaColors.Count(IsSnow));
        return new ActivatedAbility(definition.Id + Suffix, "Turn face up", [new MagicManaCost(cost)], [],
            [new ManifestTurnFaceUpEffect()], $"Manifest: turn face up for {cost.Describe()}");
    }

    private static bool IsSnow(string name) =>
        name.Equals("S", StringComparison.OrdinalIgnoreCase) || name.Equals("Snow", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Turns the manifested source face up (no megamorph counter: that belongs to paying a morph cost).</summary>
internal sealed class ManifestTurnFaceUpEffect : EffectComponent
{
    public override string Id => "manifest-turn-face-up";
    public override string Describe() => "turn this manifested creature face up";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: true } card) return;
        card.IsFaceDown = false;
        context.Log($"{context.State.Cards.GetDefinition(card.Id).Name} is turned face up.");
    }
}

public sealed partial class MagicRules
{
    private ActionResult ValidateManifestTurnUp(MatchState state, ActivateAbilityAction action, CardInstance card)
    {
        if (!card.Tags.Contains(Manifests.PermanentTag))
            return ActionResult.Rejected("Only a manifested creature may be turned face up for its mana cost.");
        var def = state.Cards.GetDefinition(card.Id);
        if (ManifestTurnUp.AbilityOf(def) is not { } turnUp || turnUp.Id != action.AbilityId)
            return ActionResult.Rejected("This face-down permanent cannot be turned face up this way.");
        if (card.Controller != action.Player)
            return ActionResult.Rejected("Only its controller can turn a face-down permanent face up.");
        if (action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 })
            return ActionResult.Rejected("Turning a permanent face up has no targets or choices.");
        return ValidateActivationCostsAndTargets(state, action, card, def, turnUp);
    }
}
