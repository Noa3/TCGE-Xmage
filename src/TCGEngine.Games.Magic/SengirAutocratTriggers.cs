// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When Sengir Autocrat leaves the battlefield, exile all Serf tokens."
/// (Sengir Autocrat): a self-departure trigger exiling every Serf token on
/// the battlefield (whoever controls them).
/// </summary>
internal static class SengirAutocratTriggers
{
    internal static string TextFor(string name) =>
        $"When {name} leaves the battlefield, exile all Serf tokens.";

    internal static TriggeredAbility? Read(XmageCard card, string text, int index) =>
        text.Trim() == TextFor(card.Name)
            ? new TriggeredAbility($"{card.Id}:event{index}", $"{card.Name} leaves", TriggerType.OnLeavesBattlefield,
                [], [], [new ExileAllSerfTokensEffect()], text.Trim(), [SelfDeparture.Condition], needsOnBattlefield: false, step: "")
            : null;
}

/// <summary>Exiles every Serf token on the battlefield.</summary>
internal sealed class ExileAllSerfTokensEffect : EffectComponent
{
    public override string Id => "sengir-autocrat:exile-all-serf-tokens";
    public override string Describe() => "exile all Serf tokens";

    public override void Resolve(EffectContext context)
    {
        var serfs = context.State.Battlefields
            .Where(card => card.IsToken
                && context.State.Cards.GetDefinition(card.Id).Name.Contains("Serf", StringComparison.Ordinal))
            .Select(card => (card.Id, card.Owner)).ToArray();
        foreach (var (serf, owner) in serfs)
            context.Runtime.MoveCard(serf, ZoneId.Of(ZoneKind.Exile, owner));
        context.Log(FormattableString.Invariant($"{serfs.Length} Serf token(s) exiled."));
    }
}
