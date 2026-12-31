// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Activated abilities that function from their owner's graveyard (CR 602.1, 113.6k): Unearth (CR 702.84) and
/// "{cost}: Return ~ from your graveyard to the battlefield [tapped] / to your hand." They carry
/// <see cref="FromGraveyardCondition"/> in their activation conditions, so they are never offered on the battlefield and are
/// validated and activated from the graveyard (MagicRules.ValidateGraveyardActivation).
/// </summary>
internal static partial class GraveyardActivations
{
    internal const string UnearthedTag = "magic.unearthed";

    [GeneratedRegex(@"\AUnearth (?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex UnearthLine();

    [GeneratedRegex(@"\AReturn (?<who>.+?) from your graveyard to (?<to>the battlefield tapped|the battlefield|your hand)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ReturnSentence();

    /// <summary>CR 107.3 / 107.4e: the only choices a hand or graveyard activation carries are the announced X of its cost and the way a hybrid cost is paid.</summary>
    internal static bool ModesFit(ICardAbility ability, IReadOnlyList<string>? modes)
    {
        if (modes is null) return false;
        var costs = (ability as ActivatedAbility)?.Costs ?? [];
        var x = costs.OfType<XManaCost>().Any();
        var hybrid = costs.OfType<HybridManaCost>().Any();
        return modes.Count == (x ? 1 : 0) + (hybrid ? 1 : 0)
            && modes.Count(mode => mode.StartsWith(XCostActivation.Prefix, StringComparison.Ordinal)) == (x ? 1 : 0)
            && modes.Count(HybridMana.IsChoice) == (hybrid ? 1 : 0);
    }

    internal static bool IsGraveyardAbility(ICardAbility ability) =>
        ability is ActivatedAbility { Activation: var conditions } && conditions.Any(condition => condition is FromGraveyardCondition);

    /// <summary>A cost a graveyard ability can pay: mana, life, or one selection of other cards (never the source itself).</summary>
    internal static bool IsPayableFromGraveyard(ICost cost) => cost is MagicManaCost or ResourceCost or LifeCost || SelectsCards(cost);

    /// <summary>A cost paid with cards the activating player selects (ActivateAbilityAction.ChosenCostCards).</summary>
    internal static bool SelectsCards(ICost cost) => cost is SelectedCardsCost or SacrificeCreatureActivationCost or SacrificeSubtypeActivationCost
        or SacrificeDesertActivationCost or SacrificeLandActivationCost or SacrificeArtifactActivationCost or DiscardCost { Count: 1 };

    // Commander ninjutsu functions from the hand too (CR 702.49d); its command zone half is MagicRules.CommanderNinjutsu.cs's.
    internal static bool IsHandAbility(ICardAbility ability) =>
        ability is ActivatedAbility { Activation: var conditions }
        && conditions.Any(condition => condition is FromHandCondition or FromHandOrCommandZoneCondition);

    /// <summary>"Unearth {cost}" as its graveyard activation, or null.</summary>
    internal static ActivatedAbility? ReadUnearth(XmageCard card, string line)
    {
        if (UnearthLine().Match(line.Trim()) is not { Success: true } match || !MagicCardTypes.IsPermanent(card.Types)) return null;
        return new ActivatedAbility($"{card.Id}:unearth", "Unearth", [new MagicManaCost(ParseCost(match.Groups["cost"].Value))], [],
            [new ReturnSourceFromGraveyardEffect(ReturnSourceFromGraveyardEffect.Unearth)], line.Trim(),
            activation: [FromGraveyardCondition.Instance, SorceryTimingCondition.Instance]);
    }

    /// <summary>The effect text of "{cost}: Return ~ from your graveyard to ...", as its graveyard effect, or null.</summary>
    internal static IEffect? ReadReturn(string effectText, string name)
    {
        if (ReturnSentence().Match(effectText.Trim()) is not { Success: true } match
            || match.Groups["who"].Value is not ("this card" or "this creature") && match.Groups["who"].Value != name) return null;
        return new ReturnSourceFromGraveyardEffect(match.Groups["to"].Value switch
        {
            "the battlefield tapped" => ReturnSourceFromGraveyardEffect.BattlefieldTapped,
            "the battlefield" => ReturnSourceFromGraveyardEffect.Battlefield,
            _ => ReturnSourceFromGraveyardEffect.Hand,
        });
    }

    private static MagicMana.ManaCost ParseCost(string cost)
    {
        var generic = 0;
        var colors = new List<MagicColors>();
        foreach (Match symbol in Regex.Matches(cost, @"\{(\d{1,2}|[WUBRG])\}"))
        {
            var text = symbol.Groups[1].Value;
            if (char.IsDigit(text[0])) generic += int.Parse(text, CultureInfo.InvariantCulture);
            else colors.Add(text[0] switch
            {
                'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black, 'R' => MagicColors.Red, _ => MagicColors.Green,
            });
        }
        return new MagicMana.ManaCost(generic, colors);
    }
}

/// <summary>The ability's source is in its owner's graveyard (the zone this ability functions from).</summary>
internal sealed class FromGraveyardCondition : ICondition
{
    internal static readonly FromGraveyardCondition Instance = new();

    public bool IsMet(EffectContext context) =>
        context.State.Cards.TryGet(context.Resolution.Source) is { } source && source.Zone == ZoneId.Of(ZoneKind.Graveyard, source.Owner);

    public string Describe() => "it is in your graveyard";
}

/// <summary>The ability's source is in its owner's hand (a hand ability such as Channel or Bloodrush, CR 602.1).</summary>
internal sealed class FromHandCondition : ICondition
{
    internal static readonly FromHandCondition Instance = new();

    public bool IsMet(EffectContext context) =>
        context.State.Cards.TryGet(context.Resolution.Source) is { } source && source.Zone == ZoneId.Of(ZoneKind.Hand, source.Owner);

    public string Describe() => "it is in your hand";
}

/// <summary>"Exile ~ from your graveyard" as an activation cost of a graveyard ability.</summary>
internal sealed record ExileSelfFromGraveyardCost : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => "exile this card from your graveyard";
}

/// <summary>Returns the ability's source card from its owner's graveyard to the battlefield or to their hand.</summary>
internal sealed class ReturnSourceFromGraveyardEffect(string mode) : EffectComponent
{
    internal const string Battlefield = "battlefield";
    internal const string BattlefieldTapped = "battlefield-tapped";
    internal const string Hand = "hand";
    internal const string LibraryTop = "library-top";
    internal const string Unearth = "unearth";

    internal string Mode { get; } = mode;
    public override string Id => "return-source-from-graveyard:" + Mode;
    public override string Describe() => Mode switch
    {
        Hand => "return this card from your graveyard to your hand",
        LibraryTop => "put this card from your graveyard on top of your library",
        Unearth => "return this card from your graveyard to the battlefield; it gains haste and is exiled at the next end step",
        _ => "return this card from your graveyard to the battlefield" + (Mode == BattlefieldTapped ? " tapped" : ""),
    };

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { } card || card.Zone != ZoneId.Of(ZoneKind.Graveyard, card.Owner)) return;
        if (Mode == Hand)
        {
            context.Runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Hand, card.Owner));
            return;
        }
        if (Mode == LibraryTop)
        {
            context.Runtime.MoveCardToLibraryTop(card.Id, card.Owner);
            return;
        }
        // A nonpermanent card never enters the battlefield (CR 400.4a); one that does comes back under its owner's control.
        if (!MagicCardTypes.IsPermanent(context.State.Cards.GetDefinition(card.Id).Types)) return;
        card.Controller = card.Owner;
        context.Runtime.MoveCard(card.Id, ZoneId.Battlefield);
        if (context.State.Cards.TryGet(card.Id) is not { Zone.Kind: ZoneKind.Battlefield } returned) return;
        if (Mode == BattlefieldTapped) returned.IsTapped = true;
        if (Mode != Unearth) return;
        // CR 702.84a: it gains haste; it is exiled at the next end step or instead of leaving the battlefield.
        returned.Tags.Add(GraveyardActivations.UnearthedTag);
        returned.TurnBound.Add(new TurnBoundEffect(GrantKeywordUntilEndOfTurnEffect.KindFor(MagicKeywords.Haste), MagicKeywords.Haste, null));
    }
}

