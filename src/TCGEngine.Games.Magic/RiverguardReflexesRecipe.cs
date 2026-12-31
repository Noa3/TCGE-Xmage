// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Riverguard's complete single-target stat, first-strike and untap program.</summary>
internal static class RiverguardReflexesRecipe
{
    internal const string Name = "Riverguard's Reflexes";
    private const string Cost = "{1}{W}";
    private const string Bonus = "Target creature gets +2/+2 and gains first strike until end of turn.";
    private static readonly MagicMana.ManaCost Price = new(1, [MagicColors.White]);

    private static bool MatchesText(string text) => text is Bonus + " Untap it." or Bonus + "$Untap it.";

    internal static OracleInterpreter.Result ReadOracle(XmageCard card) => new([], card.ManaCost == Cost
        && card.Types.SequenceEqual([MagicCardTypes.Instant]) && string.IsNullOrEmpty(card.Power)
        && string.IsNullOrEmpty(card.Toughness) && MatchesText(card.OracleText) ? [] : [card.OracleText], []);

    private static bool Matches(CardDefinition definition) => definition.Name == Name
        && definition.PrintedManaCost == Cost && definition.Types.SequenceEqual([MagicCardTypes.Instant])
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
        && definition.Keywords.Count == 0 && MatchesText(definition.OracleText);

    internal static ICardAbility? ReadSpell(CardDefinition definition) => Matches(definition)
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + Name,
            [new MagicManaCost(Price)], [MagicTargets.Creature],
            [new ModifyStatsEffect(2, 2, "until end of turn"),
                new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.FirstStrike),
                new UntapTargetEffect()], definition.OracleText)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Matches(definition)
        && pool.GetAbilities(definition).Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility { IsManaAbility: false, Activation.Count: 0 } spell
        && spell.Id == definition.Id + ":spell" && spell.Text == definition.OracleText
        && spell.Targets is [var target] && ReferenceEquals(target, MagicTargets.Creature)
        && pool.GetTargetSpecs(definition).SequenceEqual(spell.Targets)
        && spell.Costs is [MagicManaCost mana] && IsPrice(mana.Cost) && IsPrice(pool.GetManaCost(definition))
        && spell.Effects is [ModifyStatsEffect { Power: 2, Toughness: 2, DurationText: "until end of turn" },
            GrantKeywordUntilEndOfTurnEffect { Subject: KeywordGrantSubject.Target, TargetSlot: 0 } grant,
            UntapTargetEffect { Another: false }]
        && grant.Keywords.SequenceEqual([MagicKeywords.FirstStrike]);

    private static bool IsPrice(MagicMana.ManaCost price) => price.Value == Price.Value && price.Colors.SequenceEqual(Price.Colors);
}
