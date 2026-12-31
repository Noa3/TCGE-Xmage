// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever a(n) [another] &lt;permanent subject&gt; [you control | an opponent controls] is put into a|your|an opponent's graveyard
/// from the battlefield, &lt;body&gt;." and "... leaves the battlefield, &lt;body&gt;.": collected as any permanent moves from the
/// battlefield to a graveyard (or anywhere, for "leaves")
/// (MagicRules.OnCardZoneChanged) - destruction, sacrifice and state-based actions alike (CR 700.4 for creatures). The moved card's
/// controller is its last controller on the battlefield (look-back, CR 603.10a). Untargeted bodies from ExactTriggerBody, single-target
/// bodies from TargetedTriggerBody; bodies naming the moved object ("it", "that card") are left unread.
/// </summary>
internal static partial class BattlefieldToGraveyardTriggers
{
    [GeneratedRegex(@"\AWhenever (?<another>another |an? )(?<kind>[^,]+?)(?: (?<ctl>you control|an opponent controls))? (?:is put into (?<yard>a|your|an opponent's) graveyard from the battlefield|(?<leaves>leaves the battlefield)), ", RegexOptions.CultureInvariant)]
    private static partial Regex Head();

    [GeneratedRegex(@"\b(?:it|its|it's|that card|that creature|that artifact|that permanent|that land|that player|that enchantment)\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex NamesEventObject();

    /// <summary>Tagged on a departing permanent that had counters on it (look-back, CR 603.10a).</summary>
    internal const string DepartedWithCounterTag = "magic.departed-with-counter";

    private const string HadCounterHead = "if it had a counter on it, ";

    internal static TriggeredAbility? Read(XmageCard card, string text, string id)
    {
        if (Head().Match(text) is not { Success: true } head || PermanentSubject.Read(head.Groups["kind"].Value) is null) return null;
        var body = text[head.Length..];
        // "Whenever a creature you control leaves the battlefield, if it had a counter on it, ...":
        // the intervening "if" looks back at the departed permanent's last known counters.
        var hadCounter = body.StartsWith(HadCounterHead, StringComparison.Ordinal);
        if (hadCounter) body = body[HadCounterHead.Length..];
        if (NamesEventObject().IsMatch(body)) return null;
        var condition = new PutIntoGraveyardCondition(head.Groups["kind"].Value, head.Groups["another"].Value == "another ",
            head.Groups["ctl"].Success ? head.Groups["ctl"].Value : "", head.Groups["leaves"].Success ? "" : head.Groups["yard"].Value)
        {
            AnyZone = head.Groups["leaves"].Success,
        };
        var name = head.Value.TrimEnd(' ', ',');
        ICondition[] conditions = hadCounter ? [condition, new DepartedHadCounterCondition()] : [condition];
        if (ExactTriggerBody.Read(body, card.Name) is { Count: > 0 } effects && !ExactTriggerBody.HasUnanswerableScry(effects))
            return new TriggeredAbility(id, name, TriggerType.OnPutIntoGraveyardFromBattlefield, [], [], effects, text, conditions,
                needsOnBattlefield: true, step: "");
        if (TargetedTriggerBody.Read(body, card.Name, another: true) is { } targeted)
            return TargetedTriggerBody.Expand(new TriggeredAbility(id, name, TriggerType.OnPutIntoGraveyardFromBattlefield, [], [], [targeted],
                text, conditions, needsOnBattlefield: true, step: ""));
        return null;
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        // The collector's predicate sees the unstripped ability (a Class band condition may lead);
        // band stripping for placement happens in ClassEnchantment.SupportsBandTrigger.
        var conds = ability.Conditions.Count > 0 && ability.Conditions[0] is LevelBandCondition
            ? ability.Conditions.Skip(1).ToArray() : ability.Conditions;
        var carried = conds.OfType<PutIntoGraveyardCondition>().FirstOrDefault();
        if (carried is null || conds.Count is < 1 or > 2
            || ability is not { Trigger: TriggerType.OnPutIntoGraveyardFromBattlefield, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0 }
            || !TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text)) return false;
        if (ability.Targets.Count > 0) return TargetedTriggerBody.Supports(definition, ability);
        if (Read(new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText }, ability.Text, ability.Id)
            is not { Targets.Count: 0 } again) return false;
        var expected = again.Conditions.OfType<PutIntoGraveyardCondition>().FirstOrDefault();
        return expected is not null && expected.Kind == carried.Kind && expected.Another == carried.Another
            && expected.ControlledBy == carried.ControlledBy && expected.Yard == carried.Yard && expected.AnyZone == carried.AnyZone
            && again.Conditions.Count == conds.Count
            && again.Effects.Count == ability.Effects.Count && again.Effects.Zip(ability.Effects).All(pair => pair.First.Id == pair.Second.Id);
    }
}

/// <summary>"... if it had a counter on it": the departed permanent's last known counters (tagged as it leaves).</summary>
internal sealed class DepartedHadCounterCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context)
    {
        var departed = context.Resolution.TriggerObject?.Card ?? context.Resolution.EventController?.Object;
        return departed is { } id && id.IsValid && context.State.Cards.TryGet(id) is { } card
            && card.Tags.Contains(BattlefieldToGraveyardTriggers.DepartedWithCounterTag);
    }

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) =>
        subjects is [var moved] && context.State.Cards.TryGet(moved) is { } card
        && card.Tags.Contains(BattlefieldToGraveyardTriggers.DepartedWithCounterTag);

    public string Describe() => "it had a counter on it";
}

/// <summary>The moved permanent matches the subject, its last controller and the graveyard's owner as printed.</summary>
internal sealed class PutIntoGraveyardCondition(string kind, bool another, string controlledBy, string yard) : IEventAwareCondition,
    IEventPlayerCondition
{
    internal string Kind { get; } = kind;
    internal bool Another { get; } = another;
    internal string ControlledBy { get; } = controlledBy;
    internal string Yard { get; } = yard;
    /// <summary>"leaves the battlefield": any destination, not only a graveyard (CR 603.6c).</summary>
    internal bool AnyZone { get; init; }
    public bool IsMet(EffectContext context) => false;
    public string Describe() => $"a {Kind} was put into a graveyard from the battlefield";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) => subjects is [var moved]
        && context.State.Cards.TryGet(moved) is { } card
        && (AnyZone ? card.Zone.Kind != ZoneKind.Battlefield : card.Zone.Kind == ZoneKind.Graveyard)
        && (!Another || moved != context.Resolution.Source)
        && ControlledBy switch
        {
            "you control" => card.Controller == context.Controller,
            "an opponent controls" => card.Controller != context.Controller,
            _ => true,
        }
        && Yard switch
        {
            "your" => card.Owner == context.Controller,
            "an opponent's" => card.Owner != context.Controller,
            _ => true,
        }
        && PermanentSubject.ReadLookBack(Kind) is { } test && test(context.State, card, context.Controller);
}
