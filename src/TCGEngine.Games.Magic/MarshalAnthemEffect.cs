// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Return up to X target creature cards from your graveyard to the battlefield, where X is
/// the number of times Marshal's Anthem was kicked." (Marshal's Anthem): the return count is
/// the kicked count stamped on the permanent at cast time, so the choice is taken at
/// resolution (the Balance pattern) rather than as targets at placement - the count is not
/// known to a fixed target spec. Choosing none (unkicked, or an empty graveyard) does nothing.
/// </summary>
internal sealed class ReturnKickedUpToEffect : ResolutionChoiceEffect
{
    public override string Id => "return-kicked-up-to";
    public override string Describe() => "return up to X target creature cards from your graveyard to the battlefield, where X is the number of times this was kicked";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Return up to X creature cards from your graveyard to the battlefield.";

    internal override int MinSelections(int options) => 0;

    internal override int MaxSelectionsFor(MatchState state, AbilityResolution resolution, int options) =>
        state.Cards.TryGet(resolution.Source) is { } source
            ? Math.Min(options, Multikicker.TimesOf(source))
            : 0;

    public override void Resolve(EffectContext context)
    {
        if (MaxSelectionsFor(context.State, context.Resolution, int.MaxValue) <= 0) return;
        base.Resolve(context);
    }

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        state.Zone(ZoneId.Of(ZoneKind.Graveyard, controller)).Order
            .Where(id => !state.Cards.Get(id).IsToken
                && state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature))
            .Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id))
            .ToArray();

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        foreach (var selection in selected)
        {
            var card = state.Cards.Get(CardOf(selection));
            if (card.Zone.Kind != ZoneKind.Graveyard) continue;
            card.Controller = controller;
            runtime.MoveCard(card.Id, ZoneId.Battlefield);
            runtime.Log($"{state.Cards.GetDefinition(card.Id).Name} returns to the battlefield.");
        }
    }
}
