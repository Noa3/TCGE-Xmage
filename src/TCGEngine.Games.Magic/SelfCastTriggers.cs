// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When you cast this spell / ~, &lt;body&gt;." (CR 603.2, 601.2i): a trigger of the spell itself, bound by
/// MagicRules.BindSelfCastTriggers once the spell has become cast; it resolves independently of the spell. Exact bodies from
/// ExactTriggerBody, single-target bodies from TargetedTriggerBody; bodies naming the spell ("it", "copy it") stay unread.
/// </summary>
internal static partial class SelfCastTriggers
{
    private static IEnumerable<string> Heads(string name) =>
        name.Contains(',') ? ["When you cast this spell, ", $"When you cast {name}, ", $"When you cast {name[..name.IndexOf(',')]}, "]
            : ["When you cast this spell, ", $"When you cast {name}, "];

    [GeneratedRegex(@"\b(?:it|its|it's|that spell|this spell)\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex NamesTheSpell();

    [GeneratedRegex(@"\Aany player may pay (?<what>\d+ life|half their life, rounded up)\. If a player does, counter (?<who>.+?)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex AnyPlayerPays();

    internal static TriggeredAbility? Read(XmageCard card, string line, string id)
    {
        var text = line.Trim();
        if (Heads(card.Name).FirstOrDefault(head => text.StartsWith(head, StringComparison.Ordinal)) is not { } head) return null;
        var body = text[head.Length..];
        // "any player may pay 5 life. If a player does, counter Dash Hopes." (DashHopes.cs): the
        // body names the spell itself, which the generic readers below refuse.
        if (AnyPlayerPays().Match(body) is { Success: true } anyPay
            && (anyPay.Groups["who"].Value == card.Name
                || (card.Name.Contains(',') && anyPay.Groups["who"].Value == card.Name[..card.Name.IndexOf(',')])))
        {
            var effect = anyPay.Groups["what"].Value.StartsWith("half", StringComparison.Ordinal)
                ? new AnyPlayerMayPayEffect(0, halfLife: true)
                : new AnyPlayerMayPayEffect(int.Parse(anyPay.Groups["what"].Value.Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture), halfLife: false);
            return new TriggeredAbility(id, head.TrimEnd(' ', ','), TriggerType.OnSpellCast, [], [], [effect], text,
                [new CastItselfCondition()], needsOnBattlefield: false, step: "");
        }
        var name = head.TrimEnd(' ', ',');
        if (NamesTheSpell().IsMatch(body))
        {
            // "put target permanent on top of its owner's library": the possessive names the target's owner, not the spell.
            if (System.Text.RegularExpressions.Regex.IsMatch(body, @"\b(?:that spell|this spell|it's)\b", RegexOptions.IgnoreCase)) return null;
            return TargetedTriggerBody.Read(body, card.Name, another: true) is { } referencedTarget
                && TargetedTriggerBody.Expand(new TriggeredAbility(id, name, TriggerType.OnSpellCast, [], [], [referencedTarget], text,
                    [new CastItselfCondition()], needsOnBattlefield: false, step: "")) is { } referencedAbility
                ? referencedAbility : null;
        }
        if (ExactTriggerBody.Read(body, card.Name) is { Count: > 0 } effects && !ExactTriggerBody.HasUnanswerableScry(effects))
            return new TriggeredAbility(id, name, TriggerType.OnSpellCast, [], [], effects, text, [new CastItselfCondition()],
                needsOnBattlefield: false, step: "");
        if (TargetedTriggerBody.Read(body, card.Name, another: true) is { } targeted)
            return TargetedTriggerBody.Expand(new TriggeredAbility(id, name, TriggerType.OnSpellCast, [], [], [targeted], text,
                [new CastItselfCondition()], needsOnBattlefield: false, step: ""));
        return null;
    }

    internal static bool IsSelfCast(ICardAbility ability) =>
        ability is TriggeredAbility { Trigger: TriggerType.OnSpellCast, Conditions: [CastItselfCondition] };

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        IsSelfCast(ability) && ability is { Costs.Count: 0, NeedsOnBattlefield: false, Step.Length: 0 }
        && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text)
        && (ability.Targets.Count > 0 ? TargetedTriggerBody.Supports(definition, ability)
            : Read(new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText }, ability.Text, ability.Id)
                is { Targets.Count: 0 } again
              && again.Effects.Count == ability.Effects.Count && again.Effects.Zip(ability.Effects).All(pair => pair.First.Id == pair.Second.Id));
}

/// <summary>"When you cast this spell": never collected from a zone walk; MagicRules binds it to the spell just cast.</summary>
internal sealed class CastItselfCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) => false;
    public string Describe() => "you cast this spell";
}

public sealed partial class MagicRules
{
    // CR 601.2i, 603.2: "When you cast this spell" triggers once the spell has become cast.
    private void BindSelfCastTriggers(MatchState state, CardInstanceId card, IEffectRuntime runtime)
    {
        if (state.Cards.TryGet(card) is not { Zone.Kind: ZoneKind.Stack, IsFaceDown: false }
            || state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == card) is not { } spell) return;
        var definition = state.Cards.GetDefinition(card);
        foreach (var ability in _pool.GetTriggeredAbilities(definition).Where(ability => SelfCastTriggers.Supports(definition, ability)))
        {
            var pending = _triggers.BindSelfCast(spell, ability);
            _waitingTriggers.Add(pending);
            runtime.Log($"{pending.Controller} has a waiting trigger: {ability.Name}");
        }
    }
}
