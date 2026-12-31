// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public enum ControlledManaValueSubject
{
    Permanents = 0,
    Artifacts = 1,
    HistoricPermanents = 2,
}

/// <summary>The greatest current mana value among permanents controlled by the resolving player.</summary>
public sealed record GreatestControlledPermanentManaValue : IDynamicValue
{
    public GreatestControlledPermanentManaValue() : this(ControlledManaValueSubject.Permanents) { }

    public GreatestControlledPermanentManaValue(ControlledManaValueSubject subject)
    {
        if (!Enum.IsDefined(subject)) throw new ArgumentOutOfRangeException(nameof(subject));
        Subject = subject;
    }

    public ControlledManaValueSubject Subject { get; }

    public int Amount(MatchState state, AbilityResolution resolution)
    {
        long greatest = 0;
        foreach (var card in state.Battlefields)
            if (card.Controller == resolution.Controller
                && (card.IsFaceDown || MagicLossProtection.HasPermanentType(state.Cards.GetDefinition(card.Id).Types))
                && Matches(state, card))
                greatest = Math.Max(greatest, MagicPermanentManaValue.Of(state, card));
        // IDynamicValue's existing instruction-count contract is Int32, never wrap a wider value.
        return (int)Math.Min(int.MaxValue, greatest);
    }

    private bool Matches(MatchState state, CardInstance card)
    {
        if (Subject == ControlledManaValueSubject.Permanents) return true;
        if (card.IsFaceDown) return false;
        var definition = state.Cards.GetDefinition(card.Id);
        // CR 700.6: historic is a union, not a new card type or a count of satisfied categories.
        return definition.HasType(MagicCardTypes.Artifact)
            || Subject == ControlledManaValueSubject.HistoricPermanents
                && (definition.HasType("Legendary") || definition.HasType("Saga"));
    }

    public string Describe() => Subject switch {
        ControlledManaValueSubject.Artifacts => "the greatest mana value among artifacts you control",
        ControlledManaValueSubject.HistoricPermanents => "the greatest mana value among historic permanents you control",
        _ => "the greatest mana value among permanents you control",
    };
}
