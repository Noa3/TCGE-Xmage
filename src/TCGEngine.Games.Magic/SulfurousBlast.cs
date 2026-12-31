// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "If you cast this spell during your main phase, Sulfurous Blast deals 3 damage to each
/// creature and each player instead": the copy clause, put on the stack by the Magic rules
/// module dispatcher (like storm), carrying the larger amount.
/// </summary>
internal sealed class SulfurousCopyEffect : EffectComponent
{
    internal const string CastInMainPhaseTag = "magic.cast-in-main-phase";

    public override string Id => "sulfurous-copy";
    public override string Describe() =>
        "if cast during your main phase, copy this spell; the copy deals 3 damage to each creature and each player instead";

    public override void Resolve(EffectContext context) =>
        throw new InvalidOperationException("Sulfurous copies are put on the stack by the Magic rules module.");
}

public sealed partial class MagicRules
{
    private void CopySulfurousBlast(EffectContext context, StackEntry entry)
    {
        var state = context.State;
        if (state.Cards.TryGet(entry.SourceCard) is not { } card
            || !card.Tags.Contains(SulfurousCopyEffect.CastInMainPhaseTag))
        {
            context.Log("Sulfurous Blast was not cast during its controller's main phase; nothing is copied.");
            return;
        }
        var program = new ActivatedAbility(entry.Resolution.Ability.Id + ":copy", entry.Description, [], [],
            [new FixedDamageSweepInstruction(3, new VariableDamageSweepInstruction(VariableDamageCreatureFilter.All))],
            entry.Resolution.Ability.Text);
        PushSpellCopy(state, entry, context.Controller, context.Runtime, abilityOverride: program);
        context.Log($"{context.Controller} copies Sulfurous Blast; the copy deals 3 damage to each creature and each player instead.");
    }
}
