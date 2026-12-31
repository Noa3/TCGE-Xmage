// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Partner with &lt;name&gt;" (CR 702.124j): "When this creature enters, target player may put &lt;name&gt; into their hand from
/// their library, then shuffle." The entry trigger on the generic player-target path; the target player searches (the
/// question is theirs, PartnerSearchEffect). The commander pairing is deck construction and not part of the trigger.
/// </summary>
internal static partial class PartnerWith
{
    [GeneratedRegex(@"\APartner with (?<name>[^()]+?)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static TriggeredAbility? Read(XmageCard card, string line, int index) =>
        MagicCardTypes.IsPermanent(card.Types) && Line().Match(line.Trim()) is { Success: true } match
            ? new TriggeredAbility($"{card.Id}:event{index}", "Partner with " + match.Groups["name"].Value.Trim(), TriggerType.OnEnterBattlefield, [],
                [new PlayerTargetSpec()], [new PartnerSearchEffect(match.Groups["name"].Value.Trim())], line.Trim(), [])
            : null;
}

/// <summary>The target player may put a card with the partner's name from their library into their hand, then shuffles.</summary>
internal sealed class PartnerSearchEffect(string partner) : ResolutionChoiceEffect
{
    internal string Partner { get; } = partner;
    public override string Id => "partner-search:" + Partner;
    public override string Describe() => $"target player may put {Partner} into their hand from their library, then shuffle";
    internal override string Prompt(MatchState state, PlayerId controller) => $"You may put {Partner} from your library into your hand.";
    internal override int MinSelections(int options) => 0;
    internal override bool LooksAtLibrary => true;

    internal override PlayerId? ChooserOf(AbilityResolution resolution) => resolution.PlayerTargets is [var target] ? target : null;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
    [
        .. state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order
            .Where(id => string.Equals(state.Cards.GetDefinition(id).Name, Partner, StringComparison.Ordinal))
            .Select(id => new DecisionOption("card:" + id.Value.ToString(CultureInfo.InvariantCulture), Partner, id)),
    ];

    internal override void NoOptions(EffectContext context)
    {
        if (ChooserOf(context.Resolution) is { } chooser) context.Runtime.Shuffle(ZoneId.Of(ZoneKind.Library, chooser));
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is [var option] && state.Cards.TryGet(CardOf(option)) is { Zone.Kind: ZoneKind.Library } card && card.Owner == controller)
            runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Hand, controller));
        runtime.Shuffle(ZoneId.Of(ZoneKind.Library, controller));
    }
}
