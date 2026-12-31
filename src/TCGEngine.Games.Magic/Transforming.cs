// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Transforming double-faced cards (CR 712, CR 701.28): the card in a deck is its front face; "transform ~" turns the
/// permanent to its other face (<see cref="CardInstance.ShowFace"/>). It stays the same object - counters, damage, tapped
/// state and effects stay with it - and it turns back to its front when it leaves the battlefield (CR 712.8a).
/// </summary>
internal static partial class Transforming
{
    /// <summary>Whether this row is either face of a transforming double-faced card.</summary>
    internal static bool IsFace(string name, string? set, string? number) =>
        BundledMagicCatalogue.TransformPair(set, number) is { } pair && (pair.Front == name || pair.Back == name);

    /// <summary>The id of the other face of a transforming card's face, or null.</summary>
    internal static string? OtherFaceId(CardDefinition face) =>
        string.IsNullOrEmpty(face.SetCode) || BundledMagicCatalogue.TransformPair(face.SetCode, face.CollectorNumber) is not { } pair
            ? null
            : face.Name == pair.Front ? XmageCard.Slug(pair.Back) + "|" + XmageCard.Slug(face.SetCode)
            : face.Name == pair.Back ? XmageCard.Slug(pair.Front) + "|" + XmageCard.Slug(face.SetCode) : null;

    internal static bool IsBack(CardDefinition face) =>
        BundledMagicCatalogue.TransformPair(face.SetCode, face.CollectorNumber) is { } pair && pair.Back == face.Name;

    /// <summary>"Transform ~." / "Transform this creature." as a whole effect sentence.</summary>
    internal static bool IsTransformSentence(string text, string name) =>
        text.Trim() is var trimmed && (trimmed == $"Transform {name}." || SelfReference().IsMatch(trimmed));

    [GeneratedRegex(@"\ATransform (?:this (?:creature|artifact|enchantment|land|permanent)|it)\.\z")]
    private static partial Regex SelfReference();

    private const string EachUpkeep = "At the beginning of each upkeep, ";

    /// <summary>The werewolf upkeep triggers (Innistrad): no spells last turn, or a player cast two or more.</summary>
    internal static TriggeredAbility? ReadUpkeepTrigger(XmageCard card, string text, int index)
    {
        var line = text.Trim();
        if (!IsFace(card.Name, card.SetName, card.CollectorNumber) || !line.StartsWith(EachUpkeep, StringComparison.Ordinal)) return null;
        var rest = line[EachUpkeep.Length..];
        SpellsLastTurnCondition? condition = null;
        foreach (var (clause, twoOrMore) in Clauses)
            if (rest.StartsWith(clause, StringComparison.Ordinal)) { condition = new(twoOrMore); rest = rest[clause.Length..]; break; }
        if (condition is null || !IsTransformSentence(rest[..1].ToUpperInvariant() + rest[1..], card.Name)) return null;
        return new TriggeredAbility($"{card.Id}:trigger{index}", "Transform at the beginning of each upkeep", TriggerType.OnTurnStart,
            [], [], [new TransformSelfEffect()], line, [condition], needsOnBattlefield: true, step: nameof(MagicPhase.Upkeep));
    }

    private static readonly (string Clause, bool TwoOrMore)[] Clauses =
    [
        ("if no spells were cast last turn, ", false),
        ("if a player cast two or more spells last turn, ", true),
    ];

    internal static bool SupportsTrigger(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnTurnStart, Step: nameof(MagicPhase.Upkeep), Targets.Count: 0, Costs.Count: 0,
            Effects: [TransformSelfEffect], Conditions: [SpellsLastTurnCondition] }
        && ability.Text.StartsWith(EachUpkeep, StringComparison.Ordinal)
        && IsFace(definition.Name, definition.SetCode, definition.CollectorNumber)
        && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text);

    // Spells cast are counted per player in the player's resources (snapshotted with them): the turn of the count, the count,
    // and the count of the turn before that.
    private const string TurnKey = "magic.spells-cast.turn";
    private const string CountKey = "magic.spells-cast.count";
    private const string PreviousKey = "magic.spells-cast.previous";
    private const string PreviousTurnKey = "magic.spells-cast.previous-turn";

    internal static void RecordSpellCast(MatchState state, PlayerId player)
    {
        var resources = state.Player(player).Resources;
        var turn = resources[TurnKey];
        if (turn != state.TurnNumber)
        {
            if (resources[CountKey] > 0)
            {
                resources.Set(PreviousKey, resources[CountKey]);
                resources.Set(PreviousTurnKey, turn);
            }
            resources.Set(CountKey, 0);
            resources.Set(TurnKey, state.TurnNumber);
        }
        resources.Set(CountKey, resources[CountKey] + 1);
    }

    /// <summary>How many spells the player cast during the previous turn.</summary>
    internal static int CastLastTurn(MatchState state, PlayerId player)
    {
        var resources = state.Player(player).Resources;
        var last = state.TurnNumber - 1;
        if (resources[TurnKey] == last) return resources[CountKey];
        return resources[PreviousTurnKey] == last && resources[TurnKey] == state.TurnNumber ? resources[PreviousKey] : 0;
    }
}

