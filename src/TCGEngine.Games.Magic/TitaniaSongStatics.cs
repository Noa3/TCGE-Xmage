// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Each noncreature artifact loses all abilities and becomes an artifact creature with power
/// and toughness each equal to its converted mana cost. If Titania's Song leaves the
/// battlefield, this effect continues until end of turn." (Titania's Song): while an active
/// source is on the battlefield, each printed noncreature artifact is a creature (type via
/// CurrentTypeSymbols) with base power/toughness its mana value (BaseCreatureStat) and no
/// abilities (activated offers and trigger collection suppressed). When a source leaves, the
/// artifacts it was animating keep the form until end of turn (a turn-bound stamp each).
/// </summary>
internal static partial class TitaniaSongStatics
{
    internal const string Line = "Each noncreature artifact loses all abilities and becomes an artifact creature with power and toughness each equal to its converted mana cost. If Titania's Song leaves the battlefield, this effect continues until end of turn.";
    internal const string LingeringKind = "magic.titania-song-lingering";

    internal sealed class TitaniaSongEffect : IEffect
    {
        public string Id => "static:titanias_song";
        public string Describe() => Line;
    }

    internal static bool IsLine(string line) => line.Trim() == Line;

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsLine(field));

    private static bool Matches(CardDefinition card) =>
        card.OracleText.Split('$').Where(field => field.Trim().Length > 0).ToArray() is var fields && fields.Length == 1
        && IsLine(fields[0])
        && card.Keywords.Count == 0 && card.Stats.Extra.Count == 0;

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost) =>
        Matches(card)
            ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(card.ManaValue, Array.Empty<MagicColors>()))], [], [], card.OracleText)
            : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Matches(definition)
        && MagicCardPool.StaticEffectsOf(definition) is [TitaniaSongEffect]
        && pool.GetAbilities(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility
            { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Effects.Count: 0 } spell
        && spell.Text == definition.OracleText;

    private static bool SourceActive(MatchState state, CardInstance source) =>
        MagicRules.HasPrintedAbilities(source) && state.TryGetPlayer(source.Controller, out var controller) && !controller.HasLost
        && MagicCardPool.StaticEffectsOf(state.Cards.GetDefinition(source.Id)).Any(effect => effect is TitaniaSongEffect);

    /// <summary>The printed noncreature artifacts this effect animates.</summary>
    private static bool IsSubject(CardInstance card, CardDefinition definition) =>
        definition.HasType(MagicCardTypes.Artifact) && !definition.HasType(MagicCardTypes.Creature);

    /// <summary>Whether this artifact is animated by Titania's Song (or its lingering form) right now.</summary>
    internal static bool Applies(MatchState state, CardInstance card)
    {
        if (card.Zone.Kind != ZoneKind.Battlefield || card.IsFaceDown) return false;
        if (!IsSubject(card, state.Cards.GetDefinition(card.Id))) return false;
        return card.HasTurnBound(LingeringKind)
            || state.Battlefields.Any(source => SourceActive(state, source));
    }

    /// <summary>When a source leaves the battlefield, every artifact it was animating keeps the
    /// form until end of turn (rendered as a turn-bound stamp on each).</summary>
    internal static void OnSourceLeft(MatchState state, CardInstanceId departed)
    {
        var departing = state.Cards.Get(departed);
        if (!MagicCardPool.StaticEffectsOf(state.Cards.GetDefinition(departed)).Any(effect => effect is TitaniaSongEffect)) return;
        foreach (var card in state.Battlefields.Where(card => card.Id != departed && !card.IsFaceDown
                     && IsSubject(card, state.Cards.GetDefinition(card.Id))
                     && !card.TurnBound.Any(entry => entry.Kind == LingeringKind && entry.ExpiresOnTurn == state.TurnNumber)).ToArray())
            card.TurnBound.Add(new TurnBoundEffect(LingeringKind, null, state.TurnNumber));
    }
}
