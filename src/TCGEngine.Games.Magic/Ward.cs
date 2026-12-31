// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Ward &lt;mana&gt; (CR 702.21): "Whenever this permanent becomes the target of a spell or ability an opponent controls,
/// counter it unless that player pays &lt;mana&gt;." Collected with the became-target check (MagicRules.TargetedTriggers); the
/// targeting object's controller and source are the event, and that player answers the payment question.
/// </summary>
internal static partial class Ward
{
    [GeneratedRegex(@"\AWard (?<cost>(?:\{[0-9WUBRG]\})+)(?:\s*(?:<i>)?\(Whenever this (?:creature|permanent) becomes the target of a spell or ability an opponent controls, counter it unless that player pays (?:\{[0-9WUBRG]\})+\.\)(?:</i>)?)?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    [GeneratedRegex(@"\AWard\s*(?:--|\u2014)\s*(?:Pay (?<life>\d+) life|(?<discard>Discard a card))\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex CostLine();

    [GeneratedRegex(@"\Award (?<cost>\{[0-9WUBRG]+\})\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex ManaWardPiece();

    /// <summary>
    /// Separates "ward {N}" pieces from a comma/and keyword list. Returns false when a
    /// malformed or repeated ward cost appears.
    /// </summary>
    internal static bool TrySplitKeywordList(string list, out string remaining, out string? cost)
    {
        remaining = list;
        cost = null;
        if (!list.Contains("ward", StringComparison.OrdinalIgnoreCase)) return true;
        var parts = Regex.Split(list, @",\s*|\s+and\s+", RegexOptions.CultureInvariant);
        var kept = new List<string>();
        var foundWard = false;
        foreach (var part in parts)
        {
            var piece = part.Trim();
            if (piece.Length == 0) continue;
            if (ManaWardPiece().Match(piece) is { Success: true } match)
            {
                if (foundWard) return false;
                foundWard = true;
                cost = match.Groups["cost"].Value ?? string.Empty;
                continue;
            }
            kept.Add(piece);
        }
        if (!foundWard) return true;
        remaining = string.Join(", ", kept);
        return true;
    }

    internal static bool Has(CardDefinition definition) =>
        definition.OracleText.Contains("Ward", StringComparison.OrdinalIgnoreCase)
        && definition.OracleText.Split('$').Any(line => PieceMatch(line.Trim()).IsSuccess);

    /// <summary>A ward piece of a keyword list ("Flying, ward {2}"), matched whole-line or as one comma piece.</summary>
    private static (bool IsSuccess, Match Match, string Text) PieceMatch(string line)
    {
        var whole = Line().Match(line);
        if (whole.Success) return (true, whole, line);
        var wholeCost = CostLine().Match(line);
        if (wholeCost.Success) return (true, wholeCost, line);
        foreach (var piece in line.TrimEnd('.').Split([", ", " and "], StringSplitOptions.RemoveEmptyEntries))
        {
            var canonical = piece.Length > 0 ? char.ToUpperInvariant(piece.Trim()[0]) + piece.Trim()[1..] : piece;
            var match = Line().Match(canonical);
            if (match.Success) return (true, match, canonical);
            var costMatch = CostLine().Match(canonical);
            if (costMatch.Success) return (true, costMatch, canonical);
        }
        return (false, Line().Match(string.Empty), line);
    }

    internal static TriggeredAbility? Read(XmageCard card, string line, int index)
    {
        var (success, match, text) = PieceMatch(line.Trim());
        if (!success) return null;
        IEffect? body = match.Groups["cost"].Success && Line().IsMatch(text)
            ? OptionalPaymentEffect.Ward(match.Groups["cost"].Value)
            : new WardCostEffect(match.Groups["life"].Success ? int.Parse(match.Groups["life"].Value, System.Globalization.CultureInfo.InvariantCulture) : 0,
                match.Groups["discard"].Success);
        return new TriggeredAbility($"{card.Id}:event{index}", "Ward", TriggerType.OnBecameTarget, [], [], [body], text,
            [new WardTargetCondition()], needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Name: "Ward", Trigger: TriggerType.OnBecameTarget, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true,
            Step.Length: 0, Conditions: [WardTargetCondition] }
        && definition.OracleText.Split('$').Any(line => PieceMatch(line.Trim()) is { IsSuccess: true, Text: var piece } && piece == ability.Text)
        && (ability.Effects is [OptionalPaymentEffect { Unless: true, EventPayer: true, Inner: [CounterWardedTargeterEffect] } payment]
                && Line().Match(ability.Text) is { Success: true } match && match.Groups["cost"].Value == payment.CostText
            || ability.Effects is [WardCostEffect ward] && CostLine().Match(ability.Text) is { Success: true } cost
                && ward.Discard == cost.Groups["discard"].Success
                && (ward.Discard || cost.Groups["life"].Value == ward.Life.ToString(System.Globalization.CultureInfo.InvariantCulture)));
}

/// <summary>
/// "Permanents you control with counters on them have ward {1}." (Innkeeper's Talent level 2): a
/// conditional ward grant read from the granting permanent's definition, held only at its Class band
/// and only while the receiving permanent has a counter on it. The ward trigger itself is the
/// ordinary Ward.Read program, yielded by GrantedAbilities.TriggersFor like an animated ward.
/// </summary>
internal static partial class WardGrant
{
    [GeneratedRegex(@"\APermanents you control with counters on them have ward (?<cost>\{[0-9WUBRG]+\})\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    /// <summary>The granted ward cost for this permanent right now, or null.</summary>
    internal static string? ActiveCost(MatchState state, CardInstance card)
    {
        if (card.Zone.Kind != ZoneKind.Battlefield || card.IsFaceDown || card.Counters.All(counter => counter.Amount <= 0)) return null;
        foreach (var source in state.Battlefields)
        {
            if (source.IsFaceDown || source.Controller != card.Controller) continue;
            var definition = state.Cards.GetDefinition(source.Id);
            foreach (var line in definition.OracleText.Split('$'))
            {
                if (Line().Match(line.Trim()) is { Success: true } match
                    && source.CounterTotal(LevelUp.Counter) >= ClassEnchantment.RequiredCounters(definition, line.Trim()))
                    return match.Groups["cost"].Value;
            }
        }
        return null;
    }

    /// <summary>Whether this ward-shaped trigger is the granted ward (judged against a synthetic definition holding just its text).</summary>
    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability.Name == "Ward" && ability.Text.StartsWith("Ward {", StringComparison.Ordinal)
        && Ward.Supports(new CardDefinition { Id = definition.Id, Name = definition.Name, OracleText = ability.Text }, ability);
}

/// <summary>Ward costs granted to a permanent by attached cards or static group grants.</summary>
internal static class WardGranted
{
    internal static IEnumerable<(string Cost, CardInstanceId Source)> Costs(MatchState state, CardInstance card)
    {
        if (card.Zone.Kind != ZoneKind.Battlefield || card.IsFaceDown) yield break;
        foreach (var entry in EquipmentAttachment.WardGrantsFor(state, card.Id)) yield return entry;
        foreach (var entry in GenericAura.WardGrantsFor(state, card)) yield return entry;
        foreach (var entry in StaticCreatureGrants.WardGrantsFor(state, card.Id)) yield return entry;
    }
}

/// <summary>The permanent became the target of a spell or ability an opponent controls (checked by the collector).</summary>
internal sealed class WardTargetCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> targeted) => targeted.Contains(context.Resolution.Source);
    public string Describe() => "this permanent became the target of a spell or ability an opponent controls";
}

/// <summary>Counters the spell or ability that targeted the ward permanent (the event's source and controller).</summary>
internal sealed class CounterWardedTargeterEffect : EffectComponent
{
    public override string Id => "ward:counter-targeter";
    public override string Describe() => "counter the spell or ability that targeted it";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.Resolution.EventController is not { } evt) return;
        var entry = ctx.State.Stack.LastOrDefault(item => !item.Countered && item.SourceCard == evt.Object && item.Controller == evt.Player
            && item.Resolution.Targets.Contains(ctx.Resolution.Source));
        if (entry is null) return;
        if (!SpellRestrictionRecipe.PreventsCounter(ctx.State, entry) && ctx.State.Counter(entry.Id))
            ctx.Log($"Ward counters '{entry.Description}'.");
    }
}

/// <summary>A trigger condition whose event names a player ("that player"); its waiting trigger carries EventController.</summary>
internal interface IEventPlayerCondition : ICondition;
