// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Target creature can't be regenerated this turn." (Gravebind): stamps the shared
/// restriction mark DamageAndPreventRegenerationEffect reads before any regeneration shield.</summary>
internal sealed class CantRegenerateTargetEffect : EffectComponent
{
    public override string Id => "cant-regenerate-target";
    public override string Describe() => "target creature can't be regenerated this turn";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target
            || !MagicRules.HasCurrentType(context.State, target.Id, MagicCardTypes.Creature)) return;
        if (!DamageAndPreventRegenerationEffect.Applies(context.State, target))
            target.TurnBound.Add(new TurnBoundEffect(DamageAndPreventRegenerationEffect.RestrictionKind, null, context.State.TurnNumber));
    }
}

/// <summary>"Destroy target creature if it's white." (Soul Rend): the condition is checked as the
/// spell resolves (CR 608.2b - it is not a targeting restriction), and the destruction cannot be
/// regenerated ("A creature destroyed this way can't be regenerated").</summary>
internal sealed class DestroyIfColorEffect(string color) : EffectComponent
{
    internal string Color { get; } = color;

    public override string Id => $"destroy-if-{Color}";
    public override string Describe() => $"destroy target creature if it's {Color}";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target
            || !MagicRules.HasCurrentColor(context.State, target.Id, Color)) return;
        context.Runtime.DestroyPermanent(target.Id, "destroy target creature; it can't be regenerated", allowRegeneration: false);
    }
}

/// <summary>"If it's a Cyclops, destroy it." (Eye Gouge, after the pump): the creature subtype
/// is checked as the instruction resolves (CR 608.2b), and the destruction is an ordinary one.</summary>
internal sealed class DestroyIfSubtypeEffect(string subtype) : EffectComponent
{
    internal string Subtype { get; } = subtype;

    public override string Id => $"destroy-if-{Subtype.ToLowerInvariant()}";
    public override string Describe() => $"destroy target creature if it's a {Subtype}";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target
            || !MagicRules.HasCurrentType(context.State, target.Id, Subtype)) return;
        context.Runtime.DestroyPermanent(target.Id, "destroy target creature", allowRegeneration: true);
    }
}

/// <summary>"~ deals damage to target spell's controller equal to that spell's converted mana cost"
/// (Refuse): the amount is the targeted spell's mana value as it sits on the stack.</summary>
internal sealed class SpellControllerManaValueDamageEffect : EffectComponent
{
    public override string Id => "spell-controller-manavalue-damage";
    public override string Describe() => "deal damage to target spell's controller equal to that spell's converted mana cost";

    public override void Resolve(EffectContext context)
    {
        if (context.StackTargetOrNull(0) is not { Kind: StackItemKind.Spell, Countered: false } entry) return;
        var amount = MagicRules.CurrentSplitFace(context.State, entry.SourceCard) is { } face
            ? (int)MagicPermanentManaValue.OfPrinted(face.PrintedManaCost)
            : (int)MagicPermanentManaValue.OfDefinition(context.State.Cards.GetDefinition(entry.SourceCard));
        if (amount <= 0) return;
        var dealt = context.Runtime.DealDamageToPlayer(new PlayerDamage(
            context.Resolution.Source, context.Controller, entry.Controller, amount));
        if (dealt > 0) context.Log($"Deal {dealt} damage to {entry.Controller}.");
    }
}

/// <summary>"Counter target instant spell if it's blue." (Burnout): the colour and type are
/// checked as the spell resolves; a non-blue or non-instant target simply stays on the stack.</summary>
internal sealed class CounterIfColorEffect(string color, string typeName) : EffectComponent
{
    internal string Color { get; } = color;
    internal string TypeName { get; } = typeName;

    public override string Id => $"counter-if-{Color}-{TypeName}";
    public override string Describe() => $"counter target {TypeName.ToLowerInvariant()} spell if it's {Color}";

    public override void Resolve(EffectContext context)
    {
        var entry = context.StackTargetOrNull(0);
        if (entry is null || entry.Kind != StackItemKind.Spell) return;
        var definition = context.State.Cards.GetDefinition(entry.SourceCard);
        if (!definition.HasType(TypeName) || !MagicRules.HasCurrentColor(context.State, entry.SourceCard, Color)) return;
        new CounterTargetSpellEffect(0).Resolve(context);
    }
}
