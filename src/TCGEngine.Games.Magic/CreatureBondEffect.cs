// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When enchanted creature dies, Creature Bond deals damage equal to that
/// creature's toughness to the creature's controller." (Creature Bond): the
/// dying host is the trigger's event object; its toughness is read from the
/// card as it lies in the graveyard (counters are gone by then — the printed
/// toughness is what remains readable).
/// </summary>
internal sealed partial class CreatureBondDamageEffect : EffectComponent, IEventPlayerEffect
{
    public override string Id => "creature-bond:host-toughness-damage";
    public override string Describe() => "deals damage equal to that creature's toughness to its controller";

    internal static bool MatchesBody(string body, string name) =>
        BondBody().Match(body.Trim()) is { Success: true } match && match.Groups["who"].Value == name;

    [GeneratedRegex(@"\A(?<who>.+?) deals damage equal to that creature's toughness to the creature's controller\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex BondBody();

    public override void Resolve(EffectContext context)
    {
        if (context.Resolution.EventController is not { Object: var id }
            || context.State.Cards.TryGet(id) is not { } host) return;
        var toughness = Math.Max(0, MagicRules.ToughnessOf(context.State, host));
        if (toughness <= 0) return;
        var victim = host.Controller;
        if (!victim.IsValid || !context.State.TryGetPlayer(victim, out var record) || record.HasLost) return;
        context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source, context.Controller, victim, toughness));
        context.Log(FormattableString.Invariant($"Creature Bond deals {toughness} damage to {victim}."));
    }
}
