// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    // This is a local check input, not a persistent death-trigger/LKI pipeline. Values must
    // precede *all* mutations in the check, including opposite-counter cancellation (CR 704.8).
    private sealed record CreatureRoundFact(CardInstance Card, long Incarnation, PlayerId Owner,
        PlayerId Controller, bool FaceDown, bool Creature, int Power, int Toughness, int Damage,
        bool Deathtouch, bool CanDestroy, int Shields, bool Tapped, bool Attacking, bool WasBlocked,
        PlayerId AttackingPlayer, CardInstanceId? AttachedTo, CardInstanceId[] Attachments,
        string[] Types, string[] PrintedKeywords, CardInstanceId[] BlockedBy,
        (string Type, int Amount, int ExpiresOnTurn)[] Counters);

    private sealed record CreatureDestruction(CreatureRoundFact Fact, bool Lethal, bool Deathtouch, bool Regenerate)
    {
        /// <summary>A totem-armor Aura that replaces this destruction when it does not regenerate (CR 702.89a).</summary>
        public CardInstanceId? Totem { get; init; }
    }
    private sealed record CreatureRound(CreatureRoundFact[] Facts, CreatureRoundFact[] Zero,
        CreatureDestruction[] Destructions);

    private CreatureDestruction? _plannedCreatureDestruction;

    private static int CurrentRegenerationShields(MatchState state, CardInstance card) =>
        card.TurnBound.Count(e => e.Kind == RegenerateTargetEffect.ShieldKind
            && e.Keyword is null && e.ExpiresOnTurn == state.TurnNumber);

    private CreatureRound CaptureCreatureRound(MatchState state)
    {
        var facts = state.Cards.All().Where(c => c.Zone.Kind == ZoneKind.Battlefield)
            .OrderBy(c => c.Id.Value).Select(c =>
            {
                var def = state.Cards.GetDefinition(c.Id);
                var types = CurrentTypeSymbols(state, c.Id);
                var creature = types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase);
                return new CreatureRoundFact(c, IncarnationOf(c.Id), c.Owner, c.Controller, c.IsFaceDown,
                    creature, creature ? PowerOf(state, c) : 0, creature ? ToughnessOf(state, c) : 0,
                    c.Damage, c.TurnBound.Any(e => e.Kind == PendingDeathtouchDamageKind),
                    CanDestroyPermanent(state, c), CurrentRegenerationShields(state, c),
                    c.IsTapped, c.IsAttacking, c.HasBeenBlocked, c.AttackingPlayer, c.AttachedTo,
                    state.Battlefields.Where(a => a.AttachedTo == c.Id).Select(a => a.Id).ToArray(),
                    types.ToArray(),
                    c.IsFaceDown ? Array.Empty<string>() : def.Keywords.ToArray(), c.BlockedBy.ToArray(),
                    c.Counters.Select(x => (x.Type, x.Amount, x.ExpiresOnTurn)).ToArray());
            }).ToArray();
        var zero = facts.Where(f => f.Creature && f.Toughness <= 0).ToArray();
        var destroy = facts.Where(f => f.Creature && f.Toughness > 0 && f.CanDestroy
                && ((f.Damage > 0 && f.Damage >= f.Toughness) || f.Deathtouch))
            .Select(f => new CreatureDestruction(f, f.Damage > 0 && f.Damage >= f.Toughness,
                f.Deathtouch, f.Shields > 0 && !DamageAndPreventRegenerationEffect.Applies(state, f.Card)))
            .Select(intent => intent.Regenerate ? intent : intent with { Totem = TotemArmorOf(state, intent.Fact.Card) }).ToArray();
        return new CreatureRound(facts, zero, destroy);
    }

    private void ValidateRoundObject(MatchState state, CreatureRoundFact fact)
    {
        if (!ReferenceEquals(state.Cards.TryGet(fact.Card.Id), fact.Card)
            || fact.Card.Zone.Kind != ZoneKind.Battlefield || IncarnationOf(fact.Card.Id) != fact.Incarnation)
            throw new InvalidOperationException("A planned state-based action lost its battlefield object.");
    }

    private void ApplyCreatureRound(MatchState state, IEffectRuntime runtime, CreatureRound round,
        List<string> applied)
    {
        // Validate before the first effect; this is not exception rollback or physical observer atomicity.
        foreach (var fact in round.Facts) ValidateRoundObject(state, fact);
        foreach (var fact in round.Facts)
            fact.Card.TurnBound.RemoveAll(effect => effect.Kind == PendingDeathtouchDamageKind);

        // Apply replacements before other same-round departures. A legend/zero-loyalty move of
        // this object is still performed by its own non-destruction SBA later in the round.
        foreach (var intent in round.Destructions)
        {
            ValidateRoundObject(state, intent.Fact);
            if (CurrentRegenerationShields(state, intent.Fact.Card) != intent.Fact.Shields)
                throw new InvalidOperationException("A planned regeneration inventory changed during an SBA round.");
            if (_plannedCreatureDestruction is not null)
                throw new InvalidOperationException("Reentrant creature SBA destruction.");
            if (intent.Totem is { } totem)
            {
                if (state.Cards.TryGet(totem) is not { Zone.Kind: ZoneKind.Battlefield } armor || armor.AttachedTo != intent.Fact.Card.Id)
                    throw new InvalidOperationException("A planned totem armor Aura left during an SBA round.");
                ApplyTotemArmor(state, runtime, intent.Fact.Card, totem);
                applied.Add("A totem armor Aura was destroyed instead of the creature.");
                continue;
            }
            _plannedCreatureDestruction = intent;
            try { runtime.DestroyPermanent(intent.Fact.Card.Id, intent.Deathtouch ? "deathtouch damage" : "lethal damage"); }
            finally { _plannedCreatureDestruction = null; }
            if (intent.Regenerate)
            {
                ValidateRoundObject(state, intent.Fact);
                if (CurrentRegenerationShields(state, intent.Fact.Card) != intent.Fact.Shields - 1
                    || intent.Fact.Card.Damage != 0 || !intent.Fact.Card.IsTapped)
                    throw new InvalidOperationException("The planned regeneration was not applied.");
            }
            else if (state.Cards.TryGet(intent.Fact.Card.Id) is { Zone.Kind: ZoneKind.Battlefield })
                throw new InvalidOperationException("The planned destruction did not move the permanent.");
            applied.Add(intent.Regenerate ? "A creature regenerated instead of being destroyed."
                : "A creature was destroyed by damage.");
        }
        foreach (var fact in round.Zero)
        {
            ValidateRoundObject(state, fact);
            runtime.MoveCard(fact.Card.Id, ZoneId.Of(ZoneKind.Graveyard, fact.Owner));
            applied.Add("A creature was put into its owner's graveyard (zero or negative toughness).");
        }
    }
}
