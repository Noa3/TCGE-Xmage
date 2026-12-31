// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Copy target triggered ability you control. You may choose new targets for the
/// copy." (Strionic Resonator): the targeted triggered ability is copied as a new stack
/// object with its targets kept (the permitted "may choose new targets" choice), controlled
/// by the Resonator's controller (CR 707.10).</summary>
internal sealed class CopyTriggeredAbilityEffect : EffectComponent
{
    public override string Id => "copy-triggered-ability";
    public override string Describe() => "copy target triggered ability you control";
    public override void Resolve(EffectContext context) =>
        throw new InvalidOperationException("Copied triggered abilities are put on the stack by the Magic rules module.");
}

public sealed partial class MagicRules
{
    private void CopyTriggeredAbility(EffectContext context)
    {
        var state = context.State;
        if (context.StackTargetOrNull(0) is not { Kind: StackItemKind.TriggeredAbility, Countered: false } target
            || target.Controller != context.Controller)
        {
            context.Log("That triggered ability is no longer on the stack; nothing is copied.");
            return;
        }
        var source = target.Resolution;
        var resolution = new AbilityResolution(new AbilityInstanceId(_nextAbilityId++), source.Ability, source.Source,
            context.Controller, source.Targets, source.ChosenModes, source.StackTargets, source.PlayerTargets)
        {
            EventController = source.EventController,
            TriggerObject = source.TriggerObject,
        };
        var copy = new StackEntry(new StackItemId(_nextStackId++), target.SourceCard, resolution.Id,
            "Copy of " + target.Description, context.Controller, resolution, StackItemKind.TriggeredAbility);
        state.PushStack(copy);
        context.Runtime.Emit(new StackItemPushedEvent(copy.Id, copy.Description));
        AwaitNewTargets(copy);
        context.Log($"{context.Controller} copies {target.Description}.");
    }
}
