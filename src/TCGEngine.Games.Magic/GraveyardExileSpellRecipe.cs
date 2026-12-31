// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete single-target graveyard exile spells with fixed follow-up instructions.</summary>
internal static class GraveyardExileSpellRecipe
{
    private const string Card = "Exile target card from a graveyard.";
    private const string Creature = "Exile target creature card from a graveyard.";
    private const string OldZombieText = "Put a 2/2 black Zombie creature token onto the battlefield.";
    private const string ZombieText = "Create a 2/2 black Zombie creature token.";
    private const string BlackCost = "{B}";
    private static readonly MagicMana.ManaCost Price = new(0, [MagicColors.Black]);
    private static readonly string ZombieId = TokenDefinitionReader.Read(ZombieText)!.DefinitionId;

    private enum Tail { Draw, GainThree, Zombie, ZombieAndGainTwo }

    private sealed record Program(string Type, TargetSpec Target, Tail AfterExile,
        IReadOnlyList<string> Texts, IReadOnlyList<(string Set, string Number)> Printings);

    private static readonly Dictionary<string, Program> Programs = new(StringComparer.Ordinal)
    {
        ["Cremate"] = new(MagicCardTypes.Instant, MagicTargets.CardInAnyGraveyard, Tail.Draw,
            [Card + "$Draw a card."], [("Guildpact", "45"), ("Invasion", "96"), ("Return to Ravnica", "59")]),
        ["Shadowfeed"] = new(MagicCardTypes.Instant, MagicTargets.CardInAnyGraveyard, Tail.GainThree,
            [Card + " You gain 3 life."], [("Shards of Alara", "86")]),
        ["Vile Rebirth"] = new(MagicCardTypes.Instant, MagicTargets.CreatureCardInAnyGraveyard, Tail.Zombie,
            [Creature + " " + OldZombieText, Creature + " " + ZombieText], [("Magic 2013", "115"), ("Magic 2014", "121")]),
        ["Shamble Back"] = new(MagicCardTypes.Sorcery, MagicTargets.CreatureCardInAnyGraveyard, Tail.ZombieAndGainTwo,
            [Creature + " " + OldZombieText + " You gain 2 life.", Creature + " " + ZombieText + " You gain 2 life."],
            [("Shadows over Innistrad", "134")]),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static Program? Match(CardDefinition definition) => Programs.TryGetValue(definition.Name, out var program)
        && definition.Types.SequenceEqual([program.Type], StringComparer.Ordinal) && definition.PrintedManaCost == BlackCost
        && definition.ManaValue == 0 && definition.ManaColors is ["Black" or "B"]
        && definition.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && definition.Keywords.Count == 0
        && definition.OracleText == definition.RulesText && program.Texts.Contains(definition.OracleText)
        && definition.SetCode is { } set && definition.CollectorNumber is { } number && program.Printings.Contains((set, number))
        && definition.Id == XmageCard.Slug(definition.Name) + "|" + XmageCard.Slug(set)
        ? program : null;

    internal static ICardAbility? ReadSpell(CardDefinition definition)
    {
        if (Match(definition) is not { } program) return null;
        IEffect[] effects = program.AfterExile switch
        {
            Tail.Draw => [new ExileEffect(), new DrawCardsEffect(1)],
            Tail.GainThree => [new ExileEffect(), new ChangeLifeEffect(3)],
            Tail.Zombie => [new ExileEffect(), new CreateTokenEffect(ZombieId)],
            Tail.ZombieAndGainTwo => [new ExileEffect(), new CreateTokenEffect(ZombieId), new ChangeLifeEffect(2)],
            _ => throw new InvalidOperationException("Unknown graveyard exile spell program."),
        };
        return new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            [new MagicManaCost(Price)], [program.Target], effects, definition.OracleText);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Match(definition) is { } program
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility { IsManaAbility: false, Activation.Count: 0 } spell
        && spell.Id == definition.Id + ":spell" && spell.Text == definition.OracleText
        && spell.Targets is [var target] && ReferenceEquals(target, program.Target)
        && pool.GetTargetSpecs(definition) is [var registered] && ReferenceEquals(registered, target)
        && spell.Costs is [MagicManaCost spellCost] && ExactPrice(spellCost.Cost)
        && ExactPrice(pool.GetManaCost(definition)) && pool.GetAbilities(definition).Count == 0
        && MagicCardPool.StaticEffectsOf(definition).Count == 0 && MatchesEffects(spell.Effects, program.AfterExile);

    private static bool ExactPrice(MagicMana.ManaCost cost) => cost is { Value: 0, Colors: [MagicColors.Black] };

    private static bool MatchesEffects(IReadOnlyList<IEffect> effects, Tail tail) => tail switch
    {
        Tail.Draw => effects is [ExileEffect, DrawCardsEffect { Count: 1, Who: null }],
        Tail.GainThree => effects is [ExileEffect, ChangeLifeEffect { Value: StaticValue { Value: 3 }, Who: null }],
        Tail.Zombie => effects is [ExileEffect, CreateTokenEffect token] && IsZombie(token),
        Tail.ZombieAndGainTwo => effects is [ExileEffect, CreateTokenEffect token,
            ChangeLifeEffect { Value: StaticValue { Value: 2 }, Who: null }] && IsZombie(token),
        _ => false,
    };

    private static bool IsZombie(CreateTokenEffect effect) => effect.TokenDefinitionId == ZombieId && effect is
        { Amount: StaticValue { Value: 1 }, Tapped: false, CounterType: null, CounterAmount: null };
}
