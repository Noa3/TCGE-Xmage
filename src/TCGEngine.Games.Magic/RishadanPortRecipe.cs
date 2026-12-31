// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed class BattlefieldLandTargetSpec : ITargetSpec
{
    public bool IsLegalTarget(MatchState state, CardInstanceId id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
        && MagicRules.HasCurrentType(state, id, MagicCardTypes.Land);
    public IReadOnlyList<CardInstanceId> GetLegalTargets(MatchState state, PlayerId chooser) => state.Battlefields
        .Where(card => IsLegalTarget(state, card.Id)).Select(card => card.Id).ToArray();
    public string Describe() => "target land";
}

internal static class RishadanPortRecipe
{
    internal static string[] Fields(string text) => text.Trim().Split('$', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    internal static bool CompleteText(string text)
    {
        var fields = Fields(text);
        return fields.Length == 2 && fields[0] is "{T}: Add {C}." or "{tap}: Add {C}."
            && fields[1] is "{1}, {T}: Tap target land." or "{1}, {tap}: Tap target land.";
    }
    internal static IReadOnlyList<ICardAbility>? Read(XmageCard card)
    {
        if (card.Name != "Rishadan Port" || card.ManaCost != "" || !card.Types.SequenceEqual(new[] { MagicCardTypes.Land }) || !CompleteText(card.OracleText)) return null;
        var fields = Fields(card.OracleText);
        return new ICardAbility[] {
            new ActivatedAbility(card.Id + ":tap_mana", "Add {C}", new ICost[] { new TapCost() }, Array.Empty<ITargetSpec>(),
                new IEffect[] { new AddManaEffect(MagicColors.Colorless) }, fields[0], isManaAbility: true),
            new ActivatedAbility(card.Id + ":tap_land", "Tap a land", new ICost[] { new ResourceCost("mana", 1), new TapCost() },
                new ITargetSpec[] { new BattlefieldLandTargetSpec() }, new IEffect[] { new TapTargetEffect() }, fields[1])
        };
    }
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptRishadanPort(MagicCardPool pool, CardDefinition definition)
    {
        if (!RishadanPortRecipe.CompleteText(definition.OracleText) || !TextEquals(definition, definition.OracleText.Trim())
            || !definition.Types.SequenceEqual(new[] { MagicCardTypes.Land }) || definition.PrintedManaCost != "" || definition.ManaValue != 0
            || definition.ManaColors.Count != 0 || definition.Keywords.Count != 0 || definition.Abilities.Count != 0 || definition.Costs.Count != 0
            || definition.Stats.Power != 0 || definition.Stats.Toughness != 0 || definition.Stats.Extra.Count != 0
            || pool.SpellEntryOf(definition.Id) is not null || pool.CostsEntryOf(definition.Id).Count != 0 || pool.TargetsEntryOf(definition.Id).Count != 0
            || pool.GetTargetSpecs(definition).Count != 0 || MagicCardPool.StaticEffectsOf(definition).Count != 0
            || pool.GetAbilities(definition) is not [ActivatedAbility mana, ActivatedAbility tap]) return false;
        var fields = RishadanPortRecipe.Fields(definition.OracleText);
        return mana.Id == definition.Id + ":tap_mana" && mana.IsManaAbility && mana.CanActivateOnSelf && mana.Activation.Count == 0
            && mana.Targets.Count == 0 && mana.Costs is [TapCost] && mana.Effects is [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }]
            && mana.Text == fields[0] && tap.Text == fields[1] && tap.Id == definition.Id + ":tap_land" && !tap.IsManaAbility
            && tap.CanActivateOnSelf && tap.Activation.Count == 0 && tap.Costs is [ResourceCost { ResourceType: "mana", Amount: 1 }, TapCost]
            && tap.Targets is [BattlefieldLandTargetSpec] && tap.Effects is [TapTargetEffect];
    }
}
