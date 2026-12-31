// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Target attacking creature gets +1/+1 for each other attacking creature and gains double strike"
/// (Paladin Class level 3): the count is the other attackers, not the attackers other than the source.
/// </summary>
internal sealed class OtherAttackersTargetPumpEffect(int power, int toughness, string? keyword) : EffectComponent
{
    internal int Power { get; } = power;
    internal int Toughness { get; } = toughness;
    internal string? Keyword { get; } = keyword;

    public override string Id => FormattableString.Invariant(
        $"magic:other-attackers-pump{Power:+#;-#;0}/{Toughness:+#;-#;0}:{Keyword ?? "-"}");

    public override string Describe() => FormattableString.Invariant(
            $"target attacking creature gets {Power:+#;-#;0}/{Toughness:+#;-#;0} until end of turn for each other attacking creature")
        + (Keyword is { } kw ? $" and gains {kw}" : "");

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var count = PermanentSubject.Read("attacking creature") is { } attacking
            ? context.State.Battlefields.Count(card => card.Id != target.Id && attacking(context.State, card, target.Controller))
            : 0;
        if (count <= 0 && Keyword is null) return;
        var origin = context.Resolution.Source.ToString();
        if (count > 0 && Power != 0)
            context.Runtime.AddCounterModifier(target.Id, new StatModifier("power", Power * count, origin, context.State.TurnNumber));
        if (count > 0 && Toughness != 0)
            context.Runtime.AddCounterModifier(target.Id, new StatModifier("toughness", Toughness * count, origin, context.State.TurnNumber));
        if (Keyword is { } keyword)
            target.TurnBound.Add(new TurnBoundEffect(GrantKeywordUntilEndOfTurnEffect.KindFor(keyword), keyword, context.State.TurnNumber));
        context.Log(FormattableString.Invariant($"{MagicCardNames.Name(context, target)} gets {Power * count:+#;-#;0}/{Toughness * count:+#;-#;0} until end of turn."));
    }
}

/// <summary>
/// "You may exile it, then return it to the battlefield under its owner's control" (Gossip's Talent
/// level 3): "it" is the creature that dealt the combat damage, the event's object.
/// </summary>
internal sealed class CombatDamageFlickerEffect : ResolutionChoiceEffect
{
    private CardInstanceId? _creature;

    public override string Id => "combat-damage-flicker";

    public override string Describe() => "you may exile the creature that dealt combat damage, then return it to the battlefield under its owner's control";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Exile the creature that dealt combat damage and return it to the battlefield under its owner's control?";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        [new DecisionOption(DecisionOptions.Decline, "Don't exile it")];

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        _creature = resolution.EventController?.Object is { IsValid: true } creature ? creature : null;
        if (_creature is { } id && state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
            && card.Controller == chooser && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature))
            return [new DecisionOption("flicker", $"Exile {state.Cards.GetDefinition(id).Name} and return it", id),
                new DecisionOption(DecisionOptions.Decline, "Don't exile it")];
        return [new DecisionOption(DecisionOptions.Decline, "Don't exile it")];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not ["flicker"] || _creature is not { } id) return;
        if (state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } card) return;
        var exile = ZoneId.Of(ZoneKind.Exile, card.Owner);
        runtime.MoveCard(id, exile);
        if (state.Cards.TryGet(id) is not { } exiled || exiled.Zone != exile || !Flicker.CanReturn(state, exiled)) return;
        exiled.Controller = exiled.Owner;
        runtime.MoveCard(id, ZoneId.Battlefield);
        if (exiled.Zone.Kind != ZoneKind.Battlefield) exiled.Controller = exiled.Owner;
    }
}

/// <summary>"Each player creates a Food token" (Party Dude): the predefined Food for every seat.</summary>
internal sealed class EachPlayerFoodEffect : EffectComponent
{
    public override string Id => "each-player-food";

    public override string Describe() => "each player creates a Food token";

    public override void Resolve(EffectContext context)
    {
        foreach (var player in context.State.Players.Where(seat => !seat.HasLost).ToArray())
            context.Runtime.CreateToken(FoodTokenRecipe.Token.DefinitionId, player.Id, ZoneId.Battlefield);
    }
}

/// <summary>
/// "Exile the top card of that player's library face down" (Rogue Class level 1): "that player"
/// is the damaged player, the event player; the card is linked to this permanent for the level-3
/// play permission and the look permission.
/// </summary>
internal sealed class ExileTopOfEventLibraryFaceDownEffect : EffectComponent
{
    public override string Id => "event-player-exile-top-face-down";

