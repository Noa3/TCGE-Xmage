// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Ninjutsu {cost} (CR 702.49a): "{cost}, Return an unblocked attacker you control to hand: Put this card onto the battlefield
/// from your hand tapped and attacking." A hand ability whose returned attacker is a selected-card cost; the ninja attacks the
/// player or planeswalker the returned creature was attacking (CR 702.49c, read as the cost is paid; it was never declared,
/// so no attack triggers).
/// </summary>
/// <remarks>
/// Commander ninjutsu {cost} (CR 702.49d) is the same ability that also functions while the card is in the command zone:
/// "[Cost], Reveal this card from your hand or from the command zone, Return an unblocked attacking creature you control to its
/// owner's hand: Put this card onto the battlefield tapped and attacking." Activating it is not casting the card, so no
/// commander tax is paid for it and it adds none (CR 903.8; Yuriko, the Tiger's Shadow rulings, 2020-11-10). The command zone
/// half is offered and validated by <c>MagicRules.CommanderNinjutsu.cs</c>; the hand half is an ordinary hand ability.
/// </remarks>
internal static partial class Ninjutsu
{
    [GeneratedRegex(@"\A(?:Commander )?[Nn]injuts[ui] (?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static string? CostText(string line) =>
        Line().Match(line.Trim()) is { Success: true, Value: var value } match && !value.StartsWith("Commander", StringComparison.Ordinal)
            ? match.Groups["cost"].Value : null;

    /// <summary>The cost of a "Commander ninjutsu {cost}" line (CR 702.49d), or null for any other line.</summary>
    internal static string? CommanderCostText(string line) =>
        Line().Match(line.Trim()) is { Success: true, Value: var value } match && value.StartsWith("Commander ", StringComparison.Ordinal)
            ? match.Groups["cost"].Value : null;

    internal static ActivatedAbility Ability(string cardId, IReadOnlyList<ICost> price, string text) =>
        new($"{cardId}:ninjutsu", "Ninjutsu", [.. price, new SelectedCardsCost(false, "unblocked attacker", 1) { Mode = SelectedCardsMode.Return }],
            [], [new NinjutsuEffect()], text, activation: [FromHandCondition.Instance]);

    /// <summary>Commander ninjutsu (CR 702.49d): the ninjutsu ability that functions from the hand and from the command zone.</summary>
    internal static ActivatedAbility CommanderAbility(string cardId, IReadOnlyList<ICost> price, string text) =>
        new($"{cardId}:commander-ninjutsu", "Commander ninjutsu",
            [.. price, new SelectedCardsCost(false, "unblocked attacker", 1) { Mode = SelectedCardsMode.Return }],
            [], [new NinjutsuEffect(commander: true)], text, activation: [FromHandOrCommandZoneCondition.Instance]);

    /// <summary>Whether this is a commander ninjutsu ability, the one ability of a card that functions from the command zone here.</summary>
    internal static bool IsCommanderNinjutsu(ICardAbility ability) =>
        ability is ActivatedAbility { Effects: [NinjutsuEffect { Commander: true }], Activation: var conditions }
        && conditions.Any(condition => condition is FromHandOrCommandZoneCondition);
}

/// <summary>
/// The ability's source is in its owner's hand or in its owner's command zone: the zones commander ninjutsu functions from
/// (CR 702.49d).
/// </summary>
internal sealed class FromHandOrCommandZoneCondition : ICondition
{
    internal static readonly FromHandOrCommandZoneCondition Instance = new();

    public bool IsMet(EffectContext context) =>
        context.State.Cards.TryGet(context.Resolution.Source) is { } source
        && (source.Zone == ZoneId.Of(ZoneKind.Hand, source.Owner) || source.Zone == ZoneId.Of(ZoneKind.CommandZone, source.Owner));

    public string Describe() => "it is in your hand or in the command zone";
}

internal sealed class NinjutsuEffect(bool commander = false) : EffectComponent
{
    /// <summary>The tag prefix that names the zone a commander ninjutsu ability was activated from (hand or command zone).</summary>
    internal const string ActivatedFromPrefix = "magic.commander-ninjutsu-from:";

    /// <summary>Commander ninjutsu (CR 702.49d): the card may also be put onto the battlefield from the command zone.</summary>
    internal bool Commander { get; } = commander;

    public override string Id => Commander ? "commander-ninjutsu" : "ninjutsu";
    public override string Describe() => Commander
        ? "put this card onto the battlefield from your hand or the command zone tapped and attacking"
        : "put this card onto the battlefield from your hand tapped and attacking";

    /// <summary>The key of one activation's recorded attack target (<see cref="MagicRules.RecordEntryAttackTarget"/>).</summary>
    internal static string Key(AbilityResolution resolution) =>
        string.Create(CultureInfo.InvariantCulture, $"ninjutsu:{resolution.Id.Value}");

    private static string ActivatedFromTag(AbilityResolution resolution, ZoneKind zone) =>
        string.Create(CultureInfo.InvariantCulture, $"{ActivatedFromPrefix}{resolution.Id.Value}:{(int)zone}");

    /// <summary>
    /// Records, as a commander ninjutsu ability is activated, which zone "this card" is in - its hand or its command zone. An
    /// object that changes zones becomes a new object (CR 400.7), so the ability puts the card onto the battlefield only from
    /// that zone.
    /// </summary>
    internal static void RecordActivatedFrom(CardInstance card, AbilityResolution resolution) =>
        card.Tags.Add(ActivatedFromTag(resolution, card.Zone.Kind));

    public override void Resolve(EffectContext context)
    {
        var id = context.Resolution.Source;
        if (context.State.Cards.TryGet(id) is not { } card) return;
        // CR 702.49c: the player or planeswalker the returned creature was attacking.
        var target = MagicRules.TakeEntryAttackTarget(context.State.PhaseContext as MagicCombatContext, card, Key(context.Resolution));
        if (Commander)
        {
            // CR 702.49d: from the hand or from the command zone - the zone it was in when the ability was activated.
            var prefix = string.Create(CultureInfo.InvariantCulture, $"{ActivatedFromPrefix}{context.Resolution.Id.Value}:");
            var recorded = card.Tags.FirstOrDefault(tag => tag.StartsWith(prefix, StringComparison.Ordinal));
            card.Tags.RemoveWhere(tag => tag.StartsWith(prefix, StringComparison.Ordinal));
            if (card.Owner != context.Controller || card.Zone.Kind is not (ZoneKind.Hand or ZoneKind.CommandZone)
                || card.Zone != ZoneId.Of(card.Zone.Kind, card.Owner)
                || recorded != ActivatedFromTag(context.Resolution, card.Zone.Kind)) return;
        }
        else if (card.Zone.Kind != ZoneKind.Hand || card.Owner != context.Controller) return;
        context.Runtime.MoveCard(id, ZoneId.Battlefield);
        if (context.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } ninja) return;
        ninja.Controller = context.Controller;
        context.Runtime.Tap(id);
        if (context.State.PhaseContext is MagicCombatContext combat && combat.AttackingPlayer == context.Controller && target is { } aimed
            && combat.Current is CombatStep.BeforeDamagePriority or CombatStep.AfterDamagePriority or CombatStep.BeforeBlockersPriority
                or CombatStep.EndOfCombatPriority
            && MagicRules.PutOntoBattlefieldAttacking(context.State, ninja, aimed, context.Runtime))
            context.Log($"{MagicCardNames.Name(context, ninja)} enters tapped and attacking.");
    }
}

public sealed partial class MagicRules
{
    /// <summary>
    /// Activation hook of <see cref="ActivateAbility"/>, before the costs are paid: what the unblocked attacker a ninjutsu
    /// ability returns is attacking is what the ninja will attack (CR 702.49c); a commander ninjutsu ability also records the
    /// zone its card is activated from (CR 702.49d, 400.7).
    /// </summary>
    private static void CaptureNinjutsuTarget(MatchState state, CardInstance card, ActivatedAbility ability, AbilityResolution resolution,
        IReadOnlyList<CardInstanceId> chosen)
    {
        if (ability.Effects is [NinjutsuEffect { Commander: true }])
            NinjutsuEffect.RecordActivatedFrom(card, resolution);
        if (ability.Effects is [NinjutsuEffect] && chosen is [var returned] && state.PhaseContext is MagicCombatContext combat)
            RecordEntryAttackTarget(combat, card, NinjutsuEffect.Key(resolution), AttackTargetOf(combat, returned));
    }
}
