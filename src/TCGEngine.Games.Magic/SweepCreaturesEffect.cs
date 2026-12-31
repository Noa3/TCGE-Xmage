// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// How a board-wide effect takes creatures out of the game.
/// </summary>
/// <remarks>
/// <para>
/// Destruction moves a permanent to its owner's graveyard (CR 701.8) and is prohibited by
/// Indestructible. It does not deal damage, so damage prevention does not stop it. The runtime
/// applies a regeneration shield unless the destruction instruction prohibits regeneration.
/// Exile is a different zone movement, not destruction, and Indestructible does not prohibit it.
/// </para>
/// <para>
/// So this is an enum and not a boolean because the two produce different games, and a single card
/// can be either. Wrath of God destroys, Final Judgment exiles, and the difference shows up the
/// moment somebody casts Kinsbane's Double Life.
/// </para>
/// </remarks>
public enum BoardSweepMode
{
    /// <summary>CR 701.8: destruction, subject to the runtime's destruction permission.</summary>
    Destroy,

    /// <summary>Exile rather than destroy; no destruction-permission check is implied.</summary>
    Exile,
}

internal enum CreatureSweepRestriction
{
    Black,
    White,
    Nonwhite,
    Green,
    Nonartifact,
    Nonenchantment,
    Flying,
}

/// <summary>
/// "Destroy all creatures" and "Exile all creatures" - one rule, two ways of writing it.
/// </summary>
/// <remarks>
/// <para>
/// Twelve cards in the 82 test decks share this one sentence, and they are the largest single family
/// of unimplemented cards there: Wrath of God, Damnation, Path of Peril and their kin. That is why
/// this is one class and not a case per card. A card-specific branch in the rules module is a
/// branch nobody can enumerate, and the sentence is the whole of the printed rule.
/// </para>
/// <para>
/// <see cref="ManaValueAtMost"/> covers the shapes that narrow the sweep. "Destroy all creatures [with mana
/// value 2 or less]" is the same rule with a filter, and a filter is data, not a second rule.
/// </para>
/// </remarks>
public sealed class SweepCreaturesEffect : EffectComponent
{
    public SweepCreaturesEffect(BoardSweepMode mode, int? manaValueAtMost = null)
    {
        Mode = mode;
        ManaValueAtMost = manaValueAtMost;
    }

    public BoardSweepMode Mode { get; }

    /// <summary>Only creatures with a mana value up to and including this, or null for all.</summary>
    public int? ManaValueAtMost { get; }

    /// <summary>Only creatures with a mana value of at least this, or null for any.</summary>
    public int? ManaValueAtLeast { get; init; }

    /// <summary>The printed destruction instruction prohibits regeneration.</summary>
    public bool NoRegeneration { get; init; }

    /// <summary>Minimum current toughness, including modeled modifiers, or null for any.</summary>
    public int? ToughnessAtLeast { get; init; }

    /// <summary>Minimum current power, including modeled modifiers, or null for any.</summary>
    public int? PowerAtLeast { get; init; }

    internal CreatureSweepRestriction? Restriction { get; init; }

    public override string Id => Mode == BoardSweepMode.Exile
        ? $"exile_all_creatures:{ManaValueAtMost?.ToString() ?? "any"}{ManaValueAtLeastIdSuffix}{ToughnessIdSuffix}{PowerIdSuffix}{RestrictionIdSuffix}"
        : $"destroy_all_creatures:{ManaValueAtMost?.ToString() ?? "any"}{ManaValueAtLeastIdSuffix}{ToughnessIdSuffix}{PowerIdSuffix}{RestrictionIdSuffix}{(NoRegeneration ? ":no_regeneration" : "")}";

    private string ManaValueAtLeastIdSuffix => ManaValueAtLeast is { } minimum ? $":mana_value_at_least:{minimum}" : "";
    private string ToughnessIdSuffix => ToughnessAtLeast is { } limit ? $":toughness_at_least:{limit}" : "";
    private string PowerIdSuffix => PowerAtLeast is { } limit ? $":power_at_least:{limit}" : "";
    private string RestrictionIdSuffix => Restriction is { } restriction ? $":restriction:{restriction}" : "";

    private string CreatureDescription => Restriction switch
    {
        CreatureSweepRestriction.Flying => "creatures with flying",
        { } restriction => $"{restriction.ToString().ToLowerInvariant()} creatures",
        _ => "creatures",
    };

