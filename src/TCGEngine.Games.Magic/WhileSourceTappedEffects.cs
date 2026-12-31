// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Target creature gets +P/+T [and has ...] for as long as ~ remains tapped." (Tawnos's Weaponry,
/// Endoskeleton, the Courier cycle). Modifiers and keywords are linked to the source id and removed when
/// that source untaps or leaves the battlefield.
/// </summary>
internal static class WhileSourceTappedEffects
{
    private const string StatPrefix = "magic.while-source-tapped-stat:";
    private const string KeywordPrefix = "magic.while-source-tapped-keyword:";

    internal static string StatSource(CardInstanceId source) => StatPrefix + source.Value;
    internal static string KeywordKind(CardInstanceId source) => KeywordPrefix + source.Value;

    internal static void RemoveForSource(MatchState state, CardInstanceId source)
    {
        var statSource = StatSource(source);
        var keywordKind = KeywordKind(source);
        foreach (var card in state.Cards.All())
        {
            card.StatModifiers.RemoveAll(modifier => modifier.Source == statSource);
            card.TurnBound.RemoveAll(effect => effect.Kind == keywordKind);
        }
    }
}

internal sealed class ModifyTargetWhileSourceTappedEffect(int power, int toughness, IReadOnlyList<string> keywords) : EffectComponent
{
    internal int Power { get; } = power;
    internal int Toughness { get; } = toughness;
    internal IReadOnlyList<string> Keywords { get; } = keywords;

    public override string Id => $"while-source-tapped:{Power:+0;-0;0}:{Toughness:+0;-0;0}:{string.Join("+", Keywords)}";
    public override string Describe() =>
        $"target gets {Power:+0;-0;0}/{Toughness:+0;-0;0}" + (Keywords.Count > 0 ? " and " + string.Join(", ", Keywords) : string.Empty)
        + " for as long as this remains tapped";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target
            || context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        var origin = WhileSourceTappedEffects.StatSource(source.Id);
        if (Power != 0) context.Runtime.AddCounterModifier(target.Id, new StatModifier("power", Power, origin));
        if (Toughness != 0) context.Runtime.AddCounterModifier(target.Id, new StatModifier("toughness", Toughness, origin));
        foreach (var keyword in Keywords)
        {
            var mark = new TurnBoundEffect(WhileSourceTappedEffects.KeywordKind(source.Id), keyword, null);
            if (!target.TurnBound.Contains(mark)) target.TurnBound.Add(mark);
        }
        context.Log($"{MagicCardNames.Name(context, target)} gets {Power:+0;-0;0}/{Toughness:+0;-0;0} while {MagicCardNames.Name(context, source)} remains tapped.");
    }
}