public sealed partial class MagicRules
{
    private ActionResult ValidateGraveyardActivation(MatchState state, ActivateAbilityAction action, CardInstance card)
    {
        var def = state.Cards.GetDefinition(card.Id);
        var ability = _pool.GetActivatedAbilities(def).FirstOrDefault(candidate => candidate.Id == action.AbilityId);
        if (ability is null || !GraveyardActivations.IsGraveyardAbility(ability))
            return ActionResult.Rejected("That ability cannot be activated from a graveyard.");
        if (card.Owner != action.Player || card.Zone != ZoneId.Of(ZoneKind.Graveyard, action.Player))
            return ActionResult.Rejected("You can only activate this from your own graveyard.");
        if (!GraveyardActivations.ModesFit(ability, action.ChosenModes) || action.ChosenCostCards is null
            || action.ChosenCostCards.Count != 0 && !ability.Costs.Any(GraveyardActivations.SelectsCards))
            return ActionResult.Rejected("This graveyard ability has no modes or selected costs.");
        return ValidateActivationCostsAndTargets(state, action, card, def, ability);
    }

    // Abilities that function from the hand or the graveyard: one offer per legal target combination.
    private IEnumerable<LegalAction> OtherZoneAbilityOffers(MatchState state, PlayerId player, CardInstance card, ActivatedAbility ability)
    {
        var def = state.Cards.GetDefinition(card.Id);
        foreach (var target in EnumerateTargetCombinations(state, ability.Targets, Teams, card.Id))
        {
            var action = new ActivateAbilityAction { Player = player, Card = card.Id, AbilityId = ability.Id, Targets = target.Cards,
                StackTargets = target.Stack, PlayerTargets = target.Players };
            // A selected-card cost (ninjutsu's returned attacker): one offer per selection.
            IEnumerable<ActivateAbilityAction> choices = ability.Costs.OfType<SelectedCardsCost>().Any()
                || GraveyardActivations.IsGraveyardAbility(ability) && ability.Costs.Any(GraveyardActivations.SelectsCards)
                ? MagicActivationCardCosts.Choices(state, ability, action) : [action];
            foreach (var choice in choices.SelectMany(choice => XCostActivation.Expand(state, ability, choice)).SelectMany(choice => HybridManaCost.Expand(ability, choice)))
                if (Validate(state, choice).Accepted) yield return new LegalAction(choice, ability.Text, def.Name);
        }
    }

