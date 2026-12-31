// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"You may return a non-Avatar creature card or a planeswalker card from your graveyard to your hand."
/// (Overlord of the Balemurk): an optional choice on resolution, not a target.</summary>
internal sealed class OptionalGraveyardReturnEffect(string kind = "") : ResolutionChoiceEffect
{
    internal string Kind { get; } = kind;
    public override string Id => Kind.Length == 0
        ? "may-return-to-hand:non-avatar-creature-or-planeswalker" : $"may-return-to-hand:{Kind.Replace(' ', '-')}";
    public override string Describe() => Kind switch
    {
        "creature" => "you may return a creature card from your graveyard to your hand",
        "creature or land" => "you may return a creature or land card from your graveyard to your hand",
        _ => "you may return a non-Avatar creature card or a planeswalker card from your graveyard to your hand",
    };
    internal override string Prompt(MatchState state, PlayerId controller) =>
        char.ToUpperInvariant(Describe()[0]) + Describe()[1..] + ".";

    internal override int MinSelections(int options) => 0;
    internal override int MaxSelections(int options) => Math.Min(1, options);

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
    [
        .. state.Zone(ZoneId.Of(ZoneKind.Graveyard, controller)).Order
            .Where(id => Matches(state.Cards.GetDefinition(id)))
            .Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id)),
    ];

    private bool Matches(CardDefinition definition) => Kind switch
    {
        "creature" => definition.HasType(MagicCardTypes.Creature),
        "creature or land" => definition.HasType(MagicCardTypes.Creature) || definition.HasType(MagicCardTypes.Land),
        _ => definition.HasType(MagicCardTypes.Creature) && !CountSubtypePermanents.HasSubtype(definition, "Avatar")
            || definition.HasType(MagicCardTypes.Planeswalker),
    };

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var option] || state.Cards.TryGet(CardOf(option)) is not { Zone.Kind: ZoneKind.Graveyard } card
            || !Matches(state.Cards.GetDefinition(card.Id)))
        {
            return;
        }
        runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Hand, card.Owner));
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller,
        IReadOnlyList<string> selected) =>
        selected is [var option] && state.Cards.TryGet(CardOf(option)) is { Zone.Kind: ZoneKind.Graveyard } card
        && Matches(state.Cards.GetDefinition(card.Id))
            ? [(card.Id, ZoneKind.Hand)] : [];
}
