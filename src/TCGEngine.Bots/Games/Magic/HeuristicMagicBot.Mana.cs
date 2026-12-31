// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

public sealed partial class HeuristicMagicBot
{
    private static readonly MagicColors[] PlanningManaTypes = Enum.GetValues<MagicColors>();

    private static IReadOnlyList<AddManaEffect>? FixedManaProduction(ActivatedAbility? ability, IReadOnlyList<string> modes)
    {
        if (ability is not { Costs: [TapCost], Targets.Count: 0 }) return null;
        var effects = ability.Effects is [CompositeEffect composite] ? composite.Effects : ability.Effects;
        // Project only a single already-offered color, never invent or resolve a mode here.
        if (ability.Effects.Count == 1 && modes.Count == 1)
        {
            IReadOnlyList<MagicColors>? choices = ability.Effects[0] switch
            {
                AddAnyManaEffect any => any.Choices,
                // This is enum conversion of the received mode, not Commander permission.
                AddCommanderIdentityManaEffect => AddAnyManaEffect.AllColours,
                AddManaOfEitherEffect dual => new[] { dual.First, dual.Second },
                _ => null
            };
            if (choices is not null)
                foreach (var color in choices)
                    if (modes[0] == color.ToString()) return new[] {
                        new AddManaEffect(color, ability.Effects[0] is AddAnyManaEffect any ? any.Amount : 1) };
        }
        if (effects.Count == 0 || effects.Any(effect => effect is not AddManaEffect { Amount: > 0 })) return null;
        return effects.Cast<AddManaEffect>().ToArray();
    }

    // A strategic shortfall estimate, never permission to activate, cast or pay. The engine
    // still supplies the exact legal actions and validates the chosen payment independently.
    private static long ManaShortfall(IReadOnlyDictionary<string, int> resources,
        MagicMana.ManaCost cost, IReadOnlyList<AddManaEffect>? production = null) =>
        FixedManaFunding.Shortfall(resources, cost, production);
}
