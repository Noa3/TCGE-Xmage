// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Two announced-X sorceries whose X bounds a mana value (CR 107.3a, 202.3): Finale of Devastation ("Search your library
/// and/or graveyard for a creature card with mana value X or less and put it onto the battlefield. If you search your library
/// this way, shuffle. If X is 10 or more, creatures you control get +X/+X and gain haste until end of turn.") and Genesis Wave
/// ("Reveal the top X cards of your library. You may put any number of permanent cards with mana value X or less from among
/// them onto the battlefield. Then put all cards revealed this way that weren't put onto the battlefield into your
/// graveyard."). Read from the exact printed texts (both wordings), X announced at cast (XValue) like Gaze of Granite.
/// </summary>
internal static class XManaValueSpells
{
    internal const string FinaleOld = "Search your library and/or graveyard for a creature card with converted mana cost X or less and put it onto the battlefield. If you search your library this way, shuffle it. If X is 10 or more, creatures you control get +X/+X and gain haste until end of turn.";
    internal const string FinaleNew = "Search your library and/or graveyard for a creature card with mana value X or less and put it onto the battlefield. If you search your library this way, shuffle. If X is 10 or more, creatures you control get +X/+X and gain haste until end of turn.";
    internal const string WaveOld = "Reveal the top X cards of your library. You may put any number of permanent cards with converted mana cost X or less from among them onto the battlefield. Then put all cards revealed this way that weren't put onto the battlefield into your graveyard.";
    internal const string WaveNew = "Reveal the top X cards of your library. You may put any number of permanent cards with mana value X or less from among them onto the battlefield. Then put all cards revealed this way that weren't put onto the battlefield into your graveyard.";

    private static bool Announced(CardDefinition definition) =>
        definition.PrintedManaCost?.Split("{X}").Length == 2 && definition.HasType(MagicCardTypes.Sorcery);

    internal static bool IsFinale(CardDefinition definition) =>
        Announced(definition) && definition.OracleText.Trim() is FinaleOld or FinaleNew;

    internal static bool IsWave(CardDefinition definition) =>
        Announced(definition) && definition.OracleText.Trim() is WaveOld or WaveNew;

    internal static bool Matches(CardDefinition definition) => IsFinale(definition) || IsWave(definition) || ChordSearch.Matches(definition);

    internal static ICardAbility? Read(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!Matches(own)) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [],
            [IsFinale(own) ? new FinaleOfDevastationEffect() : IsWave(own) ? new GenesisWaveEffect() : new ChordSearchEffect()],
            own.OracleText);
    }

    internal static int X(AbilityResolution resolution) => XValue.TryRead(resolution.ChosenModes, out var x) && x > 0 ? x : 0;

    internal static long ManaValue(MatchState state, CardInstanceId id) =>
        state.Cards.GetDefinition(id) is var definition && definition.PrintedManaCost is { } printed
            ? XmageCardText.ManaValueOf(printed) : 0;
}

/// <summary>Finale of Devastation: one creature card with mana value X or less from the library or the graveyard (or none);
/// the library is shuffled unless the card came from the graveyard; then, for X of 10 or more, the team pump.</summary>
internal sealed class FinaleOfDevastationEffect : ResolutionChoiceEffect
{
    public override string Id => "finale-of-devastation";
    public override string Describe() => "search your library and/or graveyard for a creature card with mana value X or less and put it onto the battlefield; if X is 10 or more, creatures you control get +X/+X and gain haste until end of turn";
    internal override bool LooksAtLibrary => true;
    internal override int MinSelections(int options) => 0;

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Choose a creature card with mana value X or less from your library or graveyard to put onto the battlefield.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        var x = XManaValueSpells.X(resolution);
        return new[] { ZoneKind.Library, ZoneKind.Graveyard }
            .SelectMany(kind => state.Zone(ZoneId.Of(kind, chooser)).Order.Select(id => (kind, id)))
            .Where(entry => state.Cards.GetDefinition(entry.id).HasType(MagicCardTypes.Creature)
                && XManaValueSpells.ManaValue(state, entry.id) <= x)
            .Select(entry => new DecisionOption(entry.id.Value.ToString(CultureInfo.InvariantCulture),
                $"{state.Cards.GetDefinition(entry.id).Name} ({(entry.kind == ZoneKind.Library ? "library" : "graveyard")})", entry.id))
            .ToArray();
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        var fromGraveyard = false;
        if (selected.Count == 1 && state.Cards.TryGet(CardOf(selected[0])) is { } card)
        {
            fromGraveyard = card.Zone.Kind == ZoneKind.Graveyard;
            card.Controller = controller;
            runtime.MoveCard(card.Id, ZoneId.Battlefield);
            runtime.Log($"{state.Cards.GetDefinition(card.Id).Name} is put onto the battlefield.");
        }
        if (!fromGraveyard) runtime.Shuffle(ZoneId.Of(ZoneKind.Library, controller));
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) => [new FinaleTeamPumpEffect()];

    internal override void NoOptions(EffectContext context)
    {
        context.Runtime.Shuffle(ZoneId.Of(ZoneKind.Library, context.Controller));
        context.Log("No creature card with mana value X or less was found.");
        new FinaleTeamPumpEffect().Resolve(context);
    }
}

