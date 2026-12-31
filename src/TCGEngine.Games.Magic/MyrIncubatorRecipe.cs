// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The Mirrodin artifact's paid search, exile, token creation, and shuffle.</summary>
internal static class MyrIncubatorRecipe
{
    internal const string Name = "Myr Incubator";
    internal const string Printing = "myr-incubator|mirrodin";
    private const string Activation = Printing + ":ability";
    private const string LegacyText = "{6}, {tap}, Sacrifice Myr Incubator: Search your library for any number of artifact cards, exile them, then put that many 1/1 colorless Myr artifact creature tokens onto the battlefield. Then shuffle your library.";
    private const string OracleText = "{6}, {T}, Sacrifice this artifact: Search your library for any number of artifact cards, exile them, then create that many 1/1 colorless Myr artifact creature tokens. Then shuffle.";

    internal static TokenDefinitionSpec Token { get; } = TokenDefinitionReader.Read("Create a 1/1 colorless Myr artifact creature token.")
        ?? throw new InvalidOperationException("The Myr Incubator token could not be read.");

    private static bool Matches(string id, string name, string? set, string? number, string? mana, IReadOnlyList<string> types, string text) =>
        id == Printing && name == Name && set == "Mirrodin" && number == "212" && mana == "{6}"
        && types is [MagicCardTypes.Artifact] && text is LegacyText or OracleText;

    internal static bool Matches(CardDefinition card) => card.RulesText == card.OracleText && card.Keywords.Count == 0
        && card.ManaValue == 6 && card.ManaColors.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && Matches(card.Id, card.Name, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText);

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Matches(card.Id, card.Name, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText)
            || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null)
            return new([], [card.OracleText], []);
        return new([new ActivatedAbility(Activation, "Exile artifacts and create Myr",
            [new MagicManaCost(new(6, [])), new TapCost(), new SacrificeCost(1)], [], [new MyrIncubatorSearchEffect()], card.OracleText)], [], []);
    }

    internal static bool IsProgram(ICardAbility? ability) => ability is ActivatedAbility
    {
        Id: Activation, Text: LegacyText or OracleText, IsManaAbility: false, CanActivateOnSelf: true,
        Activation.Count: 0, Targets.Count: 0,
        Costs: [MagicManaCost { Cost: { Value: 6, Colors.Count: 0 } }, TapCost, SacrificeCost { Count: 1 }],
        Effects: [MyrIncubatorSearchEffect],
    };

    internal static bool Supports(CardDefinition card, ICardAbility ability) => Matches(card) && IsProgram(ability) && ability.Text == card.OracleText;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => pool.GetAbilities(card) is [var activation]
        && Supports(card, activation) && pool.GetManaCost(card) is { Value: 6, Colors.Count: 0 }
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.RuntimeTokenDefinitionOf(Token.DefinitionId) is not null;
}

internal sealed class MyrIncubatorSearchEffect()
    : EntryLibrarySearchEffect("artifact", optionalSearch: false, forActivation: true, revealSelected: false), IDeclaresCardDependency
{
    // The request caps this at the live number of eligible library cards, not an arbitrary constant.
    public override int MaximumCards => int.MaxValue;
    public IEnumerable<string> DefinitionIds { get { yield return MyrIncubatorRecipe.Token.DefinitionId; } }
    public override string Id => "entry-library-search:artifact:mandatory:activation:exile-any-create-myr";
    public override string Describe() => "exile any number of artifact cards from your library, create that many Myr tokens, then shuffle";

    internal static void Finish(EffectContext context, IReadOnlyList<CardInstanceId> cards)
    {
        if (cards.Count > 0)
        {
            context.Runtime.ExileCardsTogether(cards);
            new BattlefieldTokenGroupEffect(MyrIncubatorRecipe.Token.DefinitionId, cards.Count).Resolve(context);
        }
        context.Runtime.Shuffle(ZoneId.Of(ZoneKind.Library, context.Controller));
    }
}
