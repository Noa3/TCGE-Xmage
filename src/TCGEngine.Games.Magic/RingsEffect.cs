// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever you activate an ability, if it isn't a mana ability, you may pay {2}. If you do,
/// copy that ability. You may choose new targets for the copy." (Rings of Brighthearth):
/// collected in MagicRules.ActivateAbility for the activator's own Rings-shaped permanents,
/// with the activated resolution's id carried as the event amount; on resolution the {2}
/// payment question runs (OptionalPaymentEffect) and, if paid, the ability is copied onto
/// the stack with its targets kept (the permitted "may choose new targets" choice).
/// </summary>
internal static class RingsTriggers
{
    internal const string Text =
        "Whenever you activate an ability, if it isn't a mana ability, you may pay {2}. If you do, copy that ability. You may choose new targets for the copy.";

    internal static TriggeredAbility? Read(XmageCard card, string text, int index) =>
        text.Trim() == Text
            ? new TriggeredAbility($"{card.Id}:event{index}", "Whenever you activate an ability", TriggerType.OnAbilityActivated,
                [], [], [new OptionalPaymentEffect(new MagicMana.ManaCost(2, []), "{2}", [new CopyActivatedAbilityEffect()])],
                text.Trim(), [], needsOnBattlefield: true, step: "")
            : null;

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnAbilityActivated, Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0,
            NeedsOnBattlefield: true, Step.Length: 0,
            Effects: [OptionalPaymentEffect { CapAtEventAmount: false } payment] }
        && payment.CostText == "{2}" && payment.Cost.Value == 2 && payment.Cost.Colors.Count == 0
        && payment.Inner is [CopyActivatedAbilityEffect]
        && ability.Text == Text;
}

/// <summary>"copy that ability" (Rings of Brighthearth): the activated ability whose resolution
/// id the trigger carries as its event amount is copied as a new stack object (CR 707.10).</summary>
internal sealed class CopyActivatedAbilityEffect : EffectComponent, IEventAmountEffect
{
    public override string Id => "copy-activated-ability";
    public override string Describe() => "copy that ability";
    public override void Resolve(EffectContext context) =>
        throw new InvalidOperationException("Copied activated abilities are put on the stack by the Magic rules module.");
}

public sealed partial class MagicRules
{
    // "Whenever you activate an ability, if it isn't a mana ability, ..." (Rings of Brighthearth):
    // one trigger per Rings-shaped permanent its controller has, for each non-mana activation.
    private void CollectActivationCopyTriggers(MatchState state, IEffectRuntime runtime, StackEntry activated)
    {
        foreach (var card in state.Battlefields
                     .Where(card => card.Controller == activated.Controller && !card.IsFaceDown && HasPrintedAbilities(card))
                     .OrderBy(card => card.Id.Value).ToArray())
        {
            var definition = state.Cards.GetDefinition(card.Id);
            foreach (var ability in _pool.GetTriggeredAbilities(definition)
                         .Where(ability => RingsTriggers.Supports(definition, ability)))
            {
                var pending = new TriggerEngine.Pending
                {
                    Id = FormattableString.Invariant($"{ability.Trigger}:{card.Id}:{_triggers.NextSequence++}"),
                    Ability = ability, Source = card.Id, Controller = activated.Controller,
                    Reason = "you activated an ability", Targets = ability.Targets,
                };
                _waitingTriggers.Add(EventAmount.With(pending, activated.Resolution.Id.Value));
                runtime.Log($"{activated.Controller} has a waiting trigger: {ability.Name}");
            }
        }
    }

    private void CopyActivatedAbility(EffectContext context)
    {
        var state = context.State;
        var activatedId = EventAmount.Of(context.Resolution);
        if (state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.ActivatedAbility && !entry.Countered
                && entry.Resolution.Id.Value == activatedId) is not { } original)
        {
            context.Log("That ability is no longer on the stack; nothing is copied.");
            return;
        }
        var source = original.Resolution;
        var resolution = new AbilityResolution(new AbilityInstanceId(_nextAbilityId++), source.Ability, source.Source,
            context.Controller, source.Targets, source.ChosenModes, source.StackTargets, source.PlayerTargets);
        var copy = new StackEntry(new StackItemId(_nextStackId++), original.SourceCard, resolution.Id,
            "Copy of " + original.Description, context.Controller, resolution, StackItemKind.ActivatedAbility);
        state.PushStack(copy);
        context.Runtime.Emit(new StackItemPushedEvent(copy.Id, copy.Description));
        AwaitNewTargets(copy);
        context.Log($"{context.Controller} copies {original.Description}.");
    }
}
