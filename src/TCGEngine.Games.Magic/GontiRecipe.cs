// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Gonti, Lord of Luxury: "When Gonti enters the battlefield, look at the top four cards of
/// target opponent's library, exile one of them face down, then put the rest on the bottom of
/// that library in a random order. For as long as that card remains exiled, you may look at it,
/// you may cast it, and you may spend mana as though it were mana of any type to cast it."
/// (older printings reword the permission sentence). The exiled card carries a while-exiled
/// impulse grant with the any-colour spend marker (ImpulsePermission), castable by Gonti's
/// controller for as long as it remains exiled.</summary>
internal static class GontiRecipe
{
    internal const string Name = "Gonti, Lord of Luxury";
    private const string TriggerSuffix = ":entry_gonti_exile";

    private const string Lead = "When Gonti, Lord of Luxury enters the battlefield, look at the top four cards of target opponent's library, exile one of them face down, then put the rest on the bottom of that library in a random order. ";
    private static readonly string[] PermissionSentences =
    [
        "For as long as that card remains exiled, you may look at it, you may cast it, and you may spend mana as though it were mana of any type to cast it.",
        "You may cast that card for as long as it remains exiled, and mana of any type can be spent to cast it.",
        "You may look at and cast that card for as long as it remains exiled, and you may spend mana as though it were mana of any type to cast that spell.",
    ];

    private static bool MatchesText(string text, out string[] fields)
    {
        fields = text.Split('$', StringSplitOptions.TrimEntries);
        if (fields.Length != 2 || fields[0] != "Deathtouch") return false;
        var body = fields[1];
        return PermissionSentences.Any(sentence => body == Lead + sentence);
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Name != Name || !card.Types.Contains(MagicCardTypes.Creature)
            || !MatchesText(card.OracleText, out var fields)) return new([], [card.OracleText], []);
        return new([
            new TriggeredAbility(card.Id + TriggerSuffix, Name, TriggerType.OnEnterBattlefield,
                [], [new PlayerTargetSpec(opponentsOnly: true)], [new GontiExileEffect()], fields[1])
        ], [], []);
    }

    internal static bool IsTrigger(TriggeredAbility ability) => ability.Id.EndsWith(TriggerSuffix, StringComparison.Ordinal)
        && ability.Trigger == TriggerType.OnEnterBattlefield && ability.NeedsOnBattlefield && ability.Step.Length == 0
        && ability.Conditions.Count == 0 && ability.Costs.Count == 0
        && ability.Targets is [PlayerTargetSpec { OpponentsOnly: true }] && ability.Effects is [GontiExileEffect];

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) =>
        card.Name == Name && card.Types.Contains(MagicCardTypes.Creature)
        && card.OracleText == card.RulesText && MatchesText(card.OracleText, out var fields)
        && IsTrigger(ability) && ability.Id == card.Id + TriggerSuffix && ability.Text == fields[1] && ability.Name == Name;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) =>
        MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && pool.GetAbilities(card) is [TriggeredAbility ability] && Supports(card, ability);
}

/// <summary>The resolution choice: which of the target opponent's top four cards is exiled
/// face down; the rest go on the bottom (in library order — the bottom order is hidden, the
/// TopCardsPickEffect random-rest precedent).</summary>
internal sealed class GontiExileEffect : ResolutionChoiceEffect
{
    public override string Id => "gonti-exile-top-four";
    public override string Describe() =>
        "look at the top four cards of target opponent's library, exile one of them face down, put the rest on the bottom; you may look at and cast the exiled card while it remains exiled, spending mana of any type";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Exile one of the top four cards of target opponent's library face down; the rest go on the bottom of that library.";
    internal override bool LooksAtLibrary => true;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        if (resolution.PlayerTargets is not [var opponent])
            return [];
        return
        [
            .. state.Zone(ZoneId.Of(ZoneKind.Library, opponent)).Order.Take(4)
                .Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id)),
        ];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var option] || state.Cards.TryGet(CardOf(option)) is not { } chosen) return;
        var opponent = chosen.Owner;
        var rest = state.Zone(ZoneId.Of(ZoneKind.Library, opponent)).Order.Take(4)
            .Where(id => id != chosen.Id).ToArray();
        runtime.MoveCard(chosen.Id, ZoneId.Of(ZoneKind.Exile, opponent));
        if (state.Cards.TryGet(chosen.Id) is { Zone.Kind: ZoneKind.Exile } exiled)
        {
            exiled.IsFaceDown = true;
            ImpulsePermission.Grant(exiled, controller, lands: true, int.MaxValue, anyColor: true);
            runtime.Log($"{state.Cards.GetDefinition(chosen.Id).Name} is exiled face down.");
        }
        foreach (var card in rest) runtime.PutLibraryCardOnBottom(card);
    }
}