/// <summary>"Exile this Saga, then return it to the battlefield transformed under your control."
/// (the transforming Sagas' third chapter): the card leaves to exile as its front face, then comes
/// back showing its back face as a new object (CR 712.8a, 400.7).</summary>
internal sealed class ExileAndReturnTransformedEffect : EffectComponent
{
    public override string Id => "exile-return-transformed";
    public override string Describe() => "exile this Saga, then return it to the battlefield transformed";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } card) return;
        if (Transforming.OtherFaceId(context.State.Cards.GetDefinition(card.Id)) is not { } back) return;
        context.Runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Exile, card.Owner));
        card.ShowFace(back);
        context.Runtime.MoveCard(card.Id, ZoneId.Battlefield);
    }
}

/// <summary>"if no spells were cast last turn" / "if a player cast two or more spells last turn" (intervening, CR 603.4).</summary>
internal sealed class SpellsLastTurnCondition(bool twoOrMore) : ICondition
{
    internal bool TwoOrMore { get; } = twoOrMore;

    public bool IsMet(EffectContext context) => TwoOrMore
        ? context.State.Players.Any(player => Transforming.CastLastTurn(context.State, player.Id) >= 2)
        : context.State.Players.All(player => Transforming.CastLastTurn(context.State, player.Id) == 0);

    public string Describe() => TwoOrMore ? "a player cast two or more spells last turn" : "no spells were cast last turn";
}

/// <summary>Transforms the source permanent to its other face (CR 701.28).</summary>
internal sealed class TransformSelfEffect : EffectComponent
{
    public override string Id => "transform_self";
    public override string Describe() => "transform this permanent";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } card) return;
        if (Transforming.OtherFaceId(context.State.Cards.GetDefinition(card.Id)) is not { } other
            || !context.State.Cards.TryGetDefinition(other, out var face)) return;
        card.ShowFace(other);
        context.Log($"It transforms into {face.Name}.");
        // "As this creature transforms into ~, you get an emblem with ..." (Sephiroth): the
        // emblem is granted as the face turns up (CR 114.1; no intervening trigger object).
        if (Emblems.TransformTextOf(face) is { } emblemText)
            Emblems.Grant(context.State, context.Runtime, card.Controller, emblemText);
    }
}

public sealed partial class MagicCardPool
{
    private readonly Dictionary<string, CardDefinition?> _playableTransformBacks = new(StringComparer.Ordinal);

    /// <summary>The back face of a transforming front, if that face is itself supported.</summary>
    internal CardDefinition? PlayableTransformBackOf(CardDefinition front)
    {
        if (BundledMagicCatalogue.TransformPair(front.SetCode, front.CollectorNumber) is not { } pair || pair.Front != front.Name) return null;
        lock (_playableTransformBacks)
            if (_playableTransformBacks.TryGetValue(front.Id, out var known)) return known;
        var back = Transforming.OtherFaceId(front) is { } id && DefinitionEntry(id) is { } face
            && DeckAuditor.ClassifyFace(this, face) is CardSupport.Supported or CardSupport.Vanilla ? face : null;
        lock (_playableTransformBacks) _playableTransformBacks[front.Id] = back;
        return back;
    }

    internal CardDefinition? TransformFrontOf(CardDefinition back) =>
        Transforming.IsBack(back) && Transforming.OtherFaceId(back) is { } id ? DefinitionEntry(id) : null;
}
