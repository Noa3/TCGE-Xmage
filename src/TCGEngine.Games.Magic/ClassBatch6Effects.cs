// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Return it to the battlefield under its owner's control at the beginning of the next end step
/// and you skip your next draw step" (Ivory Gargoyle, Molten Firebird): the dying card is tagged
/// for the end-step return (Flicker.Return) and the controller's next draw is skipped.
/// </summary>
internal sealed class DelayedReturnSelfSkipDrawEffect : EffectComponent
{
    public override string Id => "delayed-return-skip-draw";

    public override string Describe() => "return this card to the battlefield under its owner's control at the beginning of the next end step and you skip your next draw step";

    public override void Resolve(EffectContext context)
    {
        var source = context.Resolution.Source;
        if (context.State.Cards.TryGet(source) is not { Zone.Kind: ZoneKind.Graveyard } card) return;
        var due = context.State.Phase is nameof(MagicPhase.End) or nameof(MagicPhase.Cleanup)
            ? checked(context.State.TurnNumber + 1) : context.State.TurnNumber;
        card.Tags.Add(Flicker.Return(due));
        DrawStepRules.SkipNextDraw(context.State, context.Controller);
        context.Log($"{MagicCardNames.Name(context, card)} returns at the beginning of the next end step; {context.Controller} skips their next draw step.");
    }
}

/// <summary>"Exile this creature" / "Exile ~" as an activated ability on its own source.</summary>
internal sealed class ExileSourceEffect : EffectComponent
{
    public override string Id => "exile-source";

    public override string Describe() => "exile this permanent";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source)
            context.Runtime.MoveCard(source.Id, ZoneId.Of(ZoneKind.Exile, source.Owner));
    }
}

/// <summary>
/// "Add X mana of any one color, where X is the number of charge counters on this permanent"
/// (The Eternity Elevator): the amount is counted on resolution, the color is announced.
/// </summary>
internal sealed class ScaledChosenColorManaEffect(IDynamicValue amount) : EffectComponent
{
    internal IDynamicValue Amount { get; } = amount;

    public override string Id => $"mana_any_color_scaled:{Amount.Describe()}";

    public override string Describe() => $"add X mana of any one color, where X is {Amount.Describe()}";

    public override void Resolve(EffectContext context)
    {
        var count = Amount.Amount(context.State, context.Resolution);
        if (count <= 0) return;
        var mode = context.ChosenModeOrEmpty(0);
        foreach (var color in AddAnyManaEffect.AllColours)
        {
            if (!mode.Equals(color.ToString(), StringComparison.OrdinalIgnoreCase)
                && !mode.Equals(color.Letter().ToString(), StringComparison.OrdinalIgnoreCase)) continue;
            MagicMana.AddProduced(context.State, context.Controller, context.Resolution.Source, color, count, context.Runtime);
            context.Log($"{context.Controller} adds {count} {{{color.Letter()}}} mana.");
            return;
        }
        // No announced colour (an automatic payment): the first colour is as good as any other.
        var first = AddAnyManaEffect.AllColours[0];
        MagicMana.AddProduced(context.State, context.Controller, context.Resolution.Source, first, count, context.Runtime);
    }
}