/// <summary>"If X is 10 or more, creatures you control get +X/+X and gain haste until end of turn." with the announced X.</summary>
internal sealed class FinaleTeamPumpEffect : EffectComponent
{
    public override string Id => "finale-of-devastation:pump";
    public override string Describe() => "if X is 10 or more, creatures you control get +X/+X and gain haste until end of turn";

    public override void Resolve(EffectContext context)
    {
        var x = XManaValueSpells.X(context.Resolution);
        if (x < 10) return;
        // One group read once (CR 611.2c: only the creatures controlled as it resolves), then the keyword for the same group.
        new ModifyControlledCreatureStatsEffect(x, x).Resolve(context);
        new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.ControlledCreatures, 0, MagicKeywords.Haste).Resolve(context);
    }
}

/// <summary>Genesis Wave: the top X cards are revealed; any number of the permanent cards among them with mana value X or less
/// enter the battlefield together; every other revealed card goes to the graveyard.</summary>
internal sealed class GenesisWaveEffect : ResolutionChoiceEffect
{
    public override string Id => "genesis-wave";
    public override string Describe() => "reveal the top X cards of your library; put any number of permanent cards with mana value X or less from among them onto the battlefield and the rest into your graveyard";
    internal override bool LooksAtLibrary => true;
    internal override int MinSelections(int options) => 0;
    internal override int MaxSelections(int options) => options;

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Choose any number of the revealed permanent cards with mana value X or less to put onto the battlefield.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    internal static CardInstanceId[] Revealed(MatchState state, PlayerId controller, int x) =>
        state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order.Take(x).ToArray();

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        var x = XManaValueSpells.X(resolution);
        return Revealed(state, chooser, x)
            .Where(id => MagicCardTypes.IsPermanent(state.Cards.GetDefinition(id).Types) && XManaValueSpells.ManaValue(state, id) <= x)
            .Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture), state.Cards.GetDefinition(id).Name, id))
            .ToArray();
    }

    // The moves need X (the revealed set); they run as the follow-up, which reads the resolution.
    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        [new GenesisWaveMoveEffect(selected.Select(CardOf).ToArray())];

    internal override void NoOptions(EffectContext context) => new GenesisWaveMoveEffect([]).Resolve(context);
}

internal sealed class GenesisWaveMoveEffect(IReadOnlyList<CardInstanceId> chosen) : EffectComponent
{
    public override string Id => "genesis-wave:move";
    public override string Describe() => "put the chosen cards onto the battlefield and the rest of the revealed cards into your graveyard";

    public override void Resolve(EffectContext context)
    {
        var revealed = GenesisWaveEffect.Revealed(context.State, context.Controller, XManaValueSpells.X(context.Resolution));
        if (revealed.Length == 0) return;
        context.Log("Revealed: " + string.Join(", ", revealed.Select(id => context.State.Cards.GetDefinition(id).Name)) + ".");
        foreach (var id in revealed.Where(chosen.Contains))
        {
            context.State.Cards.Get(id).Controller = context.Controller;
            context.Runtime.MoveCard(id, ZoneId.Battlefield);
        }
        var rest = revealed.Where(id => !chosen.Contains(id)).ToArray();
        if (rest.Length > 0) context.Runtime.MillCardsTogether(context.Controller, rest);
    }
}