    private IEnumerable<LegalAction> GetGraveyardActivationActions(MatchState state, PlayerId player)
    {
        if (state.Player(player).HasLost) yield break;
        foreach (var card in state.Cards.InZone(ZoneId.Of(ZoneKind.Graveyard, player)).ToList())
        {
            var def = state.Cards.GetDefinition(card.Id);
            foreach (var ability in _pool.GetActivatedAbilities(def).Where(GraveyardActivations.IsGraveyardAbility))
                foreach (var offer in OtherZoneAbilityOffers(state, player, card, ability)) yield return offer;
        }
    }

    // CR 702.84a: "Exile it at the beginning of the next end step" for every unearthed permanent.
    private static void ExileUnearthed(MatchState state, IEffectRuntime runtime)
    {
        foreach (var card in state.Battlefields.Where(card => card.Tags.Contains(GraveyardActivations.UnearthedTag)).ToArray())
            runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Exile, card.Owner));
    }

    // CR 702.84a: an unearthed permanent that would leave the battlefield is exiled instead.
    private static ZoneId UnearthedDestination(MatchState state, CardInstanceId id, ZoneId from, ZoneId to)
    {
        if (from.Kind != ZoneKind.Battlefield || to.Kind == ZoneKind.Battlefield || state.Cards.TryGet(id) is not { } card
            || !card.Tags.Remove(GraveyardActivations.UnearthedTag)) return to;
        return ZoneId.Of(ZoneKind.Exile, card.Owner);
    }
}
