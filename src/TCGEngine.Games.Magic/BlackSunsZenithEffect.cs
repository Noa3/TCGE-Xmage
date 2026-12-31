// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Put X -1/-1 counters on each creature. Shuffle Black Sun's Zenith into
/// its owner's library." (Black Sun's Zenith): X is announced and paid at
/// cast; every creature gets X -1/-1 counters, then the spell shuffles
/// itself into its owner's library instead of the graveyard (the trailing
/// ShuffleSelfIntoOwnersLibraryEffect). The announced-X machinery cannot own
/// it (its probes substitute numbers into the sentence), so the recipe admits
/// the cost in the shared gates instead.
/// </summary>
internal static class BlackSunsZenithRecipe
{
    internal static string TextFor(string name) =>
        $"Put X -1/-1 counters on each creature. Shuffle {name} into its owner's library.";

    internal static bool Matches(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => field.Trim() == TextFor(definition.Name))
        && definition.PrintedManaCost?.Contains("{X}", StringComparison.Ordinal) == true;
}

internal sealed class BlackSunsZenithEffect : EffectComponent
{
    public override string Id => "black-suns-zenith:counters-each-creature";
    public override string Describe() => "put X -1/-1 counters on each creature";

    public override void Resolve(EffectContext context)
    {
        var x = XValue.TryRead(context.Resolution.ChosenModes, out var announced) ? announced : 0;
        if (x <= 0)
        {
            context.Log("Black Sun's Zenith puts no counters.");
            return;
        }
        var creatures = context.State.Battlefields
            .Where(card => MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature))
            .Select(card => card.Id).ToArray();
        foreach (var creature in creatures)
            context.Runtime.AddCounter(creature, MagicCounters.MinusOneMinusOne, x);
        context.Log(FormattableString.Invariant($"Black Sun's Zenith puts {x} -1/-1 counter(s) on each creature ({creatures.Length} creature(s))."));
    }
}