    private bool IncludesCreature(MatchState state, CardInstance card)
    {
        if (!MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)) return false;
        if (Restriction is null) return true;

        return Restriction switch
        {
            CreatureSweepRestriction.Black => MagicRules.HasCurrentColor(state, card.Id, "black"),
            CreatureSweepRestriction.White => MagicRules.HasCurrentColor(state, card.Id, "white"),
            CreatureSweepRestriction.Nonwhite => !MagicRules.HasCurrentColor(state, card.Id, "white"),
            CreatureSweepRestriction.Green => MagicRules.HasCurrentColor(state, card.Id, "green"),
            CreatureSweepRestriction.Nonartifact => !MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Artifact),
            CreatureSweepRestriction.Nonenchantment => !MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Enchantment),
            CreatureSweepRestriction.Flying => MagicRules.HasBlockingKeyword(state, card, MagicKeywords.Flying),
            _ => false,
        };
    }

    public override string Describe() => $"{(Mode == BoardSweepMode.Exile ? "exile" : "destroy")} all {CreatureDescription}"
        + (ManaValueAtMost is { } limit ? $" with mana value {limit} or less" : "")
        + (ManaValueAtLeast is { } minimum ? $"{(ManaValueAtMost is null ? " with" : " and")} mana value {minimum} or greater" : "")
        + (ToughnessAtLeast is { } toughness
            ? $"{(ManaValueAtMost is null && ManaValueAtLeast is null ? " with" : " and")} toughness {toughness} or greater" : "")
        + (PowerAtLeast is { } power
            ? $"{(ManaValueAtMost is null && ManaValueAtLeast is null && ToughnessAtLeast is null ? " with" : " and")} power {power} or greater" : "")
        + (Mode == BoardSweepMode.Destroy && NoRegeneration ? "; they can't be regenerated" : "");

    public override void Resolve(EffectContext ctx)
    {
        // Snapshot before touching anything: a sweep takes creatures off the battlefield, and
        // iterating the live list while doing that is a collection modification at best and a
        // skipped creature at worst.
        var creatures = Members(ctx.State);


        if (creatures.Count == 0)
        {
            ctx.Log("Nothing to sweep: the battlefield holds no matching creature.");
            return;
        }

        if (Mode == BoardSweepMode.Exile)
        {
            ctx.Runtime.ExileCardsTogether(creatures.Select(card => card.Id).ToArray());
            RecordRemoved(ctx, creatures.Count);
            ctx.Log($"{creatures.Count} creature(s) exiled.");
            return;
        }

        var removed = 0;
        foreach (var card in creatures)
        {
            ctx.Runtime.DestroyPermanent(card.Id, "board sweep", !NoRegeneration);

            // A refused destruction leaves the permanent in place; retired tokens have no registry entry.
            if (ctx.State.Cards.TryGet(card.Id) is not { Zone.Kind: ZoneKind.Battlefield })
            {
                removed++;
                // Starfall Invocation returns one card "put into a graveyard this way": tag the card
                // itself with this resolution so the follow-up choice finds exactly the swept dead.
                card.Tags.Add(FormattableString.Invariant($"{RemovedTagPrefix}{ctx.Resolution.Id.Value}"));
            }
        }

        RecordRemoved(ctx, removed);
        ctx.Log($"{removed} creature(s) destroyed.");
    }

    internal const string RemovedTagPrefix = "magic.swept-this-way:";

    // "Draw a card for each creature destroyed this way" (Decree of Pain): the count rides on the source card.
    private static void RecordRemoved(EffectContext ctx, int removed)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is { } source)
            source.Tags.Add(FormattableString.Invariant($"{RemovedTagPrefix}{ctx.Resolution.Id.Value}={removed}"));
    }

    /// <summary>
    /// The creatures this sweep takes, read once as it resolves; also read before it resolves by the command-zone question
    /// (MagicRules.CommanderMoveQuestions.cs).
    /// </summary>
    internal List<CardInstance> Members(MatchState state) => state.Battlefields
        // CR 708.2a: current modeled concealed creatures are not their hidden printed types.
        .Where(c => IncludesCreature(state, c))
        .Where(c => ManaValueAtMost is not { } limit
                    // CR 708.2a/202.3a: modeled concealed creatures have no mana cost.
                    || (c.IsFaceDown ? 0 : PrintedManaValue(state.Cards.GetDefinition(c.Id))) <= limit)
        .Where(c => ManaValueAtLeast is not { } minimum
                    || (c.IsFaceDown ? 0 : PrintedManaValue(state.Cards.GetDefinition(c.Id))) >= minimum)
        // CR 608.2h: read current characteristics once, before any recipient is removed.
        .Where(c => ToughnessAtLeast is not { } minimum || MagicRules.ToughnessOf(state, c) >= minimum)
        .Where(c => PowerAtLeast is not { } minimum || MagicRules.PowerOf(state, c) >= minimum)
        .ToList();

    private static long PrintedManaValue(CardDefinition definition) =>
        // CR 202.3: ManaValue stores only generic payment; colored symbols also contribute.
        definition.PrintedManaCost is { } printed
            ? XmageCardText.ManaValueOf(printed)
            : (long)definition.ManaValue + definition.ManaColors.Count;
}

