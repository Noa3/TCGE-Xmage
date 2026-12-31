// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "... gains protection from the color of your choice until end of turn." (Mother of Runes, Cartel Aristocrat): the color is
/// chosen as the ability resolves (CR 608.2d), then the grant runs through the ordinary until-end-of-turn keyword effects.
/// </summary>
internal sealed class ChosenColorProtectionEffect(bool target) : ResolutionChoiceEffect
{
    internal static readonly string[] Colors = ["white", "blue", "black", "red", "green"];
    internal bool Target { get; } = target;
    public override string Id => Target ? "target-protection-chosen-color" : "source-protection-chosen-color";
    public override string Describe() =>
        (Target ? "target creature" : "this permanent") + " gains protection from the color of your choice until end of turn";
    internal override string Prompt(MatchState state, PlayerId controller) => "Choose a color.";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        [.. Colors.Select(color => new DecisionOption(color, color))];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected is [var color] && Colors.Contains(color)
            ? [Target
                ? new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.ProtectionColors.From(color))
                : new GrantSourceKeywordEffect(MagicKeywords.ProtectionColors.From(color))]
            : [];
}

/// <summary>
/// "~ becomes the color of your choice until end of turn." (Wild Mongrel): the color is chosen as the
/// ability resolves (CR 608.2d); the follow-up stamps the turn-bound becomes-color read by
/// <see cref="BecomeColorStatics.ColorOf"/>.
/// </summary>
internal sealed class BecomeChosenColorSourceEffect : ResolutionChoiceEffect
{
    public override string Id => "source-becomes-chosen-color";
    public override string Describe() => "becomes the color of your choice until end of turn";
    internal override string Prompt(MatchState state, PlayerId controller) => "Choose a color.";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        [.. ChosenColorProtectionEffect.Colors.Select(color => new DecisionOption(color, color))];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected is [var color] && ChosenColorProtectionEffect.Colors.Contains(color)
            ? [new BecomeSourceColorEffect(color)]
            : [];
}

/// <summary>"This permanent becomes &lt;color&gt; until end of turn."</summary>
internal sealed class BecomeSourceColorEffect(string colorName) : EffectComponent
{
    internal string ColorName { get; } = colorName;
    public override string Id => $"source-becomes-color:{ColorName}";
    public override string Describe() => $"becomes {ColorName} until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source)
        {
            BecomeColorStatics.StampUntilEndOfTurn(source, ColorName, context.State.TurnNumber);
            context.Log($"{MagicCardNames.Name(context, source)} becomes {ColorName} until end of turn.");
        }
    }
}
