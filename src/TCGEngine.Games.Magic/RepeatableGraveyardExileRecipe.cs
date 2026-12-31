// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete printed programs with repeatable single-card graveyard exile.</summary>
internal static class RepeatableGraveyardExileRecipe
{
    private const string Wretch = "Withered Wretch", Heretic = "Thraben Heretic", Steamclaw = "Steamclaw", Heirloom = "Honored Heirloom";
    private const string Exile = ":exile_graveyard_card", Sacrifice = ":sacrifice_exile_graveyard_card", Mana = ":tap_mana";
    private const string Card = ": Exile target card from a graveyard.", Creature = ": Exile target creature card from a graveyard.";
    private const string ManaText = "{T}: Add one mana of any color.", HeirloomExile = "{2}, {T}" + Card;

    internal static bool Knows(string name) => name is Wretch or Heretic or Steamclaw or Heirloom;

    private static bool MatchesPrinting(string name, string id, string set, string number) =>
        id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set) && (name, set, number) is
            ((Wretch, "Legions", "86") or (Wretch, "Planechase", "45") or (Wretch, "Time Spiral Timeshifted", "54")
            or (Wretch, "Friday Night Magic", "43")
            or (Heretic, "Dark Ascension", "26") or (Heretic, "Duel Decks: Blessed vs. Cursed", "20")
            or (Steamclaw, "Odyssey", "310") or (Heirloom, "Innistrad: Crimson Vow", "257"));

    private static bool MatchesBody(string name, string? price, IReadOnlyList<string> types) => name switch
    {
        Wretch => price == "{B}{B}" && types is [MagicCardTypes.Creature, "Zombie Cleric"],
        Heretic => price == "{1}{W}" && types is [MagicCardTypes.Creature, "Human Wizard"],
        Steamclaw => price == "{2}" && types is [MagicCardTypes.Artifact],
        Heirloom => price == "{3}" && types is [MagicCardTypes.Artifact],
        _ => false,
    };

    private static bool IsCreature(string name) => name is Wretch or Heretic;

    private static string[]? ReadFields(string name, string text)
    {
        var fields = text.Split('$');
        return name switch
        {
            Wretch when fields is ["{1}" + Card] => fields,
            Heretic when fields is ["{tap}" + Creature or "{T}" + Creature] => fields,
            Steamclaw when fields is ["{3}, {tap}" + Card or "{3}, {T}" + Card,
                "{1}, Sacrifice Steamclaw" + Card or "{1}, Sacrifice this artifact" + Card] => fields,
            Heirloom when fields is [ManaText, HeirloomExile] => fields,
            _ => null,
        };
    }

    internal static bool HasPrintedProgram(XmageCard card) => MatchesBody(card.Name, card.ManaCost,
            XmageLegacyOracleCorrections.ReadTypes(card, card.Types))
        && card.Power == (IsCreature(card.Name) ? "2" : string.Empty) && card.Toughness == card.Power && card.Loyalty is null
        && MatchesPrinting(card.Name, card.Id, card.SetName, card.CollectorNumber) && ReadFields(card.Name, card.OracleText) is not null;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!HasPrintedProgram(card) || ReadFields(card.Name, card.OracleText) is not { } fields)
            return new([], [card.OracleText], []);
        var exile = BuildExile(card.Id, Exile, fields[card.Name == Heirloom ? 1 : 0], card.Name switch
        {
            Wretch => [new ResourceCost(MagicResources.Mana, 1)],
            Heretic => [new TapCost()],
            Steamclaw => [new ResourceCost(MagicResources.Mana, 3), new TapCost()],
            _ => [new ResourceCost(MagicResources.Mana, 2), new TapCost()],
        }, card.Name == Heretic);
        return card.Name switch
        {
            Steamclaw => new([exile, BuildExile(card.Id, Sacrifice, fields[1],
                [new ResourceCost(MagicResources.Mana, 1), new SacrificeCost(1)], false)], [], []),
            Heirloom => new([new ActivatedAbility(card.Id + Mana, "Tap for mana", [new TapCost()], [],
                [new AddAnyManaEffect()], fields[0], isManaAbility: true), exile], [], []),
            _ => new([exile], [], []),
        };
    }

    private static ActivatedAbility BuildExile(string id, string suffix, string text, ICost[] costs, bool creatureOnly) =>
        new(id + suffix, text[..^1], costs,
            [creatureOnly ? MagicTargets.CreatureCardInAnyGraveyard : MagicTargets.CardInAnyGraveyard], [new ExileEffect()], text);

    internal static bool SupportsSelected(CardDefinition card, ICardAbility ability) => ReadFields(card.Name, card.OracleText) is { } fields
        && MatchesAbility(card, ability, fields);

    private static bool MatchesAbility(CardDefinition card, ICardAbility ability, string[] fields)
    {
        if (ability is not ActivatedAbility { CanActivateOnSelf: true, Activation.Count: 0 } activation) return false;
        if (card.Name == Heirloom && ability.Id == card.Id + Mana)
            return ability.Text == fields[0] && activation is { IsManaAbility: true, Costs: [TapCost], Targets.Count: 0,
                Effects: [AddAnyManaEffect { Amount: 1 } output] } && output.Choices.SequenceEqual(AddAnyManaEffect.AllColours);
        if (activation is not { IsManaAbility: false, Targets: [var target], Effects: [ExileEffect] }
            || !ReferenceEquals(target, card.Name == Heretic ? MagicTargets.CreatureCardInAnyGraveyard : MagicTargets.CardInAnyGraveyard))
            return false;
        if (card.Name == Steamclaw && ability.Id == card.Id + Sacrifice)
            return ability.Text == fields[1] && activation.Costs is
                [ResourceCost { ResourceType: MagicResources.Mana, Amount: 1 }, SacrificeCost { Count: 1 }];
        return ability.Id == card.Id + Exile && ability.Text == fields[card.Name == Heirloom ? 1 : 0] && (card.Name switch
        {
            Wretch => activation.Costs is [ResourceCost { ResourceType: MagicResources.Mana, Amount: 1 }],
            Heretic => activation.Costs is [TapCost],
            Steamclaw => activation.Costs is [ResourceCost { ResourceType: MagicResources.Mana, Amount: 3 }, TapCost],
            Heirloom => activation.Costs is [ResourceCost { ResourceType: MagicResources.Mana, Amount: 2 }, TapCost],
            _ => false,
        });
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition card)
    {
        var size = IsCreature(card.Name) ? 2 : 0;
        if (!MatchesBody(card.Name, card.PrintedManaCost, card.Types) || card.Stats.Power != size || card.Stats.Toughness != size
            || card.Stats.Extra.Count != 0 || card.RulesText != card.OracleText || card.Keywords.Count != 0
            || card.SetCode is not { } set || card.CollectorNumber is not { } number || !MatchesPrinting(card.Name, card.Id, set, number)
            || ReadFields(card.Name, card.OracleText) is not { } fields || !ExactPrice(card.Name, pool.GetManaCost(card))
            || card.Costs is not [MagicManaCost direct] || !ExactPrice(card.Name, direct.Cost)
            || pool.CostsEntryOf(card.Id) is not [MagicManaCost registered] || !ExactPrice(card.Name, registered.Cost)
            || MagicCardPool.StaticEffectsOf(card).Count != 0 || pool.GetTargetSpecs(card).Count != 0
            || pool.TargetsEntryOf(card.Id).Count != 0 || pool.SpellEntryOf(card.Id) is not null)
            return false;
        var abilities = pool.GetAbilities(card);
        return abilities.Count == fields.Length && abilities.Select(a => a.Id).Distinct(StringComparer.Ordinal).Count() == fields.Length
            && abilities.All(a => MatchesAbility(card, a, fields));
    }

    private static bool ExactPrice(string name, MagicMana.ManaCost cost) => name switch
    {
        Wretch => cost is { Value: 0, Colors: [MagicColors.Black, MagicColors.Black] },
        Heretic => cost is { Value: 1, Colors: [MagicColors.White] },
        Steamclaw => cost is { Value: 2, Colors.Count: 0 },
        Heirloom => cost is { Value: 3, Colors.Count: 0 },
        _ => false,
    };
}
