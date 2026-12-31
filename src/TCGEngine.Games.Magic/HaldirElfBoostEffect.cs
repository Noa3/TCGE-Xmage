// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal sealed class HaldirElfBoostInstruction : IEffect
{
    public string Id => "haldir:other-elves-vigilance-and-stats";
    public string Describe() => "other Elves you control gain vigilance and +1/+1 per +1/+1 counter on Haldir until end of turn";
}

internal sealed class HaldirElfBoostEffect(int amount, bool excludeOriginal) : EffectComponent
{
    public override string Id => "haldir:apply-other-elves-boost";
    public override string Describe() => $"grant other Elves vigilance and +{amount}/+{amount} until end of turn";

    public override void Resolve(EffectContext context)
    {
        var source = context.Resolution.Source;
        var turn = context.State.TurnNumber;
        // CR 611.2c: determine the recipients once, including noncreature Elf permanents.
        var elves = context.State.Battlefields.Where(card => card.Controller == context.Controller
            && (!excludeOriginal || card.Id != source)
            && CountSubtypePermanents.MatchesSubtype(card, context.State.Cards.GetDefinition(card.Id), "Elf", context.State)).ToArray();
        foreach (var elf in elves)
        {
            GrantKeywordUntilEndOfTurnEffect.TryGrant(elf, MagicKeywords.Vigilance, turn);
            if (amount == 0) continue;
            context.Runtime.AddCounterModifier(elf.Id, new StatModifier("power", amount, source.ToString(), turn));
            context.Runtime.AddCounterModifier(elf.Id, new StatModifier("toughness", amount, source.ToString(), turn));
        }
    }
}