    public override string Describe() => "exile the top card of that player's library face down";

    public override void Resolve(EffectContext context)
    {
        if (context.Resolution.EventController?.Player is not { } player || !player.IsValid) return;
        var library = context.State.Zone(ZoneId.Of(ZoneKind.Library, player));
        if (library.Order.Count == 0) return;
        var top = library.Order[0];
        context.Runtime.MoveCard(top, ZoneId.Of(ZoneKind.Exile, player));
        var card = context.State.Cards.Get(top);
        card.IsFaceDown = true;
        card.Tags.Add(RogueClassExile.TagFor(context.Resolution.Source));
        context.Log(FormattableString.Invariant($"{player} exiles a card face down from the top of their library."));
    }
}

/// <summary>
/// "At the beginning of your upkeep, exile the top card of your library. For as long as it remains
/// exiled, it has "You may cast this card from exile as long as you've cast another spell this turn.""
/// (Monk Class level 3): the permission rides on the exiled card while it stays exiled.
/// </summary>
internal sealed class MonkExileTopEffect : EffectComponent
{
    public override string Id => "monk-exile-top";

    public override string Describe() => "exile the top card of your library; you may cast it from exile as long as you've cast another spell this turn";

    public override void Resolve(EffectContext context)
    {
        var library = context.State.Zone(ZoneId.Of(ZoneKind.Library, context.Controller));
        if (library.Order.Count == 0) return;
        var top = library.Order[0];
        context.Runtime.MoveCard(top, ZoneId.Of(ZoneKind.Exile, context.Controller));
        context.State.Cards.Get(top).Tags.Add(MonkClassExile.TagFor(context.Resolution.Source));
        context.Log($"{context.Controller} exiles {context.State.Cards.GetDefinition(top).Name}.");
    }
}

/// <summary>The cast-from-exile permission of Monk Class level 3, tagged on the exiled card itself.</summary>
internal static class MonkClassExile
{
    internal const string TagPrefix = "magic.monk-class:";

    internal static string TagFor(CardInstanceId source) =>
        string.Create(CultureInfo.InvariantCulture, $"{TagPrefix}{source.Value}");

    internal static bool Allows(MatchState state, CardInstance card, PlayerId player) =>
        card.Owner == player && card.Zone.Kind == ZoneKind.Exile
        && card.Tags.Any(tag => tag.StartsWith(TagPrefix, StringComparison.Ordinal))
        && SpellCastCounts.OfPlayer(state, player, noncreature: false, state.TurnNumber) > 0;

    internal static IEnumerable<CardInstanceId> Playable(MatchState state, PlayerId player) =>
        state.Cards.InZone(ZoneId.Of(ZoneKind.Exile, player))
            .Where(card => Allows(state, card, player)).Select(card => card.Id).ToArray();
}

/// <summary>
/// Rogue Class: level 1 exiles the top card face down linked to the Class; level 3 lets its
/// controller play cards exiled with it and spend mana as though it were mana of any color.
/// </summary>
internal static class RogueClassExile
{
    internal const string TagPrefix = "magic.rogue-class:";
    internal const string PlayLine = "You may play cards exiled with Rogue Class, and you may spend mana as through it were mana of any color to cast them.";

    internal static bool IsLine(string line) => line.Trim() == PlayLine;

    internal static string TagFor(CardInstanceId source) =>
        string.Create(CultureInfo.InvariantCulture, $"{TagPrefix}{source.Value}");

