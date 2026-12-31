// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Reveal the top card of your library. You may play that card without paying its mana cost.
/// If you don't, exile it." (Djinn of Wishes): the revealed top card leaves the library either
/// way — played free this turn (the free impulse grant) or exiled unused.</summary>
internal sealed class DjinnWishEffect : ResolutionChoiceEffect
{
    public override string Id => "djinn-wish";
    public override string Describe() =>
        "reveal the top card of your library; you may play it without paying its mana cost; if you don't, exile it";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Reveal the top card of your library: play it without paying its mana cost, or exile it?";
    internal override bool LooksAtLibrary => true;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var top = state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order.FirstOrDefault();
        if (!top.IsValid) return [];
        return
        [
            new DecisionOption($"play:{top.Value}", $"Play {state.Cards.GetDefinition(top).Name} without paying its mana cost", top),
            new DecisionOption("decline", "Don't play it — exile it"),
        ];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        var top = state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order.FirstOrDefault();
        if (!top.IsValid) return;
        var name = state.Cards.GetDefinition(top).Name;
        var owner = state.Cards.Get(top).Owner;
        runtime.MoveCard(top, ZoneId.Of(ZoneKind.Exile, owner));
        runtime.Log($"{name} is revealed.");
        if (selected is [var option] && option.StartsWith("play:", StringComparison.Ordinal)
            && state.Cards.TryGet(top) is { Zone.Kind: ZoneKind.Exile } exiled)
        {
            ImpulsePermission.Grant(exiled, controller, lands: true, state.TurnNumber, free: true);
            runtime.Log($"{name} may be played without paying its mana cost this turn.");
        }
        else
        {
            runtime.Log($"{name} is exiled.");
        }
    }
}
