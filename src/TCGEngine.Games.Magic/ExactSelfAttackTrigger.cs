// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever &lt;this&gt; attacks, &lt;exact body&gt;." for any card. The shared reader typed such a sentence as an attack event
/// without a subject, which would have fired for every attacker its controller declared; this rewrites it to the ordinary
/// <see cref="TriggerType.OnAttacks"/> event with the printed subject as its one condition (CR 508.1m, 603.2), and the body to
/// the strict clause list of <see cref="ExactTriggerBody"/>. Anything the strict reader does not name stays unsupported.
/// </summary>
internal static class ExactSelfAttackTrigger
{
    private const string DethroneIf = "if it's attacking the player with the most life or tied for most life, ";
    private static string? BodyOf(string name, string text)
    {
        // A legendary creature's short name too ("Whenever Karvanista attacks" on "Karvanista, Loyal Lupari").
        // A token's quoted ability may call itself "this token" ("Whenever this token attacks, you gain 1 life.").
        string[] heads = name.Contains(',') ? [$"Whenever {name} attacks, ", $"Whenever {name[..name.IndexOf(',')]} attacks, ", "Whenever this creature attacks, ", "Whenever this permanent attacks, ", "Whenever this token attacks, "]
            : [$"Whenever {name} attacks, ", "Whenever this creature attacks, ", "Whenever this permanent attacks, ", "Whenever this token attacks, "];
        foreach (var head in heads)
            if (text.StartsWith(head, StringComparison.Ordinal)) return text[head.Length..];
        return null;
    }

    private static string? FirstAttackBodyOf(string name, string text)
    {
        string[] heads = name.Contains(',')
            ? [$"Whenever {name} attacks for the first time each turn, ", $"Whenever {name[..name.IndexOf(',')]} attacks for the first time each turn, ", "Whenever this creature attacks for the first time each turn, "]
            : [$"Whenever {name} attacks for the first time each turn, ", "Whenever this creature attacks for the first time each turn, "];
        foreach (var head in heads)
            if (text.StartsWith(head, StringComparison.Ordinal)) return text[head.Length..];
        return null;
    }

    /// <summary>"Whenever ~ attacks for the first time each turn, ...": self-attack trigger limited to once per turn.</summary>
    internal static TriggeredAbility? Read(XmageCard card, string text, string id)
    {
        if (FirstAttackBodyOf(card.Name, text) is { } body)
        {
            var conditions = new List<ICondition> { new BattleCryRecipe.SelfDeclaredAttackCondition() };
            var actualBody = body;
            if (body.StartsWith(DethroneIf, StringComparison.Ordinal))
            {
                conditions.Add(new DethroneCondition());
                actualBody = body[DethroneIf.Length..];
            }
            if (ExactTriggerBody.Read(actualBody, card.Name) is { Count: > 0 } effects
                && !ExactTriggerBody.HasUnanswerableScry(effects))
            {
                var ability = new TriggeredAbility(id, "Whenever attacks for the first time each turn", TriggerType.OnAttacks, [], [], effects, text.Trim(),
                    conditions, needsOnBattlefield: true, step: "");
                TriggerOncePerTurn.Mark(ability);
                return ability;
            }
        }
        return null;
    }

    /// <summary>"Whenever ~ attacks an opponent, ..." (Kaalia of the Vast): the same self-attack event, the body read exactly.</summary>
    internal static TriggeredAbility? ReadOpponentAttack(XmageCard card, string text, string id)
    {
        foreach (var head in new[] { $"Whenever {card.Name} attacks an opponent, ", "Whenever this creature attacks an opponent, " })
            if (text.StartsWith(head, StringComparison.Ordinal)
                && ExactTriggerBody.Read(text[head.Length..], card.Name) is { Count: > 0 } effects
                && !ExactTriggerBody.HasUnanswerableScry(effects))
                return new TriggeredAbility(id, head.TrimEnd(' ', ','), TriggerType.OnAttacks, [], [], effects, text,
                    [new BattleCryRecipe.SelfDeclaredAttackCondition()], needsOnBattlefield: true, step: "");
        return null;
    }

