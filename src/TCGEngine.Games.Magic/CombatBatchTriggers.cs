// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever one or more creatures [/ &lt;subtype&gt;s / other creatures / tokens] you control deal combat damage to a player
/// [/ an opponent], &lt;body&gt;.": one trigger per combat damage step for the controller whose matching creatures dealt combat
/// damage to a player (CR 603.2c, 510.2). MagicRules.StrikeCombat collects it once after the step's damage with every creature that
/// dealt combat damage to a player as the event's subjects. Bodies about "that player" / "those creatures" stay unread.
/// </summary>
internal static partial class CombatBatchTriggers
{
    [GeneratedRegex(@"\AWhenever one or more (?<what>[^,]+?) you control deal combat damage to (?<who>a player|an opponent|one or more players|one or more opponents|a player or battle|an opponent or battle), ", RegexOptions.CultureInvariant)]
    private static partial Regex Head();

    [GeneratedRegex(@"\b(?:that player|those players|those creatures|that creature|it|they|them|their)\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex NamesEventObjects();

    [GeneratedRegex(@"\b(?:those players|those creatures|that creature|they|them|their)\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex OtherEventObjects();

    /// <summary>The batch's body acts on "that player": it is collected once per damaged player.</summary>
    internal static bool PerPlayer(TriggeredAbility ability) => ability.Effects.Any(effect => effect is IEventPlayerEffect);

    /// <summary>"creatures" -> "creature", "Ninjas" -> "Ninja", "other creatures" -> "creature" (with Another).</summary>
    private static (string Subject, bool Another)? Singular(string what)
    {
        var another = what.StartsWith("other ", StringComparison.Ordinal);
        var plural = another ? what["other ".Length..] : what;
        string? singular = plural switch
        {
            "creatures" => "creature",
            "tokens" => "creature token",
            "creature tokens" => "creature token",
            "artifact creatures" => "artifact creature",
            _ when plural.Contains("creatures", StringComparison.Ordinal) => plural.Replace("creatures", "creature", StringComparison.Ordinal),
            _ when plural.EndsWith("ves", StringComparison.Ordinal) => plural[..^3] + "f",
            _ when plural.EndsWith('s') && !plural.Contains(' ') => plural[..^1],
            _ => null,
        };
        return singular is not null && PermanentSubject.ReadLookBack(singular) is not null ? (singular, another) : null;
    }

    internal static TriggeredAbility? Read(XmageCard card, string text, string id)
    {
        if (Head().Match(text) is not { Success: true } head || Singular(head.Groups["what"].Value) is not { } subject) return null;
        var body = text[head.Length..];
        var named = body.Replace(card.Name, "~", StringComparison.Ordinal);
        var condition = new CombatBatchCondition(subject.Subject, subject.Another);
        var name = head.Value.TrimEnd(' ', ',');
        if (NamesEventObjects().IsMatch(named))
        {
            // "that player" is the player those creatures dealt combat damage to: the batch then triggers once per damaged
            // player (CR 603.2c) and records that player (MagicRules.StrikeCombat). Only bodies whose every event reference is
            // that player read; "it" only inside the event player's impulse grant ("for as long as it remains exiled").
            if (OtherEventObjects().IsMatch(named) || ExactTriggerBody.Read(body, card.Name) is not { Count: > 0 } eventEffects
                || !eventEffects.Any(effect => effect is IEventPlayerEffect)
                || Regex.IsMatch(named, @"\b(?:it|It)\b") && !eventEffects.Any(effect => effect is EventPlayerImpulseEffect)
                || ExactTriggerBody.HasUnanswerableScry(eventEffects)) return null;
            return new TriggeredAbility(id, name, TriggerType.OnDealtDamageToPlayer, [], [], eventEffects, text, [condition], needsOnBattlefield: true, step: "");
        }
        if (ExactTriggerBody.Read(body, card.Name) is { Count: > 0 } effects && !ExactTriggerBody.HasUnanswerableScry(effects))
            return new TriggeredAbility(id, name, TriggerType.OnDealtDamageToPlayer, [], [], effects, text, [condition], needsOnBattlefield: true, step: "");
        if (TargetedTriggerBody.Read(body, card.Name, another: true) is { } targeted)
            return TargetedTriggerBody.Expand(new TriggeredAbility(id, name, TriggerType.OnDealtDamageToPlayer, [], [], [targeted], text, [condition],
                needsOnBattlefield: true, step: ""));
        return null;
    }

    // The read text is the printed field without its ability word ("The Nuka-Cola Challenge -- ") and without a trailing
    // reminder ("investigate. (Put a colorless Clue ...)"); both are not rules text (CR 207.2c, 207.2a).
    private static bool IsPrinted(string oracleText, string abilityText) =>
        TriggerOncePerTurn.IsPrinted(oracleText, abilityText)
        || oracleText.Split('$').Any(field => ExactActivationBody.WithoutReminder(AbilityWords.Strip(field.Trim())) == abilityText);

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnDealtDamageToPlayer, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [CombatBatchCondition carried] }
        && IsPrinted(definition.OracleText, ability.Text)
        && (ability.Targets.Count > 0 ? TargetedTriggerBody.Supports(definition, ability)
            : Read(new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText }, ability.Text, ability.Id)
                is { Targets.Count: 0, Conditions: [CombatBatchCondition expected] } again
              && expected.Subject == carried.Subject && expected.Another == carried.Another
              && again.Effects.Count == ability.Effects.Count && again.Effects.Zip(ability.Effects).All(pair => pair.First.Id == pair.Second.Id));
}

/// <summary>At least one of the step's player-damaging creatures is controlled by this trigger's controller and matches.</summary>
internal sealed class CombatBatchCondition(string subject, bool another) : IEventAwareCondition
{
    internal string Subject { get; } = subject;
    internal bool Another { get; } = another;
    public bool IsMet(EffectContext context) => false;
    public string Describe() => $"one or more {Subject}s you control dealt combat damage to a player";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> sources) =>
        PermanentSubject.ReadLookBack(Subject) is { } test
        && sources.Any(id => (!Another || id != context.Resolution.Source) && context.State.Cards.TryGet(id) is { } card
            && card.Controller == context.Controller && test(context.State, card, context.Controller));
}
