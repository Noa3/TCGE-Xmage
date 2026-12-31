// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Each opponent can't cast instant and sorcery spells during that player's next
/// turn." (Azor, the Lawbringer): stamped on each other player's resources with the turn
/// number their next turn begins; ValidatePlayCard refuses their instants and sorceries
/// while the stamp holds (the Solfatara land-ban pattern). Team play is not distinguished
/// (every non-controller is stamped), a documented deviation.</summary>
internal sealed class AzorsLawEffect : EffectComponent
{
    internal const string ResourceKey = "magic.azors-law.next-turn";

    public override string Id => "cant-cast-instants-sorceries-next-turn";
    public override string Describe() =>
        "each opponent can't cast instant and sorcery spells during that player's next turn";

    public override void Resolve(EffectContext context)
    {
        var state = context.State;
        var order = state.TurnOrder.ToList();
        var active = order.IndexOf(state.ActivePlayer);
        foreach (var player in state.Players)
        {
            if (player.Id == context.Controller || player.HasLost) continue;
            var distance = order.IndexOf(player.Id) - active;
            if (distance <= 0) distance += order.Count;
            state.Player(player.Id).Resources.Set(ResourceKey, state.TurnNumber + distance);
        }
        context.Log("Each opponent can't cast instant or sorcery spells during their next turn.");
    }

    /// <summary>Whether the Azor stamp bars this player from instant and sorcery spells now.</summary>
    internal static bool Bars(MatchState state, PlayerId player) =>
        state.Player(player).Resources[ResourceKey] == state.TurnNumber;
}