/// <summary>"for each creature destroyed this way": the count the sweep in this resolution recorded on its source.</summary>
internal sealed record DestroyedThisWayValue : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution)
    {
        if (state.Cards.TryGet(resolution.Source) is not { } source) return 0;
        var prefix = FormattableString.Invariant($"{SweepCreaturesEffect.RemovedTagPrefix}{resolution.Id.Value}=");
        foreach (var tag in source.Tags)
            if (tag.StartsWith(prefix, StringComparison.Ordinal)
                && int.TryParse(tag[prefix.Length..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var removed))
                return removed;
        return 0;
    }

    public string Describe() => "each creature destroyed this way";
}

/// <summary>"Return a creature card put into a graveyard this way to the battlefield under
/// your control" (Starfall Invocation, gift-promised only): the controller chooses one of the
/// creature cards this resolution's sweep destroyed, still in a graveyard, and returns it.</summary>
internal sealed class ReturnOneSweptCreatureEffect : ResolutionChoiceEffect
{
    public override string Id => "return-one-swept-creature";
    public override string Describe() => "return a creature card put into a graveyard this way to the battlefield under your control";

    public override void Resolve(EffectContext context)
    {
        // The choice exists only when the gift was promised (the tag the payment stamped on the spell).
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { } source || !source.Tags.Contains(GiftCost.Tag)) return;
        base.Resolve(context);
    }

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Return a creature card put into a graveyard this way to the battlefield?";

    // The swept set is keyed by this resolution; the source-only overload cannot name it.
    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        var tag = FormattableString.Invariant($"{SweepCreaturesEffect.RemovedTagPrefix}{resolution.Id.Value}");
        return state.Cards.All()
            .Where(card => card.Zone.Kind == ZoneKind.Graveyard && card.Tags.Contains(tag)
                && state.Cards.GetDefinition(card.Id).HasType(MagicCardTypes.Creature))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption(card.Id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(card.Id).Name, card.Id))
            .ToArray();
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected.Count == 0) return;
        var card = state.Cards.Get(CardOf(selected[0]));
        card.Controller = controller;
        runtime.MoveCard(card.Id, ZoneId.Battlefield);
        runtime.Log($"{state.Cards.GetDefinition(card.Id).Name} returns to the battlefield.");
    }
}

/// <summary>"Choose a creature type. Destroy all creatures that aren't of the chosen type."
/// (Kindred Dominance): the controller names a creature type while the spell resolves, then
/// every creature not of that type is destroyed.</summary>
internal sealed class KindredDominanceEffect : ResolutionChoiceEffect
{
    public override string Id => "kindred-dominance";
    public override string Describe() => "choose a creature type, then destroy all creatures that aren't of the chosen type";

    internal override string Prompt(MatchState state, PlayerId controller) => "Choose a creature type.";

    // The type list needs no resolution state; the source-only overload serves it directly.
    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        CreatureTypes.All.Select(type => new DecisionOption(type, type)).ToArray();

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected.Count == 0) return;
        var chosen = selected[0];
        var victims = state.Battlefields.Where(card =>
            MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
            && !MagicRules.HasCurrentSubtype(state, card.Id, chosen)).ToArray();
        foreach (var victim in victims)
            runtime.DestroyPermanent(victim.Id, "Kindred Dominance");
        runtime.Log($"Destroy all creatures that aren't {chosen}: {victims.Length} permanent(s) destroyed.");
    }
}
