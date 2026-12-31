// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Create a token that's a copy of target creature" / "... a copy of ~" (CR 707.2, 111.10): a token of the copied permanent's own
/// card definition, its copiable values, created under the effect's controller. A face-down permanent is not copied (its copiable
/// values are not modelled); a source that has left the battlefield is copied as it last existed (its definition).
/// </summary>
internal static partial class TokenCopy
{
    // "create a token that's a copy of target creature you control", "put a token that's a copy of target nonlegendary creature you control
    // onto the battlefield", "put a token onto the battlefield that's a copy of target creature you control".
    [GeneratedRegex(@"\A(?:create (?<n>a|two|three) tokens? that(?:'s| are) (?:a )?cop(?:y|ies) of target (?<subject>[A-Za-z ]+?)|put a token that's a copy of target (?<subject>[A-Za-z ]+?) onto the battlefield|put a token onto the battlefield that's a copy of target (?<subject>[A-Za-z ]+?))(?<except>, except (?:(?<legendary>it's legendary)|(?<artifact>(?:it's|that it's) an artifact in addition to its other types)))?\z", RegexOptions.CultureInvariant)]
    private static partial Regex TargetSentence();

    [GeneratedRegex(@"\A(?:create (?<n>a|two|three) tokens? that(?:'s| are) (?:a )?cop(?:y|ies) of (?<who>.+?)|put a token that's a copy of (?<who>.+?) onto the battlefield|put a token onto the battlefield that's a copy of (?<who>.+?))\z", RegexOptions.CultureInvariant)]
    private static partial Regex SourceSentence();

    private static int Count(string word) => word switch { "two" => 2, "three" => 3, _ => 1 };

    /// <summary>The copied subject, token count and exceptions of a targeted copy clause, or null.</summary>
    internal static (string Subject, int Count, bool ExceptLegendary, bool ArtifactInAddition)? ReadTarget(string clause) =>
        TargetSentence().Match(clause) is { Success: true } match
        ? (match.Groups["subject"].Value, Count(match.Groups["n"].Value), match.Groups["legendary"].Success,
            match.Groups["artifact"].Success) : null;

    /// <summary>Tag on a copy token created "except it's legendary": it has no legendary supertype (CR 707.9b).</summary>
    internal const string NotLegendaryTag = "magic.copy-not-legendary";

    /// <summary>Tag on a copy token created "except it's an artifact in addition to its other types" (Saheeli's Artistry).</summary>
    internal const string ArtifactInAdditionTag = "magic.copy-artifact-in-addition";

    /// <summary>The token count of "create a token that's a copy of ~", or null.</summary>
    internal static int? ReadSource(string clause, string cardName) => SourceSentence().Match(clause) is { Success: true } match
        && match.Groups["who"].Value is var who && (who == cardName || who == "~" || who is "this creature" or "this artifact" or "this permanent"
            || cardName.Contains(',') && who == cardName[..cardName.IndexOf(',')])
        ? Count(match.Groups["n"].Value) : null;
}

/// <summary>"If ~ was kicked, put five of those tokens onto the battlefield instead." (Rite of Replication):
/// the copy count reads the spell card's kicked tag at resolution.</summary>
internal sealed class KickedCopyCountValue(int kickedCount, int normalCount) : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.Cards.TryGet(resolution.Source) is { } source
        && (source.Tags.Contains(Kicker.Tag) || Multikicker.TimesOf(source) > 0) ? kickedCount : normalCount;
    public string Describe() => kickedCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

internal sealed class CreateTokenCopyEffect(bool target, int count = 1, bool exceptLegendary = false, IDynamicValue? amountValue = null,
    bool artifactInAddition = false) : EffectComponent
{
    internal bool Target { get; } = target;
    internal int Count { get; } = count;
    internal bool ExceptLegendary { get; } = exceptLegendary;
    internal bool ArtifactInAddition { get; } = artifactInAddition;
    internal IDynamicValue? AmountValue { get; } = amountValue;

    public override string Id => (Target ? "token-copy-target:" : "token-copy-source:") + (AmountValue?.Describe() ?? Count.ToString(System.Globalization.CultureInfo.InvariantCulture))
        + (ExceptLegendary ? ":nonlegendary" : "") + (ArtifactInAddition ? ":artifact" : "");
    public override string Describe() => AmountValue is null
        ? $"create {Count} token(s) that are copies of {(Target ? "target permanent" : "this permanent")}"
            + (ArtifactInAddition ? ", except they're artifacts in addition to their other types" : "")
        : $"create token(s) that are copies of {(Target ? "target permanent" : "this permanent")} (five if kicked)";

    public override void Resolve(EffectContext ctx)
    {
        var copied = Target ? ctx.TargetOrNull(0) is { Zone.Kind: ZoneKind.Battlefield } chosen ? chosen : null
            : ctx.State.Cards.TryGet(ctx.Resolution.Source);
        if (copied is null || copied.IsFaceDown)
        {
            ctx.Log("There is nothing to copy.");
            return;
        }
        var copies = AmountValue?.Amount(ctx.State, ctx.Resolution) ?? Count;
        for (var i = 0; i < copies; i++)
        {
            var token = ctx.Runtime.CreateToken(copied.DefinitionId, ctx.Controller, ZoneId.Battlefield);
            // "except it's legendary" (CR 707.9b): the copy's copiable values minus the supertype.
            if (ExceptLegendary) token.Tags.Add(TokenCopy.NotLegendaryTag);
            // "except it's an artifact in addition to its other types": the copy's copiable values add the type.
            if (ArtifactInAddition) token.Tags.Add(TokenCopy.ArtifactInAdditionTag);
            ctx.Log($"Create a token that's a copy of {ctx.State.Cards.GetDefinition(token.Id).Name}.");
        }
    }
}
