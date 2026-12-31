// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class AetherSpellbombRecipe
{
    internal const string Name = "Aether Spellbomb";
    private const string LegacyName = "&AElig;ther Spellbomb";
    // Keep the first (bounce) ID from the formerly admitted Jumpstart printings.
    private const string BounceSuffix = ":ability";
    private const string DrawSuffix = ":sacrifice_draw";
    private static readonly MagicMana.ManaCost Blue = new(0, [MagicColors.Blue]);
    private static readonly MagicMana.ManaCost Generic = new(1, []);

    private static string? SelfReference(string id, string? set, string? number) => (id, set, number) switch
    {
        ("aether-spellbomb|archenemy", "Archenemy", "102")
            or ("aether-spellbomb|duel-decks-elspeth-vs-tezzeret", "Duel Decks: Elspeth vs. Tezzeret", "61")
            or ("aether-spellbomb|mirrodin", "Mirrodin", "141")
            or ("aether-spellbomb|modern-masters", "Modern Masters", "196") => LegacyName,
        ("aether-spellbomb|jumpstart", "Jumpstart", "456")
            or ("aether-spellbomb|jumpstart-2022", "Jumpstart 2022", "752") => Name,
        _ => null,
    };

    private static bool Text(string text, string? self, out string[] fields)
    {
        fields = text.Split('$');
        return self is not null && fields is [var bounce, var draw]
            && bounce == $"{{U}}, Sacrifice {self}: Return target creature to its owner's hand."
            && draw == $"{{1}}, Sacrifice {self}: Draw a card.";
    }

    internal static OracleInterpreter.Result Read(XmageCard card) => card.Name == Name
        && card.Rarity == "C" && card.ManaCost == "{1}" && card.Types is [MagicCardTypes.Artifact]
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        && Text(card.OracleText, SelfReference(card.Id, card.SetName, card.CollectorNumber), out var fields)
        ? new([
            new ActivatedAbility(card.Id + BounceSuffix, "Return target creature", [new MagicManaCost(Blue), new SacrificeCost(1)],
                [MagicTargets.Creature], [new ReturnToHandEffect()], fields[0]),
            new ActivatedAbility(card.Id + DrawSuffix, "Draw a card", [new MagicManaCost(Generic), new SacrificeCost(1)],
                [], [new DrawCardsEffect(1)], fields[1]),
        ], [], [])
        : new([], [card.OracleText], []);

    private static bool Matches(CardDefinition card, out string[] fields) =>
        Text(card.OracleText, SelfReference(card.Id, card.SetCode, card.CollectorNumber), out fields)
        && card.Name == Name && card.Rarity == "C" && card.Types is [MagicCardTypes.Artifact]
        && card.PrintedManaCost == "{1}" && card.ManaValue == 1 && card.ManaColors.Count == 0
        && card.RulesText == card.OracleText && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 };

    internal static bool IsBounce(ICardAbility? ability) => ability is ActivatedAbility
        { CanActivateOnSelf: true, IsManaAbility: false, Activation.Count: 0,
          Costs: [MagicManaCost { Cost: { Value: 0, Colors: [MagicColors.Blue] } }, SacrificeCost { Count: 1 }],
          Targets: [var target], Effects: [ReturnToHandEffect { ToController: false }] }
        && ReferenceEquals(target, MagicTargets.Creature)
        && ability.Id.StartsWith("aether-spellbomb|", StringComparison.Ordinal)
        && ability.Id.EndsWith(BounceSuffix, StringComparison.Ordinal);

    internal static string? Source(ICardAbility ability) => IsBounce(ability) ? ability.Id[..^BounceSuffix.Length]
        : ability is ActivatedAbility && ability.Id.StartsWith("aether-spellbomb|", StringComparison.Ordinal)
            && ability.Id.EndsWith(DrawSuffix, StringComparison.Ordinal) ? ability.Id[..^DrawSuffix.Length] : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card, out var fields)
        && pool.GetManaCost(card) is { Value: 1, Colors.Count: 0 }
        && card.Costs is [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }]
        && pool.CostsEntryOf(card.Id) is [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }]
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && pool.SpellEntryOf(card.Id) is null && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetAbilities(card) is [ActivatedAbility bounce, ActivatedAbility draw]
        && bounce.Id == card.Id + BounceSuffix && bounce.Text == fields[0] && IsBounce(bounce)
        && draw.Id == card.Id + DrawSuffix && draw.Text == fields[1]
        && draw is { CanActivateOnSelf: true, IsManaAbility: false, Activation.Count: 0, Targets.Count: 0,
            Costs: [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }, SacrificeCost { Count: 1 }],
            Effects: [DrawCardsEffect { Count: 1, Who: null }] };
}
