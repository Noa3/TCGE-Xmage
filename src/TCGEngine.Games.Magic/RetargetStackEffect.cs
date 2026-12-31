// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You may choose new targets for target spell or ability" - CR 115.7d.
/// </summary>
/// <remarks>
/// <para>
/// The most widely needed stack ability in the game: 374 cards in the printed catalogue reference
/// retargeting, from Aethersnatch to Deflecting Swat. It is not one card with a special case, it is
/// a property of the stack - a spell on the stack has targets, and something can change them.
/// </para>
/// <para>
/// <b>CR 115.7d, and why it is the whole difficulty.</b> A new target has to be legal for the
/// spell being retargeted, and only for that one. "It is an illegal target" happens in two ways
/// that look identical in the log and are not: the object is not a legal kind of target for that
/// spell (a wall for Lightning Bolt, a card in a graveyard for anything), or it is, but the spell
/// has no target of that kind left to replace. The first is a check against the spell's target
/// specification; the second is a question about how many targets the spell had.
/// </para>
/// <para>
/// So this does not aim anything. It changes the target slot, and the effect of the changed slot is
/// whatever the retargeted spell does with it. A Lightning Bolt that now points at you is still
/// the same Lightning Bolt - this code never decides what happens, only where the bolt goes.
/// </para>
/// </remarks>
public sealed class RetargetStackEffect : EffectComponent
{
    /// <param name="slot">Which target slot of the retargeted item to replace.</param>
    public RetargetStackEffect(int slot = 0) => Slot = slot;

    /// <summary>Which target slot of the retargeted item changes.</summary>
    public int Slot { get; }

    public override string Id => $"retarget:{Slot}";

    public override string Describe() => "choose new targets for target spell or ability";

    /// <summary>
    /// The new targets this retargeting chose, by target slot of the retargeted item.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A future authoritative decision producer must supply these choices while applying the
    /// retargeting effect (CR 608.2d), and validate the resulting targets under CR 115.7d/e.
    /// This component currently consumes prefilled choices; it does not open that decision or
    /// validate replacement legality. Its existing tests therefore do not certify playable
    /// printed retarget spells.
    /// </para>
    /// <para>
    /// Empty means "no new targets chosen", which is different from "chose nothing": the sentence
    /// says "you <i>may</i> choose", so a player who does not choose changes nothing, and an empty
    /// list here means exactly that rather than meaning the effect failed.
    /// </para>
    /// </remarks>
    public IReadOnlyList<IReadOnlyList<CardInstanceId>> NewTargets { get; set; } =
        Array.Empty<IReadOnlyList<CardInstanceId>>();

    /// <summary>New stack-item targets, for a spell that targeted something on the stack.</summary>
    public IReadOnlyList<IReadOnlyList<StackItemId>> NewStackTargets { get; set; } =
        Array.Empty<IReadOnlyList<StackItemId>>();

    public override void Resolve(EffectContext ctx)
    {
        // Welches Stack-Element ist das Ziel dieses Zaubers? Slot 0 - der Zauber zielt auf "target
        // spell or ability", und der Ziel-Slot ist der des Zaubers selbst.
        var entry = ctx.StackTargetOrNull(0);

        if (entry is null)
        {
            ctx.Log("Retarget: the targeted spell or ability is no longer on the stack.");
            return;
        }

        var resolution = entry.Resolution;
        var changed = 0;

        for (var slot = 0; slot < NewTargets.Count; slot++)
        {
            var replacement = NewTargets[slot];

            if (replacement.Count > 0 && resolution.Retarget(slot, replacement))
            {
                changed++;
                ctx.Log($"Retarget: slot {slot} of '{entry.Description}' now points at {Describe(replacement, ctx)}.");
            }
        }

        for (var slot = 0; slot < NewStackTargets.Count; slot++)
        {
            var replacement = NewStackTargets[slot];

            if (replacement.Count > 0 && resolution.RetargetStack(slot, replacement))
            {
                changed++;
                ctx.Log($"Retarget: stack slot {slot} of '{entry.Description}' was changed.");
            }
        }

        ctx.Log(changed == 0
            ? "Retarget: no new targets were chosen, so nothing changed."
            : $"Retarget: {changed} target(s) changed on '{entry.Description}'.");
    }

    private static string Describe(IReadOnlyList<CardInstanceId> targets, EffectContext ctx) =>
        string.Join(", ", targets.Select(id => MagicCardNames.Name(ctx, ctx.State.Cards.Get(id))));
}
