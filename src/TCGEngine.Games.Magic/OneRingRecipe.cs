// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The One Ring: indestructible; when it enters, if you cast it, protection from everything until your
/// next turn; upkeep life loss per burden counter; tap to add a burden counter and draw that many.
/// </summary>
internal static class OneRingRecipe
{
    internal const string Name = "The One Ring";
    private const string Entry = ":event0", Upkeep = ":upkeep", Draw = ":ability";

    private static readonly string[] EntryTexts =
    [
        "When The One Ring enters the battlefield, if you cast it, you gain protection from everything until your next turn.",
        "When The One Ring enters, if you cast it, you gain protection from everything until your next turn.",
    ];

    private const string UpkeepText = "At the beginning of your upkeep, you lose 1 life for each burden counter on The One Ring.";
    private const string DrawText = "{T}: Put a burden counter on The One Ring, then draw a card for each burden counter on The One Ring.";

    private static bool Matches(string id, string set, string number, string? mana, IReadOnlyList<string> types, string text) =>
        ((id, set, number) is ("the-one-ring|the-lord-of-the-rings-tales-of-middle-earth", "The Lord of the Rings: Tales of Middle-earth", "246")
            or ("the-one-ring|the-hobbit-eternal", "The Hobbit Eternal", "44")
            or ("the-one-ring|the-hobbit-eternal#1", "The Hobbit Eternal", "84"))
        && mana == "{4}" && types.Contains(MagicCardTypes.Artifact, StringComparer.Ordinal)
        && !types.Contains(MagicCardTypes.Creature, StringComparer.Ordinal)
        && text.Split('$') is [var keyword, var entry, var upkeep, var draw]
        && keyword == "Indestructible" && EntryTexts.Contains(entry) && upkeep == UpkeepText && draw == DrawText;

    private static bool Matches(CardDefinition card) => card.Name == Name
        && Matches(card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText)
        && card.OracleText == card.RulesText && card.ManaValue == 4 && card.ManaColors.Count == 0
        && card.Keywords.SequenceEqual([MagicKeywords.Indestructible])
        && card.Stats.Power == 0 && card.Stats.Toughness == 0 && card.Stats.Extra.Count == 0;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Name != Name || !Matches(card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText)
            || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null)
            return new([], [card.OracleText], []);
        var text = card.OracleText.Split('$');
        if (InterveningIfGate.Read("you cast it", Name) is not { } gate)
            return new([], [card.OracleText], []);
        return new([
            new TriggeredAbility(card.Id + Entry, "Gain protection from everything", TriggerType.OnEnterBattlefield,
                [], [], [gate, new GainProtectionFromEverythingEffect()], text[1]),
            new TriggeredAbility(card.Id + Upkeep, "Lose life for each burden counter", TriggerType.OnTurnStart,
                [], [], [new ChangeLifeEffect(new ScaledValue(new CountCountersOnSource(MagicCounters.Burden), -1))],
                text[2], needsOnBattlefield: true, step: nameof(MagicPhase.Upkeep)),
            new ActivatedAbility(card.Id + Draw, "Put a burden counter on this artifact, then draw a card for each burden counter",
                [new TapCost()], [],
                [new NamedCounterOnSourceEffect(MagicCounters.Burden, 1), new DrawCardsEffect(new CountCountersOnSource(MagicCounters.Burden))],
                text[3]),
        ], [], [MagicKeywords.Indestructible]);
    }

    private static string? Source(ICardAbility ability, string suffix) =>
        ability.Id.EndsWith(suffix, StringComparison.Ordinal) ? ability.Id[..^suffix.Length] : null;

    internal static string? EntrySource(ICardAbility? ability) => ability is TriggeredAbility
    {
        Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "",
        Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0,
        Effects: [InterveningIfGate, GainProtectionFromEverythingEffect],
    } ? Source(ability, Entry) : null;

    internal static string? UpkeepSource(ICardAbility? ability) => ability is TriggeredAbility
    {
        Trigger: TriggerType.OnTurnStart, NeedsOnBattlefield: true, Step: nameof(MagicPhase.Upkeep),
        Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0,
        Effects: [ChangeLifeEffect { Value: ScaledValue { Factor: -1, Base: CountCountersOnSource } }],
    } ? Source(ability, Upkeep) : null;

    internal static string? DrawSource(ICardAbility? ability) => ability is ActivatedAbility
    {
        IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
        Costs: [TapCost],
        Effects: [NamedCounterOnSourceEffect { Kind: MagicCounters.Burden, Count: 1 },
            DrawCardsEffect { Value: CountCountersOnSource { CounterType: MagicCounters.Burden } }],
    } ? Source(ability, Draw) : null;

    internal static bool SupportsTrigger(CardDefinition card, TriggeredAbility ability) => Matches(card)
        && (EntrySource(ability) == card.Id && ability.Text == card.OracleText.Split('$')[1]
            || UpkeepSource(ability) == card.Id && ability.Text == card.OracleText.Split('$')[2]);

    internal static bool SupportsActivation(CardDefinition card, ICardAbility ability) => Matches(card)
        && DrawSource(ability) == card.Id && ability.Text == card.OracleText.Split('$')[3];

    internal static ICardAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + Name, [new MagicManaCost(new(4, []))], [], [], card.OracleText) : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.GetManaCost(card) is { Value: 4, Colors.Count: 0 }
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost cast] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText && cast.Cost.Value == 4 && cast.Cost.Colors.Count == 0
        && pool.GetAbilities(card) is [TriggeredAbility entry, TriggeredAbility upkeep, ActivatedAbility draw]
        && EntrySource(entry) == card.Id && UpkeepSource(upkeep) == card.Id && DrawSource(draw) == card.Id
        && SupportsTrigger(card, entry) && SupportsTrigger(card, upkeep) && SupportsActivation(card, draw);
}

/// <summary>
/// "Protection from everything" a player holds until their next turn (CR 702.16): a player resource set by
/// The One Ring's enters-the-battlefield trigger and cleared as that player's next turn begins. While held,
/// spells and abilities cannot target the player and all damage to them is prevented (MagicRules hooks).
/// </summary>
internal static class PlayerProtection
{
    internal const string EverythingKey = "magic.protection.everything";

    internal static bool FromEverything(MatchState state, PlayerId player) =>
        state.TryGetPlayer(player, out var target) && !target.HasLost && target.Resources[EverythingKey] == 1;

    internal static void Grant(MatchState state, IEffectRuntime runtime, PlayerId player)
    {
        var target = state.Player(player);
        if (target.Resources[EverythingKey] != 1)
        {
            target.Resources.Set(EverythingKey, 1);
            runtime.Emit(new ResourceChangedEvent(player, EverythingKey, 0, 1));
        }
        runtime.Log($"{player} gains protection from everything until their next turn.");
    }

    internal static void Expire(MatchState state, PlayerId incoming)
    {
        var player = state.Player(incoming);
        if (player.Resources[EverythingKey] != 0) player.Resources.Set(EverythingKey, 0);
    }
}

/// <summary>"You gain protection from everything until your next turn."</summary>
internal sealed class GainProtectionFromEverythingEffect : EffectComponent
{
    public override string Id => "gain-protection-from-everything";
    public override string Describe() => "gain protection from everything until your next turn";
    public override void Resolve(EffectContext ctx) => PlayerProtection.Grant(ctx.State, ctx.Runtime, ctx.Controller);
}
