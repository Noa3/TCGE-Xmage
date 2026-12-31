// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Offspring {cost} (CR 702.175): "You may pay an additional {cost} as you cast this spell. If you do, when this creature enters,
/// create a 1/1 token copy of it." The payment is the kicker offer (Kicker reads the line, the permanent carries Kicker.Tag);
/// the entry trigger has the intervening condition that it was paid.
/// </summary>
internal static partial class Offspring
{
    [GeneratedRegex(@"\AOffspring (?:\{(?:\d{1,2}|[WUBRG])\})+(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static TriggeredAbility Ability(string cardId, string text) =>
        new($"{cardId}:offspring", "Offspring", TriggerType.OnEnterBattlefield, [], [], [new OffspringCopyEffect()], text, [new KickedCondition()]);

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Name: "Offspring", Trigger: TriggerType.OnEnterBattlefield, Effects: [OffspringCopyEffect], Targets.Count: 0, Conditions: [KickedCondition] }
        && definition.HasType(MagicCardTypes.Creature) && definition.Stats.Power >= 0 && definition.Stats.Toughness >= 0
        && definition.OracleText.Split('$').Any(field => field.Trim() == ability.Text && IsLine(field));
}

/// <summary>"create a 1/1 token copy of it": a token copy of the source whose base power and toughness are 1/1.</summary>
internal sealed class OffspringCopyEffect : EffectComponent
{
    public override string Id => "offspring-copy";
    public override string Describe() => "create a 1/1 token copy of this creature";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { } source || source.IsFaceDown) return;
        var definition = ctx.State.Cards.GetDefinition(source.Id);
        var token = ctx.Runtime.CreateToken(source.DefinitionId, ctx.Controller, ZoneId.Battlefield);
        if (token.Zone.Kind != ZoneKind.Battlefield) return;
        // "except it's 1/1" (CR 707.9b): the copy's printed power and toughness become 1/1; counters and other effects apply on top.
        var origin = "offspring:" + token.Id;
        if (definition.Stats.Power != 1) ctx.Runtime.AddCounterModifier(token.Id, new StatModifier("power", 1 - definition.Stats.Power, origin));
        if (definition.Stats.Toughness != 1) ctx.Runtime.AddCounterModifier(token.Id, new StatModifier("toughness", 1 - definition.Stats.Toughness, origin));
        ctx.Log($"Create a 1/1 token copy of {definition.Name}.");
    }
}

/// <summary>"Create a token that's a copy of that creature, except it's 1/1" (Coiling Rebirth):
/// the copy of the targeted creature just returned, refused when that creature is legendary.</summary>
internal sealed class CreateOneOneCopyOfTargetEffect : EffectComponent
{
    public override string Id => "create-one-one-copy-of-target";
    public override string Describe() => "create a token that's a copy of that creature, except it's 1/1";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } copied || copied.IsFaceDown) return;
        var definition = ctx.State.Cards.GetDefinition(copied.Id);
        if (definition.HasType("Legendary")) return;
        var token = ctx.Runtime.CreateToken(copied.DefinitionId, ctx.Controller, ZoneId.Battlefield);
        if (token.Zone.Kind != ZoneKind.Battlefield) return;
        var origin = "coiling-copy:" + token.Id;
        if (definition.Stats.Power != 1) ctx.Runtime.AddCounterModifier(token.Id, new StatModifier("power", 1 - definition.Stats.Power, origin));
        if (definition.Stats.Toughness != 1) ctx.Runtime.AddCounterModifier(token.Id, new StatModifier("toughness", 1 - definition.Stats.Toughness, origin));
        ctx.Log($"Create a 1/1 token copy of {definition.Name}.");
    }
}
