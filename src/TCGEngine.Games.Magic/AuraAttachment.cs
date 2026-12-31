// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The bounded "Enchant creature" Aura slice: how a printed enchant restriction becomes a cast
/// target, how a resolving Aura is attached to that target, and when an Aura is no longer legally
/// attached.
/// </summary>
/// <remarks>
/// <para>
/// A gap note of the repository recorded that no production Magic action ever wrote
/// <see cref="CardInstance.AttachedTo"/> - the consumers (<see cref="AttachedAuraBonus"/> and the
/// attack/block prohibitions) were exercised only by a test fixture that set the field directly.
/// This type is the missing writer, bounded to a simple Aura and reached through the ordinary cast,
/// payment, target and resolution paths.
/// </para>
/// <para>
/// Equipment is deliberately out of scope. Unattaching an Equipment leaves it on the battlefield
/// (CR 704.5n), so none of the Aura cleanup here may be generalised to it.
/// </para>
/// </remarks>
public static partial class AuraAttachment
{
    /// <summary>A card that is an Aura: an enchantment with the Aura subtype (CR 303.4).</summary>
    public static bool IsAura(CardDefinition def) => IsAura(def.Types);

    internal static bool IsAura(IReadOnlyList<string> types) =>
        // Imported subtypes deliberately remain phrases (for example, "Rebel Aura").
        // Aura is an enchantment subtype, not a creature type or a substring of another token.
        types.Contains(MagicCardTypes.Enchantment, StringComparer.OrdinalIgnoreCase) && types.Any(type => type
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Contains("Aura", StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// The target an "Enchant creature" Aura spell requires, or null when this slice cannot read the
    /// card's enchant restriction.
    /// </summary>
    /// <remarks>
    /// Only the exact printed "Enchant creature" restriction and its observed optional reminder
    /// are read (CR 702.5a/207.2a). "Enchant artifact", "Enchant land",
    /// "Enchant permanent" and "Enchant player" are deliberately refused rather than mapped onto a
    /// creature target - a wrong target makes an Aura castable at a permanent it cannot enchant.
    /// A full spell read refuses unsupported restrictions instead of creating a targetless Aura.
    /// </remarks>
    public static TargetSpec? CreatureEnchantTarget(CardDefinition def)
    {
        if (!IsAura(def))
            return null;

        var fields = def.OracleText.Split('$').Select(field => field.Trim())
            .Where(field => EnchantField().IsMatch(field)).ToArray();
        // Multiple enchant abilities all apply (CR 702.5c). This slice only models one exact field.
        return fields.Length == 1 && CreatureEnchantField().IsMatch(fields[0])
            ? MagicTargets.Creature : null;
    }

    [GeneratedRegex(@"^Enchant\b", RegexOptions.IgnoreCase)]
    private static partial Regex EnchantField();

    /// <summary>One exact enchant restriction, optionally followed by its observed nonfunctional reminder.</summary>
    [GeneratedRegex(@"^Enchant\s+creature\.?(?:\s+(?:\(Target a creature as you cast this\. This card enters the battlefield attached to that creature\.\)|<i>\(Target a creature as you cast this\. This card enters the battlefield attached to that creature\.\)</i>))?$", RegexOptions.IgnoreCase)]
    private static partial Regex CreatureEnchantField();

    internal static TargetSpec? SupportedEnchantTarget(CardDefinition definition) =>
        AnimateWallRecipe.Matches(definition) ? AnimateWallRecipe.WallTarget
        : AnimateArtifactRecipe.Matches(definition) ? AnimateArtifactRecipe.ArtifactTarget
        : AnimateDeadRecipe.Matches(definition) ? AnimateDeadRecipe.GraveyardTarget
        : CreatureEnchantTarget(definition)
            ?? (GenericAura.Of(definition) is { Host: not "creature" } program ? HostTarget(program.Host)
                : GenericAura.Of(definition) is { YouControl: true } ? MagicTargets.CreatureYouControl : null);

    // "Enchant artifact / land / permanent / enchantment" (CR 702.5a): a target permanent of that type.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, TargetSpec> HostTargets = new(StringComparer.Ordinal);

    private static TargetSpec HostTarget(string host) => HostTargets.GetOrAdd(host, noun => new TargetSpec($"target {noun}",
        (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } && IsHostType(state, id, noun, chooser)));

    private static bool IsHostType(MatchState state, CardInstanceId id, string noun, PlayerId? controller = null)
    {
        var suffix = noun.EndsWith(" an opponent controls", StringComparison.Ordinal) ? "opponent"
            : noun.EndsWith(" you control", StringComparison.Ordinal) ? "you" : null;
        var baseNoun = suffix is null ? noun
            : noun[..^(suffix == "you" ? " you control".Length : " an opponent controls".Length)];
        var typeMatches = baseNoun switch
        {
            "creature or Vehicle" => MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
                || MagicRules.HasCurrentType(state, id, "Vehicle"),
            "artifact or creature" => MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact)
                || MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature),
            "artifact or enchantment" => MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact)
                || MagicRules.HasCurrentType(state, id, MagicCardTypes.Enchantment),
            "artifact, creature, or planeswalker" => MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact)
                || MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
                || MagicRules.HasCurrentType(state, id, "Planeswalker"),
            "artifact or non-Aura enchantment" => MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact)
                || MagicRules.HasCurrentType(state, id, MagicCardTypes.Enchantment) && !MagicRules.HasCurrentType(state, id, "Aura"),
            "artifact creature" => MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact)
                && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature),
            "artifact or land" => MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact)
                || MagicRules.HasCurrentType(state, id, MagicCardTypes.Land),
            "permanent" => true,
            "artifact" => MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact),
            "land" => MagicRules.HasCurrentType(state, id, MagicCardTypes.Land),
            "enchantment" => MagicRules.HasCurrentType(state, id, MagicCardTypes.Enchantment),
            _ => MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature),
        };
        if (!typeMatches || suffix is null || controller is null
            || state.Cards.TryGet(id) is not { } card) return typeMatches && (suffix is null || controller is null);
        return suffix == "you" ? card.Controller == controller.Value : card.Controller != controller.Value;
    }

    internal static bool MatchesHost(MatchState state, CardInstanceId host, CardDefinition aura) =>
        GenericAura.Of(aura) is { Host: not "creature" } program ? IsHostType(state, host, program.Host)
        : AnimateWallRecipe.Matches(aura)
            ? MagicRules.HasCurrentSubtype(state, host, "Wall")
            : MagicRules.HasCurrentType(state, host,
                AnimateArtifactRecipe.Matches(aura) ? MagicCardTypes.Artifact : MagicCardTypes.Creature);

    /// <summary>Checks spell targets against targeting restrictions and current enchant legality.</summary>
    public static bool CanTargetHost(MatchState state, PlayerId caster, CardInstanceId host, CardDefinition aura) =>
        CanTargetHost(state, caster, host, aura, null);

    public static bool CanTargetHost(MatchState state, PlayerId caster, CardInstanceId host, CardDefinition aura,
        IEnumerable<IReadOnlyList<PlayerId>>? teams)
    {
        if (AnimateDeadRecipe.Matches(aura)) return AnimateDeadRecipe.IsGraveyardCreature(state, host);
        if (state.Cards.TryGet(host) is not { Zone.Kind: ZoneKind.Battlefield })
            return false;
        if (!MatchesHost(state, host, aura))
            return false;
        if (GenericAura.Of(aura) is { } program
            && !IsHostType(state, host, program.Host, caster))
            return false;
        // CR 702.18a / 702.11b: shroud forbids all targeting; hexproof only opponents'.
        return MagicRules.CanTargetByShroudAndHexproof(state, caster, host, teams)
            && !MagicRules.ProtectedFrom(state, host, MagicRules.ProtectionColorsForDefinition(aura));
    }

    /// <summary>
    /// Whether an Aura currently sits on a host it may legally enchant.
    /// </summary>
    /// <remarks>
    /// <para>
    /// CR 303.4c: an Aura attached to an illegal object - as defined by its enchant ability - or
    /// whose host no longer exists is put into its owner's graveyard. For the bounded "Enchant
    /// creature" slice that is a creature on the battlefield which can be enchanted by this Aura.
    /// </para>
    /// <para>
    /// Shroud and hexproof are deliberately NOT consulted. They restrict targeting (CR 702.11b), and
    /// because the enchant ability is a targeting restriction they stop a new Aura being cast at the
    /// host; they do not detach an Aura that is already attached. Consulting them here would send a
    /// legal Aura to the graveyard for a keyword nobody printed on the Aura.
    /// </para>
    /// </remarks>
    public static bool HasLegalHost(MatchState state, CardInstance aura)
    {
        if (aura.AttachedTo is not { } host || !host.IsValid || host == aura.Id)
            return false;

        var definition = state.Cards.GetDefinition(aura.Id);
        if (AnimateDeadRecipe.Matches(definition) && AnimateDeadRecipe.IsGraveyardCreature(state, host))
            return true;

        var card = state.Cards.TryGet(host);

        return card is { Zone.Kind: ZoneKind.Battlefield }
            && MatchesHost(state, host, definition)
            && (GenericAura.Of(definition) is not { YouControl: true } || card.Controller == aura.Controller)
            // CR 702.16n: only this particular grant is ignored for this Aura. Printed protection,
            // temporary protection and protection from another Ward still affect it normally.
            && !MagicRules.ProtectedFrom(state, host, MagicRules.ProtectionSourceColors(state, aura.Id),
                exceptWard: WardRecipe.ForDefinition(definition) is not null || GenericAura.Of(definition) is { KeepsItself: true } ? aura.Id : null)
            && !MagicRules.ProtectedFromSource(state, host, aura.Id);
    }
}

