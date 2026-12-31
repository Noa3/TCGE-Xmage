// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class HydroidKrasisRecipe
{
    internal const string Name = "Hydroid Krasis";
    internal const string CastText = "When you cast this spell, you gain half X life and draw half X cards. Round down each time.";
    private const string CastSuffix = ":cast-half-x-life-draw";
    private static readonly HalfAnnouncedX HalfX = new();

    internal static TriggeredAbility ReadCast(XmageCard card) => new(card.Id + CastSuffix,
        "Gain half X life and draw half X cards", TriggerType.OnSpellCast, [], [],
        [new ChangeLifeEffect(HalfX), new DrawCardsEffect(HalfX)], CastText, needsOnBattlefield: false);

    internal static string? CastSource(ICardAbility? ability) => ability is TriggeredAbility
    {
        Trigger: TriggerType.OnSpellCast, NeedsOnBattlefield: false, Step: "", Targets.Count: 0, Costs.Count: 0,
        Effects: [ChangeLifeEffect { Value: HalfAnnouncedX, Who: null }, DrawCardsEffect { Value: HalfAnnouncedX, Who: null }],
        Conditions.Count: 0, Text: CastText,
    } trigger && trigger.Id.EndsWith(CastSuffix, StringComparison.Ordinal) ? trigger.Id[..^CastSuffix.Length] : null;

    internal static bool Supports(CardDefinition definition, TriggeredAbility trigger) => definition.Name == Name
        && CastSource(trigger) == definition.Id && VariableEntryCreatureRecipe.Matches(definition);

    private sealed class HalfAnnouncedX : IDynamicValue
    {
        public int Amount(MatchState state, AbilityResolution resolution) =>
            throw new InvalidOperationException("The cast trigger needs the original spell's bound X.");
        public string Describe() => "half the announced X, rounded down";
    }
}