    private static string? OpponentBodyOf(string name, string text)
    {
        foreach (var head in new[] { $"Whenever {name} attacks an opponent, ", "Whenever this creature attacks an opponent, " })
            if (text.StartsWith(head, StringComparison.Ordinal)) return text[head.Length..];
        return null;
    }

    private static string? SaddledBodyOf(string name, string text)
    {
        foreach (var head in Saddle.SaddledHeads(name))
            if (text.StartsWith(head, StringComparison.Ordinal)) return text[head.Length..];
        return null;
    }

    internal static TriggeredAbility? Rewrite(string name, TriggeredAbility read)
    {
        if (read.Trigger is not (TriggerType.OnDeclaredAsAttacker or TriggerType.OnAttacks) || read.Conditions.Count != 0
            || read.Targets.Count != 0 || read.Costs.Count != 0 || read.Step.Length != 0) return null;
        // "Whenever ~ attacks while saddled, ...": gated on the saddled status at declaration.
        if (SaddledBodyOf(name, read.Text) is { } saddledBody && ExactTriggerBody.Read(saddledBody, name) is { Count: > 0 } saddledEffects)
            return new TriggeredAbility(read.Id, read.Name, TriggerType.OnAttacks, [], [], saddledEffects, read.Text,
                [new SaddledAttackerCondition()], needsOnBattlefield: true, step: "");
        if (FirstAttackBodyOf(name, read.Text) is { } firstBody)
        {
            var conditions = new List<ICondition> { new BattleCryRecipe.SelfDeclaredAttackCondition() };
            var actualBody = firstBody;
            if (firstBody.StartsWith(DethroneIf, StringComparison.Ordinal))
            {
                conditions.Add(new DethroneCondition());
                actualBody = firstBody[DethroneIf.Length..];
            }
            if (ExactTriggerBody.Read(actualBody, name) is { Count: > 0 } firstEffects)
            {
                var ability = new TriggeredAbility(read.Id, read.Name, TriggerType.OnAttacks, [], [], firstEffects, read.Text,
                    conditions, needsOnBattlefield: true, step: "");
                TriggerOncePerTurn.Mark(ability);
                return ability;
            }
        }
        if (BodyOf(name, read.Text) is not { } body || ExactTriggerBody.Read(body, name) is not { Count: > 0 } effects) return null;
        return new TriggeredAbility(read.Id, read.Name, TriggerType.OnAttacks, [], [], effects, read.Text,
            [new BattleCryRecipe.SelfDeclaredAttackCondition()], needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnAttacks, Targets.Count: 0, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0 }
        && ((ability.Conditions is [BattleCryRecipe.SelfDeclaredAttackCondition]
                && ((BodyOf(definition.Name, ability.Text) is { } body && ExactTriggerBody.Matches(body, definition.Name, ability.Effects))
                    || (OpponentBodyOf(definition.Name, ability.Text) is { } opponentBody && ExactTriggerBody.Matches(opponentBody, definition.Name, ability.Effects))
                    || (FirstAttackBodyOf(definition.Name, ability.Text) is { } firstBody && ExactTriggerBody.Matches(firstBody, definition.Name, ability.Effects))))
            || (ability.Conditions is [BattleCryRecipe.SelfDeclaredAttackCondition, DethroneCondition]
                && FirstAttackBodyOf(definition.Name, ability.Text) is { } dethroneFirstBody
                && dethroneFirstBody.StartsWith(DethroneIf, StringComparison.Ordinal)
                && ExactTriggerBody.Matches(dethroneFirstBody[DethroneIf.Length..], definition.Name, ability.Effects))
            || (ability.Conditions is [SaddledAttackerCondition]
                && SaddledBodyOf(definition.Name, ability.Text) is { } saddledBody && ExactTriggerBody.Matches(saddledBody, definition.Name, ability.Effects))
            // The attack half of a dual "enters or attacks" line (ExactTriggerFallback.ReadDual) keeps
            // no separate condition: the declaration itself is the event.
            || ability.Conditions.Count == 0 && BodyOf(definition.Name, ability.Text) is { } plainBody
                && ExactTriggerBody.Matches(plainBody, definition.Name, ability.Effects));
}
