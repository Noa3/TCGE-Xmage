// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>A layer 6 removal on the original permanent, ordered against grants by CR 613.7.</summary>
internal sealed class LoseSourceKeywordEffect : EffectComponent
{
    private const string LossPrefix = "magic:lose-keyword:";
    private const string AttachmentPrefix = "magic:earlier-keyword-attachment:";
    internal static IReadOnlyList<string> RemovableKeywords { get; } = Array.AsReadOnly(new[]
    {
        MagicKeywords.Flying, MagicKeywords.FirstStrike, MagicKeywords.Trample, MagicKeywords.Defender,
    });
    public string Keyword { get; }
    internal bool Persistent { get; }
    public LoseSourceKeywordEffect(string keyword, bool persistent = false)
    {
        Keyword = keyword;
        Persistent = persistent;
    }
    public override string Id => LossPrefix + Keyword + (Persistent ? ":persistent" : "");
    public override string Describe() => $"This creature loses {Keyword}{(Persistent ? "" : " until end of turn")}";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source)
            return;
        Apply(context.State, source, Keyword, Persistent);
        context.Log($"{MagicCardNames.Name(context, source)} loses {Keyword}{(Persistent ? "" : " until end of turn")}.");
    }

    /// <summary>The creature loses the keyword until end of turn (also a target's loss, LoseTargetKeywordEffect).</summary>
    internal static void Apply(MatchState state, CardInstance creature, string keyword, bool persistent = false)
    {
        // Direct grants share the host's ordered list. An attachment already on the host has
        // an older timestamp; attaching a new one (or moving this one back) makes a newer grant.
        var kind = LossPrefix + keyword;
        creature.TurnBound.RemoveAll(effect => effect.Kind == kind);
        creature.TurnBound.Add(new TurnBoundEffect(kind, null, persistent ? null : state.TurnNumber));
        var earlier = AttachmentPrefix + keyword;
        foreach (var attachment in state.Battlefields.Where(card => card.AttachedTo == creature.Id))
            if (!attachment.HasTurnBound(earlier))
                attachment.TurnBound.Add(new TurnBoundEffect(earlier, null, state.TurnNumber));
    }

    internal static bool IsLossState(TurnBoundEffect effect) => effect.Kind.StartsWith(LossPrefix, StringComparison.Ordinal)
        || effect.Kind.StartsWith(AttachmentPrefix, StringComparison.Ordinal);

    internal static int LastLoss(CardInstance card, string keyword) =>
        card.TurnBound.FindLastIndex(effect => effect.Kind == LossPrefix + keyword);

    internal static bool IntrinsicOrGranted(MatchState state, CardInstance card, string keyword)
    {
        var lastLoss = LastLoss(card, keyword);
        if (lastLoss < 0)
            return (MagicRules.HasPrintedAbilities(card) && state.Cards.GetDefinition(card.Id).HasKeyword(keyword)) || card.HasGranted(keyword);
        return HasGrantAfter(card, keyword, lastLoss);
    }

    internal static bool ResolvedGrantAfterLoss(CardInstance card, string keyword)
    {
        var lastLoss = LastLoss(card, keyword);
        return lastLoss < 0 ? card.HasGranted(keyword) : HasGrantAfter(card, keyword, lastLoss);
    }

    private static bool HasGrantAfter(CardInstance card, string keyword, int lastLoss)
    {
        for (var i = lastLoss + 1; i < card.TurnBound.Count; i++)
            if (string.Equals(card.TurnBound[i].Keyword, keyword, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    internal static bool PrecedesLoss(CardInstance attachment, string keyword) =>
        keyword is MagicKeywords.Flying or MagicKeywords.FirstStrike or MagicKeywords.Trample
        && attachment.HasTurnBound(AttachmentPrefix + keyword);

    internal static void OnAttachmentChanged(CardInstance attachment) =>
        attachment.TurnBound.RemoveAll(effect => effect.Kind.StartsWith(AttachmentPrefix, StringComparison.Ordinal));
}
