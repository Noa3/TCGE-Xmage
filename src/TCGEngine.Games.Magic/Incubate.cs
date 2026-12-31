// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The Incubator token (CR 701.55): a 0/0 colorless Phyrexian artifact creature token.</summary>
internal static class IncubateToken
{
    internal static TokenDefinitionSpec Token { get; } = TokenDefinitionReader.Read("Create a 0/0 colorless Phyrexian artifact creature token.")
        ?? throw new InvalidOperationException("The Incubator token could not be read.");

    internal static bool IsIncubatorToken(CardInstance card) => card.IsToken && card.DefinitionId == Token.DefinitionId;
}

/// <summary>
/// "Incubate N" (CR 701.55a): put N +1/+1 counters on an Incubator token you control, or create one with N counters on it.
/// Modelled as the already-transformed Phyrexian token (the transform changes no characteristics the engine reads:
/// same 0/0 base, counters carried over), so later incubates add to that same token.
/// </summary>
internal sealed class IncubateEffect : EffectComponent, IDeclaresCardDependency
{
    internal IncubateEffect(int amount) : this(new StaticValue(amount)) { }

    internal IncubateEffect(IDynamicValue amount) => AmountValue = amount;

    internal IDynamicValue AmountValue { get; }
    internal int Amount => AmountValue is StaticValue fixedAmount ? fixedAmount.Value : -1;
    public override string Id => $"incubate:{AmountValue.Describe()}";
    public override string Describe() => $"incubate {AmountValue.Describe()}";
    public IEnumerable<string> DefinitionIds { get { yield return IncubateToken.Token.DefinitionId; } }

    public override void Resolve(EffectContext context)
    {
        var amount = AmountValue.Amount(context.State, context.Resolution);
        if (amount <= 0) return;
        var existing = context.State.Battlefields
            .Where(card => card.Controller == context.Controller && IncubateToken.IsIncubatorToken(card))
            .OrderBy(card => card.Id.Value).ToArray();
        if (existing.Length > 0)
        {
            context.Runtime.AddCounter(existing[0].Id, MagicCounters.PlusOnePlusOne, amount);
            context.Log($"{context.Controller} incubates: an Incubator token grows to {context.State.Cards.Get(existing[0].Id).CounterTotal(MagicCounters.PlusOnePlusOne)} +1/+1 counters.");
            return;
        }
        var token = context.Runtime.CreateToken(IncubateToken.Token.DefinitionId, context.Controller, ZoneId.Battlefield);
        context.Runtime.AddCounter(token.Id, MagicCounters.PlusOnePlusOne, amount);
        context.Log($"{context.Controller} incubates an Incubator token with {amount} +1/+1 counters on it.");
    }
}

/// <summary>"where X is that spell's mana value" on a cast trigger: the printed mana value of the cast spell (X counts 0, as outside the stack).</summary>
internal sealed record EventSpellManaValue : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution)
    {
        var spell = resolution.EventController?.Object is { IsValid: true } chosen ? chosen : resolution.Source;
        return state.Cards.TryGet(spell) is { } card
            ? (int)Math.Clamp(MagicPermanentManaValue.OfDefinition(state.Cards.GetDefinition(card.Id)), 0, int.MaxValue) : 0;
    }

    public string Describe() => "that spell's mana value";
}

/// <summary>"where X is the number of creature cards in your graveyard".</summary>
internal sealed record CountCreatureCardsInGraveyard : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.Zone(ZoneId.Of(ZoneKind.Graveyard, resolution.Controller)).Order
            .Count(card => state.Cards.GetDefinition(card).HasType(MagicCardTypes.Creature));

    public string Describe() => "the number of creature cards in your graveyard";
}
