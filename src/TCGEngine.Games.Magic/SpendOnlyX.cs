// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Spend only black mana on X." (Drain Life, Consume Spirit, Soul Burn; activations: Crimson
/// Hellkite, Crypt Rats): the X (generic) part of the cost may be paid only with mana of the named
/// colour(s). The restriction rides the MagicMana.ForSpell/ForAbility scope into CanPay,
/// PaymentOptions and Pay's generic allocation. The printed coloured symbols are unaffected (they
/// already demand their own colour).
/// </summary>
internal static partial class SpendOnlyX
{
    [GeneratedRegex(@"\ASpend only (?<colors>[a-z]+(?: and/or [a-z]+)?) mana (?:on X|on \d+|this way)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    [GeneratedRegex(@"\s*Spend only [^\s.]+(?: and/or [^\s.]+)? mana (?:on X|on \d+|this way)\.\s*\z", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingSentence();

    private static MagicColors? ColorOf(string word) => word switch
    {
        "white" => MagicColors.White, "blue" => MagicColors.Blue, "black" => MagicColors.Black,
        "red" => MagicColors.Red, "green" => MagicColors.Green, _ => null,
    };

    private static IReadOnlyList<MagicColors>? ColorsOfSentence(string sentence)
    {
        if (Line().Match(sentence.Trim()) is not { Success: true } match) return null;
        var colors = new List<MagicColors>();
        foreach (var word in match.Groups["colors"].Value.Split(" and/or ", StringSplitOptions.None))
        {
            if (ColorOf(word) is not { } color) return null;
            colors.Add(color);
        }
        return colors.Count > 0 ? colors : null;
    }

    internal static IReadOnlyList<MagicColors>? ColorsOf(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
            if (ColorsOfSentence(field) is { } colors) return colors;
        return null;
    }

    internal static bool IsLine(string line) => ColorsOfSentence(line) is not null;

    /// <summary>The text without a trailing spend-only sentence (activation bodies read without it).</summary>
    internal static string StripSentence(string text)
    {
        var match = TrailingSentence().Match(text);
        return match.Success && ColorsOfSentence(match.Value) is not null ? text[..match.Index] : text;
    }
}

/// <summary>Drain Life / Soul Burn: deal N damage to any target, then gain life equal to the damage
/// dealt, capped by the target player's life total before the damage or the creature's toughness.
/// (Soul Burn's additional cap - the {B} spent on X - is not tracked separately; the dealt amount
/// already cannot exceed the announced X, and the cap binds only when black paid less than X.)</summary>
internal sealed class DrainLifeGainEffect(int amount) : EffectComponent
{
    private readonly DamageTargetEffect _damage = new(amount);

    public override string Id => $"drain-life:{amount.ToString(CultureInfo.InvariantCulture)}";
    public override string Describe() => $"deal {amount.ToString(CultureInfo.InvariantCulture)} damage to any target and gain life equal to the damage dealt";

    public override void Resolve(EffectContext context)
    {
        var state = context.State;
        var lifeBefore = context.PlayerTargetOrNull(0)?.Life ?? int.MaxValue;
        var cardTarget = context.TargetOrNull(0);
        var toughness = cardTarget is { Zone.Kind: ZoneKind.Battlefield } card
            && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
            ? MagicRules.ToughnessOf(state, card) : int.MaxValue;
        var dealt = _damage.Deal(context);
        var gain = Math.Min(Math.Max(0, dealt), Math.Min(lifeBefore, toughness));
        if (gain > 0) context.Runtime.GainLife(context.Controller, gain);
    }
}
