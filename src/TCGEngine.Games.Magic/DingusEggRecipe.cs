// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class DingusEggRecipe
{
    internal const string Name = "Dingus Egg";

    private const string Rules = "Whenever a land is put into a graveyard from the battlefield, Dingus Egg deals 2 damage to that land's controller.";
    private const string TriggerSuffix = ":land_to_graveyard";
    private static readonly MagicMana.ManaCost Price = new(4, []);

    private static readonly IReadOnlyDictionary<string, string> Slots = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Limited Edition Alpha"] = "241", ["Limited Edition Beta"] = "243", ["Unlimited Edition"] = "242",
        ["Revised Edition"] = "244", ["Fourth Edition"] = "333", ["Fifth Edition"] = "364",
        ["Classic Sixth Edition"] = "280", ["Seventh Edition"] = "292", ["Eighth Edition"] = "297",
    };
    private static readonly HashSet<string> PrintingIds = Slots.Keys.Select(IdForEdition).ToHashSet(StringComparer.Ordinal);

    private static string IdForEdition(string edition) => "dingus-egg|" + XmageCard.Slug(edition);
    internal static bool IsCandidate(string name, string? edition) => name == Name && edition is not null && Slots.ContainsKey(edition);
    internal static bool IsPrintingId(string id) => PrintingIds.Contains(id);

    private static bool Matches(string id, string name, string? edition, string? number, string? rarity, string? mana,
        IReadOnlyList<string> types, string text) =>
        name == Name && edition is not null && Slots.TryGetValue(edition, out var slot)
        && (id, number, rarity, mana, text) == (IdForEdition(edition), slot, "R", "{4}", Rules)
        && types is [MagicCardTypes.Artifact];

    private static bool Matches(CardDefinition card) => Matches(card.Id, card.Name, card.SetCode, card.CollectorNumber,
        card.Rarity, card.PrintedManaCost, card.Types, card.OracleText) && card.RulesText == Rules && card.ManaValue == 4
        && card.ManaColors.Count == 0 && card.Keywords.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 };

    internal static OracleInterpreter.Result Read(XmageCard card) => Matches(card.Id, card.Name, card.SetName,
        card.CollectorNumber, card.Rarity, card.ManaCost, card.Types, card.OracleText)
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        ? new([new TriggeredAbility(card.Id + TriggerSuffix, Name + " — Land to graveyard", TriggerType.OnLandPutIntoGraveyardFromBattlefield,
            [], [], [new AnkhOfMishraRecipe.DamageLandControllerEffect()], Rules)], [], [])
        : new([], [card.OracleText], []);

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new(card.Id + ":spell", "Cast " + Name, [new MagicManaCost(Price)], [], [], Rules) : null;

    internal static string? TriggerSource(ICardAbility ability) => ability.Id.EndsWith(TriggerSuffix, StringComparison.Ordinal)
        && IsPrintingId(ability.Id[..^TriggerSuffix.Length]) ? ability.Id[..^TriggerSuffix.Length] : null;
    internal static bool IsTrigger(ICardAbility ability) => TriggerSource(ability) is not null;
    internal static bool ValidWitness(EventController? witness) => witness is { Player.IsValid: true, Object.Value: 0 };

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Matches(card) && ability.Id == card.Id + TriggerSuffix
        && ability.Text == Rules && ability is { Trigger: TriggerType.OnLandPutIntoGraveyardFromBattlefield, Costs.Count: 0,
            Targets.Count: 0, Conditions.Count: 0, NeedsOnBattlefield: true, Step.Length: 0 }
        && ability.Effects is [AnkhOfMishraRecipe.DamageLandControllerEffect];
}

public sealed partial class MagicRules
{
    private sealed record EggObserver(CardInstanceId Source, PlayerId Controller, TriggeredAbility Trigger);
    private sealed record EggDeparture(PlayerId LandController, EggObserver[] Eggs);
    private readonly Dictionary<CardInstanceId, EggDeparture> _movingEggLands = new();

    private Dictionary<CardInstanceId, EggDeparture>? _eggLandBatch;

    private EggObserver[] EggObservers(MatchState state)
    {
        var observers = new List<EggObserver>();
        foreach (var card in state.Zone(ZoneId.Battlefield).Order.Select(state.Cards.Get))
            if (DingusEggRecipe.IsPrintingId(card.DefinitionId) && HasPrintedAbilities(card)
                && _pool.Find(card.DefinitionId) is { } definition
                && _pool.GetAbilities(definition) is [TriggeredAbility trigger] && DingusEggRecipe.Supports(definition, trigger))
                observers.Add(new(card.Id, card.Controller, trigger));
        return observers.OrderBy(observer => observer.Source.Value).ToArray();
    }

    // CR 603.10a: all members of one simultaneous instruction see the same old battlefield.
    // These facts are not triggers. Only an actual battlefield -> graveyard notification consumes one;
    // regeneration, other destinations, etc. never allocate an ID or enter the waiting queue.
    private sealed class EggBatchScope(MagicRules rules, Dictionary<CardInstanceId, EggDeparture>? previous) : IDisposable
    {
        public void Dispose() => rules._eggLandBatch = previous;
    }

    private IDisposable? BeginEggLandBatch(MatchState state)
    {
        var eggs = EggObservers(state);
        if (eggs.Length == 0 && _eggLandBatch is null) return null;
        var previous = _eggLandBatch;
        _eggLandBatch = state.Zone(ZoneId.Battlefield).Order.Where(id => HasCurrentType(state, id, MagicCardTypes.Land))
            .ToDictionary(id => id, id => new EggDeparture(state.Cards.Get(id).Controller, eggs));
        return new EggBatchScope(this, previous);
    }

    private void ObserveEggDeparture(MatchState state, CardInstanceId id)
    {
        if (_eggLandBatch is not null || !HasCurrentType(state, id, MagicCardTypes.Land)) return;
        var eggs = EggObservers(state);
        if (eggs.Length > 0) _movingEggLands[id] = new(state.Cards.Get(id).Controller, eggs);
    }

    private void CollectEggDeparture(CardInstanceId id)
    {
        if (!(_eggLandBatch ?? _movingEggLands).Remove(id, out var departure)) return;
        foreach (var (source, controller, trigger) in departure.Eggs)
            _waitingTriggers.Add(new TriggerEngine.Pending
            {
                Id = FormattableString.Invariant($"{trigger.Trigger}:{source}:{_triggers.NextSequence++}"),
                Ability = trigger, Source = source, Controller = controller, Reason = "a land went to a graveyard",
                EventController = new(departure.LandController, CardInstanceId.None),
            });
    }
}
