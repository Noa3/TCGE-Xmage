// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class AnkhOfMishraRecipe
{
    internal const string Name = "Ankh of Mishra";

    private const string Mana = "{2}";
    private const string Rules = "Whenever a land enters the battlefield, Ankh of Mishra deals 2 damage to that land's controller.";
    private const string TriggerSuffix = ":land_entry";
    private static readonly MagicMana.ManaCost Cost = new(2, []);

    private static readonly IReadOnlyDictionary<string, string> Slots = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Limited Edition Alpha"] = "230", ["Limited Edition Beta"] = "232", ["Unlimited Edition"] = "231",
        ["Revised Edition"] = "233", ["Fourth Edition"] = "312", ["Fifth Edition"] = "348",
        ["Classic Sixth Edition"] = "273", ["Masters Edition"] = "151", ["Vintage Masters"] = "263",
    };
    private static readonly HashSet<string> PrintingIds = Slots.Keys.Select(IdForEdition).ToHashSet(StringComparer.Ordinal);

    private static string IdForEdition(string edition) => "ankh-of-mishra|" + XmageCard.Slug(edition);
    internal static bool IsCandidate(string name, string? edition) => name == Name && edition is not null && Slots.ContainsKey(edition);
    private static bool IsPrintingId(string id) => PrintingIds.Contains(id);

    private static bool Matches(string id, string name, string? edition, string? number, string? rarity, string? mana,
        IReadOnlyList<string> types, string text) =>
        name == Name && edition is not null && Slots.TryGetValue(edition, out var slot)
        && (id, number, rarity, mana, text) == (IdForEdition(edition), slot, "R", Mana, Rules)
        && types is [MagicCardTypes.Artifact];

    private static bool Matches(CardDefinition card) => Matches(card.Id, card.Name, card.SetCode, card.CollectorNumber,
        card.Rarity, card.PrintedManaCost, card.Types, card.OracleText) && card.RulesText == Rules && card.ManaValue == 2
        && card.ManaColors.Count == 0 && card.Keywords.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 };

    internal static OracleInterpreter.Result Read(XmageCard card) => Matches(card.Id, card.Name, card.SetName,
        card.CollectorNumber, card.Rarity, card.ManaCost, card.Types, card.OracleText)
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        ? new([new TriggeredAbility(card.Id + TriggerSuffix, Name + " — Land entry", TriggerType.OnLandEntersBattlefield,
            [], [], [new DamageLandControllerEffect()], Rules)], [], [])
        : new([], [card.OracleText], []);

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new(card.Id + ":spell", "Cast " + Name, [new MagicManaCost(Cost)], [], [], Rules)
        : null;

    internal static string? TriggerSource(ICardAbility ability) => ability.Id.EndsWith(TriggerSuffix, StringComparison.Ordinal)
        && IsPrintingId(ability.Id[..^TriggerSuffix.Length]) ? ability.Id[..^TriggerSuffix.Length] : null;
    internal static bool IsTrigger(ICardAbility ability) => TriggerSource(ability) is not null;

    internal static bool Observes(CardInstance? card) => card is { IsFaceDown: false } && IsPrintingId(card.DefinitionId);

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Matches(card) && ability.Id == card.Id + TriggerSuffix
        && ability.Text == Rules && ability is { Trigger: TriggerType.OnLandEntersBattlefield, Costs.Count: 0,
            Targets.Count: 0, Conditions.Count: 0, NeedsOnBattlefield: true, Step.Length: 0 }
        && ability.Effects is [DamageLandControllerEffect];

    internal static bool ValidWitness(EventController? witness) => witness is { Player.IsValid: true, Object.Value: >= 0 };

    internal sealed class DamageLandControllerEffect : EffectComponent
    {
        public override string Id => "damage_land_controller:2";
        public override string Describe() => "deal 2 damage to that land's controller";

        public override void Resolve(EffectContext context)
        {
            if (context.Resolution.EventController is not { } witness) return;
            // This is an event participant, not a target. Do not recheck its type, and do not
            // follow its physical card after a zone change (departure freezes the old controller).
            var recipient = witness.Object.IsValid && context.State.Cards.TryGet(witness.Object) is { Zone.Kind: ZoneKind.Battlefield } land
                ? land.Controller : witness.Player;
            context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source, context.Controller, recipient, 2));
        }
    }
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptLandControllerDamage(MagicCardPool pool, CardDefinition card,
        Func<CardDefinition, TriggeredAbility, bool> supports, int price) =>
        pool.GetAbilities(card) is [TriggeredAbility trigger] && supports(card, trigger)
        && pool.GetTargetSpecs(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { Activation.Count: 0, Targets.Count: 0, Effects.Count: 0,
            IsManaAbility: false, CanActivateOnSelf: true } spell
        && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText && PriceMatches(pool, card, spell, price, []);
}

