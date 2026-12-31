// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Activation costs paid with cards the activator selects (the action's chosen cost cards): "Tap an untapped creature you
/// control", "Tap two untapped artifacts you control", "Exile a creature card from your graveyard", "Exile two cards from your
/// graveyard". The filter is a card type (creature, artifact, land, enchantment), a subtype, or any card.
/// </summary>
internal sealed record SelectedCardsCost(bool Tap, string Filter, int Count) : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;

    /// <summary>Discard from hand, return a permanent to its owner's hand, or sacrifice (otherwise tap / graveyard exile).</summary>
    public SelectedCardsMode Mode { get; init; }

    /// <summary>"another": the source itself cannot pay.</summary>
    public bool Another { get; init; }

    /// <summary>"return an untapped Forest you control": only untapped permanents pay.</summary>
    public bool Untapped { get; init; }

    public string Describe() => Mode switch
    {
        SelectedCardsMode.Discard => $"discard {Count} {Filter} card(s)",
        SelectedCardsMode.Return => $"return {Count} {(Untapped ? "untapped " : "")}{(Another ? "other " : "")}{Filter}(s) you control to their owner's hand",
        SelectedCardsMode.Sacrifice => $"sacrifice {Count} {(Another ? "other " : "")}{Filter}(s)",
        _ => Tap ? $"tap {Count} untapped {(Another ? "other " : "")}{Shown}(s) you control" : $"exile {Count} {Filter} card(s) from your graveyard",
    };

    /// <summary>A permanent subject PermanentSubject reads ("legendary creature", "white creature", "snow land").</summary>
    internal const string SubjectPrefix = "subject:";

    private string Shown => Filter.StartsWith(SubjectPrefix, StringComparison.Ordinal) ? Filter[SubjectPrefix.Length..] : Filter;

    private bool OnBattlefield => Tap || Mode is SelectedCardsMode.Return or SelectedCardsMode.Sacrifice;

    private bool Matches(MatchState state, CardInstance card) =>
        Filter.StartsWith(SubjectPrefix, StringComparison.Ordinal)
            ? OnBattlefield && PermanentSubject.Read(Filter[SubjectPrefix.Length..]) is { } test && test(state, card, card.Controller)
            : Filter.Split(" or ").Any(part => MatchesOne(state, card, part));

    private bool MatchesOne(MatchState state, CardInstance card, string filter)
    {
        var definition = state.Cards.GetDefinition(card.Id);
        var live = OnBattlefield;
        return filter switch
        {
            "card" or "permanent" => true,
            // Ninjutsu: an attacking creature that is unblocked once blockers have been declared (CR 509.1h), until it is removed
            // from combat as the end of combat step ends (CR 511.3).
            "unblocked attacker" => live && card.IsAttacking && !card.HasBeenBlocked && card.BlockedBy.Count == 0
                && state.PhaseContext is MagicCombatContext { Current: CombatStep.BeforeDamagePriority or CombatStep.AfterDamagePriority
                    or CombatStep.EndOfCombatPriority },
            "creature" => live ? MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature) : definition.HasType(MagicCardTypes.Creature),
            "artifact" => live ? MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Artifact) : definition.HasType(MagicCardTypes.Artifact),
            "land" => live ? MagicRules.IsCurrentLand(state, card) : definition.HasType(MagicCardTypes.Land),
            "enchantment" => live ? MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Enchantment) : definition.HasType(MagicCardTypes.Enchantment),
            "instant" => definition.HasType(MagicCardTypes.Instant),
            "sorcery" => definition.HasType(MagicCardTypes.Sorcery),
            "nonland" => !definition.HasType(MagicCardTypes.Land),
            "Plains" or "Island" or "Swamp" or "Mountain" or "Forest" => live ? MagicRules.HasCurrentSubtype(state, card.Id, filter)
                : MagicRules.HasPrintedBasicLandType(definition, filter),
            _ => CountSubtypePermanents.MatchesSubtype(card, definition, filter, state),
        };
    }

    internal bool Eligible(MatchState state, PlayerId payer, CardInstanceId id) => state.Cards.TryGet(id) is { } card && (Mode switch
        {
            SelectedCardsMode.Discard => card.Zone == ZoneId.Of(ZoneKind.Hand, payer),
            SelectedCardsMode.Return or SelectedCardsMode.Sacrifice => card.Zone.Kind == ZoneKind.Battlefield && card.Controller == payer
                && !card.IsFaceDown && (!Untapped || !card.IsTapped),
            _ => Tap ? card.Zone.Kind == ZoneKind.Battlefield && !card.IsTapped && card.Controller == payer
                : card.Zone == ZoneId.Of(ZoneKind.Graveyard, payer) && card.Owner == payer,
        }) && Matches(state, card);

    internal string? Error(MatchState state, PlayerId payer, CardInstanceId source, IReadOnlyList<CardInstanceId>? chosen)
    {
        if (chosen is null || chosen.Count != Count || chosen.Distinct().Count() != Count
            || chosen.Any(id => !Eligible(state, payer, id) || (Mode == SelectedCardsMode.None ? !Tap || Another : Another) && id == source))
            return $"Choose exactly {Count} eligible card(s) to pay this cost.";
        return null;
    }

    /// <summary>Every card that may pay this cost (the cost-card question's options).</summary>
    internal IReadOnlyList<CardInstanceId> Candidates(MatchState state, PlayerId payer, CardInstanceId source)
    {
        var zone = Mode == SelectedCardsMode.Discard ? state.Cards.InZone(ZoneId.Of(ZoneKind.Hand, payer))
            : OnBattlefield ? state.Battlefields : state.Cards.InZone(ZoneId.Of(ZoneKind.Graveyard, payer));
        var excludeSource = Mode == SelectedCardsMode.None ? !Tap || Another : Another;
        return zone.Where(card => (!excludeSource || card.Id != source) && Eligible(state, payer, card.Id)).Select(card => card.Id).ToArray();
    }

    internal IEnumerable<IReadOnlyList<CardInstanceId>> Choices(MatchState state, PlayerId payer, CardInstanceId source)
    {
        var zone = Mode == SelectedCardsMode.Discard ? state.Cards.InZone(ZoneId.Of(ZoneKind.Hand, payer))
            : OnBattlefield ? state.Battlefields : state.Cards.InZone(ZoneId.Of(ZoneKind.Graveyard, payer));
        var excludeSource = Mode == SelectedCardsMode.None ? !Tap || Another : Another;
        var candidates = zone.Where(card => (!excludeSource || card.Id != source) && Eligible(state, payer, card.Id)).Select(card => card.Id)
            .Take(Math.Max(8, Count)).ToArray();
        if (candidates.Length < Count) yield break;
        var found = 0;
        foreach (var combination in Combinations(candidates.Length, Count))
        {
            yield return combination.Select(index => candidates[index]).ToArray();
            if (++found >= 16) yield break;
        }
    }

    internal void Pay(MatchState state, IReadOnlyList<CardInstanceId> chosen, IEffectRuntime runtime)
    {
        foreach (var id in chosen)
        {
            var owner = state.Cards.Get(id).Owner;
            switch (Mode)
            {
                case SelectedCardsMode.Discard:
                    runtime.MoveCard(id, ZoneId.Of(ZoneKind.Graveyard, owner));
                    break;
                case SelectedCardsMode.Sacrifice:
                    Sacrifices.One(runtime, id);
                    break;
                case SelectedCardsMode.Return:
                    runtime.MoveCard(id, ZoneId.Of(ZoneKind.Hand, owner));
                    break;
                default:
                    if (Tap) runtime.Tap(id);
                    else runtime.MoveCard(id, ZoneId.Of(ZoneKind.Exile, owner));
                    break;
            }
        }
    }

    private static IEnumerable<int[]> Combinations(int n, int k)
    {
        var indices = Enumerable.Range(0, k).ToArray();
        while (true)
        {
            yield return indices.ToArray();
            var i = k - 1;
            while (i >= 0 && indices[i] == n - k + i) i--;
            if (i < 0) yield break;
            indices[i]++;
            for (var j = i + 1; j < k; j++) indices[j] = indices[j - 1] + 1;
        }
    }
}

internal enum SelectedCardsMode { None, Discard, Return, Sacrifice }
