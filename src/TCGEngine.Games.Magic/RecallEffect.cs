// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Discard X cards, then return a card from your graveyard to your hand for each card
/// discarded this way. Exile Recall." at {X}{X}{U} (Recall): X is announced at cast (charged
/// twice per X by the printed-cost machinery); on resolution the discards are chosen, then
/// that many graveyard cards are returned, and the spell exiles itself instead of going to
/// the graveyard. One stateful choice effect in two phases (the Mobilize pattern), reset per
/// resolution in Resolve.
/// </summary>
internal static class RecallRecipe
{
    internal const string Text =
        "Discard X cards, then return a card from your graveyard to your hand for each card discarded this way. Exile Recall.";

    internal static bool Matches(CardDefinition definition) =>
        definition.Name == "Recall"
        && definition.PrintedManaCost == "{X}{X}{U}"
        && definition.OracleText.Split('$').Any(field => field.Trim() == Text);
}

internal sealed class RecallEffect : ResolutionChoiceEffect
{
    private int _phase;
    private int _x;
    private int _discarded;
    private CardInstanceId _source;

    public override string Id => "recall";
    public override string Describe() => "discard X cards, then return a card from your graveyard to your hand for each card discarded this way";
    internal override string Prompt(MatchState state, PlayerId controller) =>
        _phase == 0 ? "Discard X cards for Recall." : "Return cards from your graveyard to your hand for Recall.";
    internal override int MinSelections(int options) => Math.Min(_phase == 0 ? _x : _discarded, options);
    internal override int MaxSelections(int options) => Math.Min(_phase == 0 ? _x : _discarded, options);

    public override void Resolve(EffectContext context)
    {
        _phase = 0;
        _discarded = 0;
        _x = new AnnouncedXValue().Amount(context.State, context.Resolution);
        base.Resolve(context);
    }

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        _source = resolution.Source;
        return Options(state, chooser, resolution.Source);
    }

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        [.. state.Zone(ZoneId.Of(_phase == 0 ? ZoneKind.Hand : ZoneKind.Graveyard, controller)).Order
            .Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id))];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (_phase == 0)
        {
            _discarded = selected.Count;
            if (_discarded > 0)
            {
                runtime.DiscardCardsTogether(selected.Select(CardOf).ToArray());
                runtime.Log($"{controller} discards {_discarded} card(s) for Recall.");
            }
            _phase = 1;
            return;
        }
        foreach (var chosen in selected)
        {
            var card = CardOf(chosen);
            runtime.MoveCard(card, ZoneId.Of(ZoneKind.Hand, state.Cards.Get(card).Owner));
        }
        ExileSpell(state, runtime, _source);
        _phase = 2;
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        _phase == 1 ? [new EntryAttackChoiceFollowUp(this)] : [];

    internal override void NoOptions(EffectContext context) => ExileSpell(context.State, context.Runtime, context.Resolution.Source);

    private static void ExileSpell(MatchState state, IEffectRuntime runtime, CardInstanceId source)
    {
        if (state.Cards.TryGet(source) is { Zone.Kind: ZoneKind.Stack } spell)
            runtime.MoveCard(spell.Id, ZoneId.Of(ZoneKind.Exile, spell.Owner));
    }
}
