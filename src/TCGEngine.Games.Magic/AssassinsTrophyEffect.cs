// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Destroy target permanent an opponent controls. Its controller may search
/// their library for a basic land card, put it onto the battlefield, then
/// shuffle." (Assassin's Trophy): the search choice belongs to the destroyed
/// permanent's controller; the follow-up puts the land onto the battlefield
/// and shuffles their library.
/// </summary>
internal sealed class TrophySearchChoiceEffect(bool withBasicLandType = false) : ResolutionChoiceEffect
{
    /// <summary>
    /// "a land card with a basic land type" (Boseiju, Who Endures) instead of "a basic land card": any land card whose printed
    /// subtypes include Plains, Island, Swamp, Mountain or Forest (CR 205.3i; a card in a library has its printed characteristics).
    /// </summary>
    internal bool WithBasicLandType { get; } = withBasicLandType;

    public override string Id => WithBasicLandType ? "boseiju:search-land-with-basic-type" : "assassins-trophy:search-basic-land";
    public override string Describe() => WithBasicLandType
        ? "that player may search their library for a land card with a basic land type, put it onto the battlefield, then shuffle"
        : "its controller may search their library for a basic land card, put it onto the battlefield, then shuffle";

    private bool Admits(CardDefinition definition) => WithBasicLandType
        ? definition.HasType(MagicCardTypes.Land) && MagicBasicLands.All.Any(subtype => definition.Types.Contains(subtype, StringComparer.OrdinalIgnoreCase))
        : MagicBasicLands.Is(definition);

    /// <summary>The destroyed permanent's last controller chooses (read from the first target).</summary>
    internal override PlayerId? ChooserOf(MatchState state, AbilityResolution resolution) =>
        resolution.Targets.FirstOrDefault() is { } first
        && state.Cards.TryGet(first) is { } victim ? victim.Controller : resolution.Controller;

    internal override string Prompt(MatchState state, PlayerId controller) => WithBasicLandType
        ? "Search your library for a land card with a basic land type." : "Search your library for a basic land card.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var options = state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order
            .Where(id => Admits(state.Cards.GetDefinition(id)))
            .Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(id).Name, id)).ToList();
        options.Add(new DecisionOption(DecisionOptions.Decline, "Decline"));
        return options.ToArray();
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected.Count == 0 || selected[0] == DecisionOptions.Decline ? [] : [new TrophyPutLandEffect(selected[0])];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }
}

/// <summary>Puts the searched-for land onto the battlefield and shuffles (the search choice's follow-up).</summary>
internal sealed class TrophyPutLandEffect(string selected) : EffectComponent
{
    internal string Selected { get; } = selected;

    public override string Id => $"assassins-trophy:put-land:{Selected}";
    public override string Describe() => "put that land onto the battlefield; shuffle";

    public override void Resolve(EffectContext context)
    {
        if (!long.TryParse(Selected, NumberStyles.None, CultureInfo.InvariantCulture, out var value)) return;
        var land = new CardInstanceId(value);
        if (context.State.Cards.TryGet(land) is not { } card
            || card.Zone != ZoneId.Of(ZoneKind.Library, card.Owner)) return;
        var library = ZoneId.Of(ZoneKind.Library, card.Owner);
        context.Runtime.MoveCard(land, ZoneId.Battlefield);
        context.Runtime.Shuffle(library);
        context.Log(FormattableString.Invariant($"{context.State.Cards.GetDefinition(land).Name} is put onto the battlefield; {card.Owner} shuffles their library."));
    }
}
