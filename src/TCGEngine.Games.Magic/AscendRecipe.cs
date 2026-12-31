// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class AscendRecipe
{
    private const string Charger = "Dusk Charger";
    private const string Secrets = "Secrets of the Golden City";
    private const string Key = CityBlessing.Key;
    private const string Ascend = "Ascend (If you control ten or more permanents, you get the city's blessing for the rest of the game.)";
    private const string SecretsText = Ascend + "$Draw two cards. If you have the city's blessing, draw three cards instead.";

    private const string ChargerText = Ascend + "$Dusk Charger gets +2/+2 as long as you have the city's blessing.";
    internal static bool Knows(string name) => name is Secrets or Charger;
    private static bool IsCharger(CardDefinition card) => card.Name == Charger && card.OracleText == ChargerText
        && card.RulesText == ChargerText && card.Types is [MagicCardTypes.Creature, "Horse"] && card.PrintedManaCost == "{3}{B}"
        && card.Stats is { Power: 3, Toughness: 3, Extra.Count: 0 } && card.Keywords.Count == 0;

    private static bool IsSecrets(CardDefinition card) => card.Name == Secrets && card.OracleText == SecretsText
        && card.RulesText == SecretsText && card.Types is [MagicCardTypes.Sorcery] && card.PrintedManaCost == "{1}{U}{U}"
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && card.Keywords.Count == 0;

    internal static ICardAbility? ReadSpell(CardDefinition card)
    {
        if (IsSecrets(card)) return new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
            [new MagicManaCost(new MagicMana.ManaCost(1, [MagicColors.Blue, MagicColors.Blue]))], [],
            [new AscendEffect(), new DrawCardsEffect(new SecretsDrawCount())], card.OracleText);
        // Ascend on a permanent is static, not a spell instruction or a trigger on the stack.
        if (IsCharger(card)) return new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
            [new MagicManaCost(new MagicMana.ManaCost(3, [MagicColors.Black]))], [], [], card.OracleText);
        return null;
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition card)
    {
        if (pool.GetAbilities(card).Count != 0 || pool.GetTargetSpecs(card).Count != 0 || MagicCardPool.StaticEffectsOf(card).Count != 0
            || pool.SpellEntryOf(card.Id) is not ActivatedAbility { IsManaAbility: false, Activation.Count: 0, Targets.Count: 0,
                Costs: [MagicManaCost price] } spell || spell.Id != card.Id + ":spell" || spell.Text != card.OracleText) return false;
        var mana = pool.GetManaCost(card);
        if (price.Cost.Value != mana.Value || !price.Cost.Colors.SequenceEqual(mana.Colors)) return false;
        return IsSecrets(card) && mana is { Value: 1, Colors: [MagicColors.Blue, MagicColors.Blue] }
                && spell.Effects is [AscendEffect, DrawCardsEffect { Who: null, Value: SecretsDrawCount }]
            || IsCharger(card) && mana is { Value: 3, Colors: [MagicColors.Black] } && spell.Effects.Count == 0;
    }

    // CR 702.131b: arrival changes the board before entry triggers and before any SBA.
    internal static void OnBattlefieldArrival(MatchState state, PlayerId controller, IEffectRuntime runtime) =>
        Check(state, controller, runtime, needsPermanentSource: true);

    private static void Check(MatchState state, PlayerId controller, IEffectRuntime runtime, bool needsPermanentSource)
    {
        var battlefield = state.Zone(ZoneId.Battlefield);
        if (battlefield.Count < 10 || state.Player(controller).Resources[Key] > 0) return;
        int count = 0;
        bool hasAscend = !needsPermanentSource;
        foreach (var id in battlefield.Order)
        {
            var permanent = state.Cards.Get(id);
            if (permanent.Controller != controller) continue;
            ++count;
            hasAscend = hasAscend || (!permanent.IsFaceDown && CityBlessing.HasAscend(state.Cards.GetDefinition(id)));
            if (count < 10 || !hasAscend) continue;
            state.Player(controller).Resources.Set(Key, 1);
            runtime.Log($"{controller} gets the city's blessing.");
            return;
        }
    }

    // CR 702.131a,c: only a resolving ascend instruction checks the threshold here. A designation
    // belongs to the player for the rest of the game; it is not a counter or a permanent's ability.
    private sealed class AscendEffect : EffectComponent
    {
        public override string Id => "ascend";
        public override string Describe() => "ascend";
        public override void Resolve(EffectContext ctx) => Check(ctx.State, ctx.Controller, ctx.Runtime, needsPermanentSource: false);
    }

    private sealed record SecretsDrawCount : IDynamicValue
    {
        public int Amount(MatchState state, AbilityResolution resolution) => state.Player(resolution.Controller).Resources[Key] > 0 ? 3 : 2;
        public string Describe() => "2 (3 with the city's blessing)";
    }
}
