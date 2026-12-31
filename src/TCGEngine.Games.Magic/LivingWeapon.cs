// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Living weapon (CR 702.92): "When this Equipment enters, create a 0/0 black Phyrexian Germ creature token, then attach this
/// to it." The Germ is created and the Equipment attached in one resolution, so the state-based check sees the bonus.
/// </summary>
internal static partial class LivingWeapon
{
    [GeneratedRegex(@"\ALiving weapon(?:\s*(?:<i>)?\(When this Equipment enters(?: the battlefield)?, (?:create|put) a 0/0 black (?:Phyrexian )?Germ creature token(?: onto the battlefield)?, then attach this to it\.\)(?:</i>)?)?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static readonly Lazy<TokenDefinitionSpec?> Germ =
        new(() => TokenDefinitionReader.Read("Create a 0/0 black Phyrexian Germ creature token."));

    // For Mirrodin! (CR 702.163): "When this Equipment enters, create a 2/2 red Rebel creature token, then attach this to it."
    [GeneratedRegex(@"\AFor Mirrodin!(?:\s*(?:<i>)?\(When this Equipment enters(?: the battlefield)?, create a 2/2 red Rebel creature token, then attach this to it\.\)(?:</i>)?)?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex RebelLine();

    internal static readonly Lazy<TokenDefinitionSpec?> Rebel =
        new(() => TokenDefinitionReader.Read("Create a 2/2 red Rebel creature token."));

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim()) || RebelLine().IsMatch(line.Trim());

    /// <summary>The token this keyword line creates (Germ or Rebel), or null.</summary>
    internal static TokenDefinitionSpec? TokenOf(string line) =>
        Line().IsMatch(line.Trim()) ? Germ.Value : RebelLine().IsMatch(line.Trim()) ? Rebel.Value : null;

    internal static bool Has(CardDefinition definition) => TokensOf(definition).Any();

    internal static IEnumerable<TokenDefinitionSpec> TokensOf(CardDefinition definition) =>
        (definition.OracleText.Contains("Living weapon", StringComparison.Ordinal) || definition.OracleText.Contains("For Mirrodin!", StringComparison.Ordinal))
            ? definition.OracleText.Split('$').Select(TokenOf).OfType<TokenDefinitionSpec>() : [];

    internal static TriggeredAbility? Read(XmageCard card, string line, int index) =>
        IsLine(line) && card.Types.Any(type => type.Contains("Equipment", StringComparison.Ordinal)) && TokenOf(line) is { } token
            ? new TriggeredAbility($"{card.Id}:event{index}", line.Trim().StartsWith("For Mirrodin!", StringComparison.Ordinal) ? "For Mirrodin!" : "Living weapon",
                TriggerType.OnEnterBattlefield, [], [], [new LivingWeaponEffect(token.DefinitionId)], line.Trim(), [], needsOnBattlefield: true, step: "")
            : null;

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0, NeedsOnBattlefield: true,
            Step.Length: 0, Effects: [LivingWeaponEffect effect] }
        && IsLine(ability.Text) && EquipmentAttachment.IsEquipment(definition) && TokenOf(ability.Text)?.DefinitionId == effect.TokenDefinitionId;
}

/// <summary>
/// Job select (Final Fantasy): "When this Equipment enters, create a 1/1 colorless Hero
/// creature token, then attach this Equipment to it." - Living weapon with a Hero token.
/// </summary>
internal static partial class JobSelect
{
    [GeneratedRegex(@"\AJob select(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static readonly Lazy<TokenDefinitionSpec?> Hero =
        new(() => TokenDefinitionReader.Read("Create a 1/1 colorless Hero creature token."));

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool Has(CardDefinition definition) => TokensOf(definition).Any();

    internal static IEnumerable<TokenDefinitionSpec> TokensOf(CardDefinition definition) =>
        definition.OracleText.Contains("Job select", StringComparison.Ordinal)
            ? definition.OracleText.Split('$').Where(line => IsLine(line)).Select(_ => Hero.Value).OfType<TokenDefinitionSpec>() : [];

    internal static TriggeredAbility? Read(XmageCard card, string line, int index) =>
        IsLine(line) && card.Types.Any(type => type.Contains("Equipment", StringComparison.Ordinal)) && Hero.Value is { } token
            ? new TriggeredAbility($"{card.Id}:event{index}", "Job select",
                TriggerType.OnEnterBattlefield, [], [], [new LivingWeaponEffect(token.DefinitionId)], line.Trim(), [], needsOnBattlefield: true, step: "")
            : null;

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0, NeedsOnBattlefield: true,
            Step.Length: 0, Effects: [LivingWeaponEffect effect] }
        && IsLine(ability.Text) && EquipmentAttachment.IsEquipment(definition) && Hero.Value?.DefinitionId == effect.TokenDefinitionId;
}

/// <summary>
/// "Equipped creature ... is a Knight in addition to its other types" (Job select equipment):
/// the granted creature type is read live from attached Equipment definitions by the type
/// projection (MagicRules.CurrentTypeSymbols / HasCurrentType).
/// </summary>
internal static partial class EquipmentTypeGrants
{
    [GeneratedRegex(@"\bis an? (?<type>[A-Z][a-z]+(?: [A-Z][a-z]+)?) in addition to its other types\b", RegexOptions.CultureInvariant)]
    private static partial Regex TypeClause();

    internal static IEnumerable<string> TypesOf(MatchState state, CardInstanceId host)
    {
        foreach (var equipment in state.Battlefields)
        {
            if (equipment.IsFaceDown || equipment.AttachedTo != host) continue;
            var definition = state.Cards.GetDefinition(equipment.Id);
            foreach (var field in definition.OracleText.Split('$'))
            {
                var trimmed = field.Trim();
                if (!trimmed.StartsWith("Equipped ", StringComparison.Ordinal) && !trimmed.StartsWith("Equipped creature", StringComparison.Ordinal)) continue;
                foreach (Match match in TypeClause().Matches(trimmed))
                    yield return match.Groups["type"].Value;
            }
        }
    }
}

internal sealed class LivingWeaponEffect(string tokenDefinitionId) : EffectComponent, IDeclaresCardDependency
{
    internal string TokenDefinitionId { get; } = tokenDefinitionId;
    public override string Id => LivingWeapon.Germ.Value?.DefinitionId == TokenDefinitionId ? "living-weapon" : "living-weapon:" + TokenDefinitionId;
    public override string Describe() => "create the keyword's creature token, then attach this Equipment to it";
    public IEnumerable<string> DefinitionIds => [TokenDefinitionId];

    public override void Resolve(EffectContext ctx)
    {
        var token = ctx.Runtime.CreateToken(TokenDefinitionId, ctx.Controller, ZoneId.Battlefield);
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false } equipment
            && token.Zone.Kind == ZoneKind.Battlefield)
        {
            if (equipment.AttachedTo != token.Id) LoseSourceKeywordEffect.OnAttachmentChanged(equipment);
            equipment.AttachedTo = token.Id;
        }
    }
}