/// <summary>
/// Attaches the resolving Aura to the permanent it was cast at (CR 303.4, 608.3c).
/// </summary>
/// <remarks>
/// <para>
/// One rule for the whole bounded slice: the Aura's target is its host. The target was already
/// checked when the spell was put on the stack (CR 601.2c); <see cref="MagicRules.ResolveTopOfStack"/>
/// checks it again at resolution (CR 608.3b), so reaching this effect means the target is still legal.
/// </para>
/// <para>
/// The host is read from the resolution's own targets, never remembered on the Aura, so a
/// retargeting effect or a fizzle moves the link with it rather than leaving a stale pointer.
/// </para>
/// </remarks>
public sealed class AttachAuraEffect : EffectComponent
{
    public override string Id => "aura:attach";

    public override string Describe() => "attach this Aura to the permanent it enchants";

    public override void Resolve(EffectContext ctx)
    {
        var aura = ctx.Resolution.Source;

        if (!aura.IsValid || ctx.Targets.Count == 0)
            return;

        var host = ctx.Targets[0];

        var definition = ctx.State.Cards.GetDefinition(aura);
        var graveyardAura = AnimateDeadRecipe.Matches(definition);
        if (ctx.State.Cards.TryGet(host) is not { } target
            || (graveyardAura ? !AnimateDeadRecipe.IsGraveyardCreature(ctx.State, host)
                : target.Zone.Kind != ZoneKind.Battlefield || !AuraAttachment.MatchesHost(ctx.State, host, definition)))
        {
            // Defensive guard: ordinary stack resolution checks targets before executing effects.
            // This instruction runs before CompleteResolution moves the Aura onto the battlefield.
            ctx.Log("The Aura has no legal permanent to enchant.");
            return;
        }

        // Written straight to the card's own state, not through the runtime. AttachedTo is a field
        // of CardInstance - the thing a snapshot copies - so a rollback restores the link with no
        // separate event layer, and there is no runtime hook that expresses "attach". The attachment
        // projection tests already rely on this field round-tripping through a snapshot.
        ctx.State.Cards.Get(aura).AttachedTo = host;

        ctx.Log($"Enchants {MagicCardNames.Name(ctx, target)}.");
    }
}
