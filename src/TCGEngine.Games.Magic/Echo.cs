// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Echo &lt;mana&gt; (CR 702.30): "At the beginning of your upkeep, if this came under your control since the beginning of
/// your last upkeep, sacrifice it unless you pay its echo cost." The permanent remembers the controller who has dealt with
/// its echo (a TurnBound fact, removed when it leaves the battlefield); a new controller owes echo again.
/// </summary>
internal static partial class Echo
{
    internal const string Marker = "magic.echo-settled";

    [GeneratedRegex(@"\AEcho (?<cost>(?:\{[0-9WUBRG]\})+)(?:\s*(?:<i>)?\(At the beginning of your upkeep, if this came under your control since the beginning of your last upkeep, sacrifice it unless you pay its echo cost\.\)(?:</i>)?)?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static TriggeredAbility? Read(XmageCard card, string line, int index) =>
        Line().Match(line.Trim()) is { Success: true } match
        && OptionalPaymentEffect.ReadSacrificeUnless($"sacrifice it unless you pay {match.Groups["cost"].Value}", who => who == "it") is { } payment
            ? new TriggeredAbility($"{card.Id}:event{index}", "Echo", TriggerType.OnTurnStart, [], [], [payment], line.Trim(),
                [new EchoDueCondition()], needsOnBattlefield: true, step: nameof(MagicPhase.Upkeep))
            : null;

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Name: "Echo", Trigger: TriggerType.OnTurnStart, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true,
            Conditions: [EchoDueCondition], Effects: [OptionalPaymentEffect { Unless: true, Inner: [SacrificeSourceEffect] } payment] }
        && ability.Step == nameof(MagicPhase.Upkeep)
        && Line().Match(ability.Text) is { Success: true } match && match.Groups["cost"].Value == payment.CostText
        && definition.OracleText.Split('$').Any(line => line.Trim() == ability.Text);

    internal static bool IsEcho(ICardAbility ability) => ability is TriggeredAbility { Name: "Echo", Conditions: [EchoDueCondition] };

    internal static void Settle(MatchState state, CardInstanceId permanent)
    {
        if (state.Cards.TryGet(permanent) is not { Zone.Kind: ZoneKind.Battlefield } card) return;
        card.TurnBound.RemoveAll(effect => effect.Kind == Marker);
        card.TurnBound.Add(new TurnBoundEffect(Marker, card.Controller.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), null));
    }
}

/// <summary>Echo is owed: its controller's upkeep, and that controller has not yet dealt with this permanent's echo.</summary>
internal sealed class EchoDueCondition : ICondition
{
    public string Describe() => "this came under your control since the beginning of your last upkeep";

    public bool IsMet(EffectContext context) =>
        context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } card
        && context.State.IsActivePlayer(card.Controller)
        && !card.TurnBound.Any(effect => effect.Kind == Echo.Marker
            && effect.Keyword == card.Controller.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
}

/// <summary>
/// Cumulative upkeep &lt;mana&gt; (CR 702.24): "At the beginning of your upkeep, put an age counter on this permanent, then
/// sacrifice it unless you pay its upkeep cost for each age counter on it."
/// </summary>
internal static partial class CumulativeUpkeep
{
    [GeneratedRegex(@"\ACumulative upkeep (?<cost>(?:\{[0-9WUBRG]\})+)(?:\s*(?:<i>)?\(At the beginning of your upkeep, put an age counter on this permanent, then sacrifice it unless you pay its upkeep cost for each age counter on it\.\)(?:</i>)?)?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    // "Cumulative upkeep—Pay 1 life." (Dystopia, Gallowbraid): the cost is life, paid once per age counter (CR 702.24a, 119.4).
    [GeneratedRegex(@"\ACumulative upkeep\s*(?:-|—|--)?\s*Pay (?<n>\d{1,2}) life\.?(?:\s*(?:<i>)*\s*(?:\(At the beginning of your upkeep, put an age counter on this permanent, then sacrifice it unless you pay its upkeep cost for each age counter on it\.\))?\s*(?:</i>)*)?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex LifeLine();

    internal static TriggeredAbility? Read(XmageCard card, string line, int index) =>
        Line().Match(line.Trim()) is { Success: true } match && OptionalPaymentEffect.CumulativeUpkeep(match.Groups["cost"].Value) is { } payment
            ? new TriggeredAbility($"{card.Id}:event{index}", "Cumulative upkeep", TriggerType.OnTurnStart, [], [], [payment], line.Trim(),
                [new ControllersUpkeepCondition()], needsOnBattlefield: true, step: nameof(MagicPhase.Upkeep))
            : LifeLine().Match(line.Trim()) is { Success: true } life && int.Parse(life.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture) is > 0 and var each
            ? new TriggeredAbility($"{card.Id}:event{index}", "Cumulative upkeep", TriggerType.OnTurnStart, [], [], [new CumulativeLifeUpkeepEffect(each)],
                line.Trim(), [new ControllersUpkeepCondition()], needsOnBattlefield: true, step: nameof(MagicPhase.Upkeep))
            : null;

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Name: "Cumulative upkeep", Trigger: TriggerType.OnTurnStart, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true,
            Conditions: [ControllersUpkeepCondition], Effects: [CumulativeLifeUpkeepEffect life] }
        && ability.Step == nameof(MagicPhase.Upkeep)
        && LifeLine().Match(ability.Text) is { Success: true } lifeMatch && lifeMatch.Groups["n"].Value == life.Each.ToString(System.Globalization.CultureInfo.InvariantCulture)
        && definition.OracleText.Split('$').Any(line => line.Trim() == ability.Text)
        || ability is { Name: "Cumulative upkeep", Trigger: TriggerType.OnTurnStart, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true,
            Conditions: [ControllersUpkeepCondition], Effects: [OptionalPaymentEffect { Unless: true, Cumulative: true, Inner: [SacrificeSourceEffect] } payment] }
        && ability.Step == nameof(MagicPhase.Upkeep)
        && Line().Match(ability.Text) is { Success: true } match && match.Groups["cost"].Value == payment.CostText
        && definition.OracleText.Split('$').Any(line => line.Trim() == ability.Text);
}

/// <summary>A keyword upkeep trigger of the permanent's controller ("At the beginning of your upkeep").</summary>
internal sealed class ControllersUpkeepCondition : ICondition
{
    public string Describe() => "it is your upkeep";
    public bool IsMet(EffectContext context) =>
        context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } card && context.State.IsActivePlayer(card.Controller);
}
