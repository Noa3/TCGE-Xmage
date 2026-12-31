// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Exile target card from a graveyard. If it was a creature card, ..." (Scavenging Ooze): the exiled card's
/// type decides the follow-up - a +1/+1 counter on the source and life gained, optionally a token instead.
/// </summary>
internal sealed class ExileGraveyardConditionalEffect(int gainLife = 0, bool counterOnSource = false, string? tokenDefinitionId = null)
    : EffectComponent, IDeclaresCardDependency
{
    internal int GainLife { get; } = gainLife;
    internal bool CounterOnSource { get; } = counterOnSource;
    internal string? TokenDefinitionId { get; } = tokenDefinitionId;
    public override string Id => $"exile-graveyard-conditional:{GainLife}:{CounterOnSource}:{TokenDefinitionId ?? string.Empty}";
    public override string Describe() => "exile target card from a graveyard; if it was a creature card, do more";
    public IEnumerable<string> DefinitionIds => TokenDefinitionId is { } token ? [token] : [];

    public override void Resolve(EffectContext context)
    {
        if (context.Resolution.Targets.Count == 0) return;
        var target = context.Resolution.Targets[0];
        if (context.State.Cards.TryGet(target) is not { Zone.Kind: ZoneKind.Graveyard } card) return;
        var wasCreature = context.State.Cards.GetDefinition(card.Id).HasType(MagicCardTypes.Creature);
        // Exile through the ordinary exile path so destination replacements still apply.
        new ExileEffect().Resolve(context);
        if (!wasCreature) return;
        if (CounterOnSource && context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield })
            context.Runtime.AddCounter(context.Resolution.Source, MagicCounters.PlusOnePlusOne, 1);
        if (GainLife != 0) new ChangeLifeEffect(GainLife).Resolve(context);
        if (TokenDefinitionId is { } token) new CreateTokenEffect(token, 1).Resolve(context);
    }
}
