// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Runs several effects as one, in the order they were written.
/// </summary>
/// <remarks>
/// <para>
/// Some printed sentences ask for more than one thing in one breath: Cultivate's "put one onto the
/// battlefield tapped and the other into your hand" is two outcomes, and the second half of it only
/// means anything after the first half has happened. One effect carrying two destinations could not
/// express the order - the land has to arrive before the hand is filled, or the player choosing which
/// is which has nothing to choose between.
/// </para>
/// <para>
/// It is a sequence and not a set for one reason: the rules resolve each instruction of a sentence in
/// the order it is printed, and an effect that resolved them in parallel would let a second effect
/// see a board the first has not finished changing.
/// </para>
/// </remarks>
public sealed class SequentialEffects : EffectComponent
{
    public SequentialEffects(params EffectComponent[] effects)
    {
        Effects = effects;
    }

    public SequentialEffects(IReadOnlyList<IEffect> effects)
    {
        Effects = effects.OfType<EffectComponent>().ToArray();
    }

    /// <summary>
    /// The effects, in printed order.
    /// </summary>
    /// <remarks>
    /// Only <see cref="EffectComponent"/>s, because only those can resolve. <see cref="IEffect"/> is
    /// the description half of the model and carries no engine access on purpose - a component that
    /// describes an outcome without being able to cause it is a marker, not an effect, and pretending
    /// otherwise here would mean running a type check at resolve time and throwing.
    /// </remarks>
    public IReadOnlyList<EffectComponent> Effects { get; }

    public override string Id => "sequential:" + string.Join("+", Effects.Select(e => e.Id));

    public override string Describe() => string.Join(", then ", Effects.Select(e => e.Describe()));

    public override void Resolve(EffectContext ctx)
    {
        foreach (var effect in Effects)
            effect.Resolve(ctx);
    }
}
