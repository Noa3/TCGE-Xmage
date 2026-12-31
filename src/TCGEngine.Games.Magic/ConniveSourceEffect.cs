// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "~ connives" (CR 701.50a): its controller draws a card, then discards a card; if a nonland card was discarded this way,
/// a +1/+1 counter is put on the conniving permanent (if it is still on the battlefield). The discard is the resolution's
/// question, asked after the draw.
/// </summary>
internal sealed class ConniveSourceEffect : ResolutionChoiceEffect
{
    public override string Id => "connive-source";
    public override string Describe() => "this creature connives";
    internal override string Prompt(MatchState state, PlayerId controller) => "Connive: discard a card.";
    internal override bool AutoSingle => true;

    private CardInstanceId? _source;

    public override void Resolve(EffectContext context)
    {
        _source = context.Resolution.Source;
        context.Runtime.DrawCard(context.Controller, 1);
        base.Resolve(context);
    }

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
    [
        .. state.Zone(ZoneId.Of(ZoneKind.Hand, controller)).Order
            .Select(card => new DecisionOption($"card:{card.Value}", state.Cards.GetDefinition(card).Name, card)),
    ];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen]) return;
        var card = CardOf(chosen);
        var land = state.Cards.GetDefinition(card).HasType(MagicCardTypes.Land);
        runtime.DiscardCardsTogether([card]);
        if (land) return;
        // The conniving permanent is the resolving ability's source.
        var conniver = state.Stack.LastOrDefault() is { Kind: StackItemKind.TriggeredAbility or StackItemKind.ActivatedAbility } entry
            ? entry.SourceCard : _source;
        if (conniver is { } id && state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } source)
            runtime.AddCounter(source.Id, MagicCounters.PlusOnePlusOne, 1);
    }
}