public sealed partial class MagicRules
{
    private void CollectLandEntryTriggers(MatchState state, CardInstanceId permanent, IEffectRuntime runtime)
    {
        if (!HasCurrentType(state, permanent, MagicCardTypes.Land)) return;
        // Landfall: the permanents of the land's controller (CR 603.2, 603.6a).
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnLandEntersBattlefield,
                     "a land entered the battlefield under your control",
                     include: (definition, ability) => ExactTriggerFallback.SupportsLandfall(definition, ability)
                         || ability.Trigger == TriggerType.OnLandEntersBattlefield && TargetedTriggerBody.Supports(definition, ability),
                     controller: state.Cards.Get(permanent).Controller))
        {
            // Oran-Rief Hydra's and Emeria Shepherd's instead-branches read the land that entered: it rides as the event object.
            var stamped = pending.Ability.Effects.Any(effect => effect is EnteredLandSubtypeCountersEffect or EmeriaShepherdReturnEffect)
                ? pending with { EventController = new EventController(state.Cards.Get(permanent).Controller, permanent) }
                : pending;
            _waitingTriggers.Add(stamped);
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
        // An opponent's landfall: the permanents of the land controller's opponents; that controller is the event's player.
        var landController = state.Cards.Get(permanent).Controller;
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnLandEntersBattlefield,
                     "a land entered the battlefield under an opponent's control", include: ExactTriggerFallback.SupportsOpponentLandfall)
                     .Where(pending => state.OpponentsOf(pending.Controller).Any(player => player.Id == landController)))
        {
            _waitingTriggers.Add(pending with { EventController = new EventController(landController, permanent) });
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
        if (!state.Zone(ZoneId.Battlefield).Order.Any(id => AnkhOfMishraRecipe.Observes(state.Cards.TryGet(id))))
            return;
        var witness = new EventController(state.Cards.Get(permanent).Controller, permanent);
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnLandEntersBattlefield,
            "a land entered the battlefield", include: AnkhOfMishraRecipe.Supports))
            _waitingTriggers.Add(pending with { EventController = witness });
    }

    private static string? LandControllerDamageSource(ICardAbility ability) =>
        AnkhOfMishraRecipe.TriggerSource(ability) ?? DingusEggRecipe.TriggerSource(ability);

    private bool ValidateLandControllerDamageSnapshot(MatchSnapshot.SnapshotState state,
        IReadOnlyList<TriggerEngine.Pending> waiting, out string? error)
    {
        static string Invalid(string printing) => DingusEggRecipe.IsPrintingId(printing)
            ? "The snapshot contains an invalid Dingus Egg trigger." : "The snapshot contains an invalid Ankh of Mishra trigger.";
        bool ValidSource(long source, string definition, PlayerId controller) =>
            state.Cards.Where(card => card.Id == source).Take(2).ToArray() switch
            {
                [var present] => present.DefinitionId == definition
                    && state.Players.Any(player => player.Id == present.Owner.Value && !player.HasLost)
                    && !state.ModuleCounters.ContainsKey(FixedEntryManaSourceKey(source, definition, controller)),
                [] => HasSavedEntryDeparture(state, source, definition, controller),
                _ => false
            };
        bool Valid(string printing, TriggeredAbility ability, long source, PlayerId controller, EventController? witness) =>
            source > 0 && source < state.NextCardId && _pool.Find(printing) is { } card
            && (DingusEggRecipe.IsPrintingId(printing) ? DingusEggRecipe.Supports(card, ability) && DingusEggRecipe.ValidWitness(witness)
                : AnkhOfMishraRecipe.Supports(card, ability))
            && ValidSource(source, card.Id, controller)
            && SavedTriggerSourcePlacementMatches(state, source)
            && state.Players.Any(p => p.Id == controller.Value && !p.HasLost) && state.TurnOrder.Contains(controller.Value)
            && witness is { Player.IsValid: true, Object.Value: >= 0 }
            && state.Players.Any(p => p.Id == witness.Player.Value)
            && (!witness.Object.IsValid || state.Cards.Any(c => c.Id == witness.Object.Value && c.Zone == ZoneId.Battlefield)
                && SavedTriggerSourcePlacementMatches(state, witness.Object.Value));

        foreach (var pending in waiting)
            if (LandControllerDamageSource(pending.Ability) is { } printing && (pending.Targets.Count != 0
                || pending.EventSubjects.Count != 0 || pending.TargetDecisionId is not null
                || !Valid(printing, pending.Ability, pending.Source.Value, pending.Controller, pending.EventController)))
            {
                error = Invalid(printing);
                return false;
            }
        foreach (var entry in state.Stack)
        {
            if (ParseCardAbility(entry.AbilityJson) is not TriggeredAbility ability || LandControllerDamageSource(ability) is not { } printing) continue;
            error = Invalid(printing);
            try
            {
                var data = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
                if (data is not { Targets.Count: 0, PlayerTargets.Count: 0, StackTargets.Count: 0, ChosenModes.Count: 0,
                        SuspendedDecisionId: null }
                    || entry.Kind != StackItemKind.TriggeredAbility || entry.SourceCard != data.Source.Value
                    || entry.Ability != data.Id.Value || entry.Controller != data.Controller
                    || state.PendingPayments.Any(payment => payment.ResolutionId == entry.Ability)
                    || !Valid(printing, ability, entry.SourceCard, entry.Controller, data.EventController)) return false;
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException) { return false; }
        }
        error = null;
        return true;
    }
}