    private static CardInstanceId? SourceOf(CardInstance card) =>
        card.Tags.FirstOrDefault(tag => tag.StartsWith(TagPrefix, StringComparison.Ordinal)) is { } tag
        && long.TryParse(tag.AsSpan(TagPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? new CardInstanceId(value) : null;

    private static bool HoldsBand(MatchState state, CardInstance card, PlayerId player) =>
        SourceOf(card) is { } source && state.Cards.TryGet(source) is { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false } permanent
        && permanent.Controller == player
        && permanent.CounterTotal(LevelUp.Counter)
            >= ClassEnchantment.RequiredCounters(state.Cards.GetDefinition(source), PlayLine);

    internal static bool Allows(MatchState state, CardInstance card, PlayerId player) =>
        card.Zone.Kind == ZoneKind.Exile && HoldsBand(state, card, player);

    /// <summary>"You may look at it for as long as it remains exiled": the Rogue controller inspects the face-down card.</summary>
    internal static bool CanLook(MatchState state, CardInstance card, PlayerId viewer) =>
        card.IsFaceDown && card.Zone.Kind == ZoneKind.Exile
        && SourceOf(card) is { } source && state.Cards.TryGet(source) is { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false } permanent
        && permanent.Controller == viewer;

    internal static IEnumerable<CardInstanceId> Playable(MatchState state, PlayerId player) =>
        state.Cards.All()
            .Where(card => card.Zone.Kind == ZoneKind.Exile && Allows(state, card, player))
            .Select(card => card.Id).ToArray();
}

/// <summary>
/// Ninja Teen level 3: "Creature cards in your graveyard have sneak {3}{B}. You may cast creature
/// spells from your graveyard using their sneak abilities." The sneak cost is the printed one on a
/// hand card, the granted one on a graveyard creature card of the Ninja's controller at its band.
/// </summary>
internal static class NinjaTeenSneak
{
    internal const string GrantedLine = "Creature cards in your graveyard have sneak {3}{B}.";
    internal const string PermissionLine = "You may cast creature spells from your graveyard using their sneak abilities.";
    internal static readonly MagicMana.ManaCost GrantedCostValue = new(3, [MagicColors.Black]);

    internal static bool IsLine(string line) => line.Trim() is GrantedLine or PermissionLine;

    internal static MagicMana.ManaCost? GrantedCost(MatchState state, CardInstance card, PlayerId player)
    {
        if (card.Zone != ZoneId.Of(ZoneKind.Graveyard, player) || card.Owner != player) return null;
        if (!state.Cards.GetDefinition(card.Id).HasType(MagicCardTypes.Creature)) return null;
        return state.Battlefields
            .Where(permanent => permanent.Controller == player && !permanent.IsFaceDown)
            .Any(permanent =>
            {
                var definition = state.Cards.GetDefinition(permanent.Id);
                return definition.OracleText.Split('$').Select(field => field.Trim()).Contains(GrantedLine)
                    && permanent.CounterTotal(LevelUp.Counter)
                        >= ClassEnchantment.RequiredCounters(definition, GrantedLine);
            }) ? GrantedCostValue : null;
    }

    /// <summary>The sneak cost available for this card right now: printed from the hand, granted from the graveyard.</summary>
    internal static MagicMana.ManaCost? CostFor(MatchState state, CardInstance card, CardDefinition definition, PlayerId player) =>
        card.Zone.Kind == ZoneKind.Hand ? Sneak.CostOf(definition) : GrantedCost(state, card, player);
}

/// <summary>
/// Gourmand's Talent level 1: "During your turn, artifacts you control are Foods in addition to
/// their other types and have "{2}, {T}, Sacrifice this artifact: You gain 3 life.""
/// </summary>
internal static class GourmandTalent
{
    internal const string Line = "During your turn, artifacts you control are Foods in addition to their other types and have \"{2}, {T}, Sacrifice this artifact: You gain 3 life.\"";
    internal const string GrantedAbilityText = "{2}, {T}, Sacrifice this artifact: You gain 3 life.";

    internal static bool IsLine(string line) => line.Trim() == Line;

    /// <summary>Whether this permanent is a Food right now: an artifact its controller's Gourmand makes Food on their turn.</summary>
    internal static bool Applies(MatchState state, CardInstance card, IReadOnlyList<string> types)
    {
        if (card.IsFaceDown || card.Zone.Kind != ZoneKind.Battlefield) return false;
        if (!state.IsActivePlayer(card.Controller)) return false;
        if (!types.Contains(MagicCardTypes.Artifact, StringComparer.OrdinalIgnoreCase)) return false;
        return state.Battlefields.Any(permanent => permanent.Controller == card.Controller && !permanent.IsFaceDown
            && state.Cards.GetDefinition(permanent.Id).OracleText.Split('$').Select(field => field.Trim()).Contains(Line));
    }
}

/// <summary>
/// "You may sacrifice three other nonland permanents. If you do, return a creature card from your
/// graveyard to the battlefield with a finality counter on it" (Scavenger's Talent level 3): two
/// questions on resolution. The sacrifices are recorded on the source for this resolution (like
/// PileSplitEffect), so the return question is recomputed from the state like any other.
/// </summary>
internal sealed class ScavengerSacrificeReturnEffect : ResolutionChoiceEffect
{
    private const string TagPrefix = "magic.scavenger-return:";

    public override string Id => "scavenger-sacrifice-return";

    public override string Describe() => "you may sacrifice three other nonland permanents; if you do, return a creature card from your graveyard to the battlefield with a finality counter on it";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Sacrifice three other nonland permanents, then return a creature card from your graveyard to the battlefield with a finality counter on it.";

    internal override bool AutoSingle => true;

    private static string TagFor(AbilityResolution resolution) =>
        TagPrefix + resolution.Id.Value.ToString(CultureInfo.InvariantCulture);

    private static bool Returned(MatchState state, CardInstanceId source) =>
        state.Cards.TryGet(source)?.Tags.Any(tag => tag.StartsWith(TagPrefix, StringComparison.Ordinal)) == true;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        if (Returned(state, source))
            return [.. state.Cards.InZone(ZoneId.Of(ZoneKind.Graveyard, controller))
                .Where(card => state.Cards.GetDefinition(card.Id).HasType(MagicCardTypes.Creature))
                .OrderBy(card => card.Id.Value)
                .Select(card => new DecisionOption($"card:{card.Id.Value}", state.Cards.GetDefinition(card.Id).Name, card.Id)),
                new DecisionOption(DecisionOptions.Decline, "Return nothing")];
        var eligible = state.Battlefields
            .Where(card => card.Controller == controller && card.Id != source && !card.IsFaceDown
                && !MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land))
            .OrderBy(card => card.Id.Value).Select(card => card.Id).ToArray();
        var options = new List<DecisionOption>();
        for (var i = 0; i < eligible.Length; i++)
            for (var j = i + 1; j < eligible.Length; j++)
                for (var k = j + 1; k < eligible.Length; k++)
                {
                    var trio = new[] { eligible[i], eligible[j], eligible[k] };
                    options.Add(new DecisionOption("cards:" + string.Join(',', trio.Select(id => id.Value)),
                        string.Join(", ", trio.Select(id => state.Cards.GetDefinition(id).Name))));
                }
        options.Add(new DecisionOption(DecisionOptions.Decline, "Don't sacrifice anything"));
        return [.. options];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen]) return;
        if (chosen.StartsWith("cards:", StringComparison.Ordinal))
        {
            if (ParseCards(chosen) is not { } cards) return;
            foreach (var id in cards)
                if (state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } card || card.Controller != controller
                    || card.IsFaceDown || MagicRules.HasCurrentType(state, id, MagicCardTypes.Land)) return;
            Sacrifices.Together(runtime, cards);
            return;
        }
        if (state.Cards.All().FirstOrDefault(card => card.Tags.Any(tag => tag.StartsWith(TagPrefix, StringComparison.Ordinal))) is { } tagged)
            tagged.Tags.RemoveWhere(tag => tag.StartsWith(TagPrefix, StringComparison.Ordinal));
        if (!chosen.StartsWith("card:", StringComparison.Ordinal)
            || !long.TryParse(chosen.AsSpan("card:".Length), NumberStyles.None, CultureInfo.InvariantCulture, out var value))
            return;
        var returnedId = new CardInstanceId(value);
        if (state.Cards.TryGet(returnedId) is not { Zone.Kind: ZoneKind.Graveyard } returned || returned.Owner != controller
            || !state.Cards.GetDefinition(returnedId).HasType(MagicCardTypes.Creature)) return;
        runtime.MoveCardToBattlefieldWithCounters(returnedId, [(MagicCounters.Finality, 1)]);
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected is [var chosen] && ParseCards(chosen) is { Length: 3 }
            ? [new RecordReturnEffect(), this] : [];

    private static CardInstanceId[]? ParseCards(string chosen)
    {
        if (!chosen.StartsWith("cards:", StringComparison.Ordinal)) return null;
        var cards = new List<CardInstanceId>();
        foreach (var part in chosen["cards:".Length..].Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!long.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var value)) return null;
            cards.Add(new CardInstanceId(value));
        }
        return cards.Count == 3 ? [.. cards] : null;
    }

    /// <summary>Records the three sacrifices on the source for this resolution, before the return question.</summary>
    private sealed class RecordReturnEffect : EffectComponent
    {
        public override string Id => "scavenger-return-record";
        public override string Describe() => "record that three permanents were sacrificed";
        public override void Resolve(EffectContext context)
        {
            if (context.State.Cards.TryGet(context.Resolution.Source) is { } source)
                source.Tags.Add(TagFor(context.Resolution));
        }
    }
}
