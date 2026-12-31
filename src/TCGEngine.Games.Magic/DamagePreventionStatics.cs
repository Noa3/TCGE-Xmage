// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Static damage-prevention shields printed on permanents and Auras: self shields limited by the source
/// ("... to Uncle Istvan by creatures."), shields on enchanted/equipped creatures, and group shields
/// ("Prevent all damage that would be dealt to creatures you control."). Read from the battlefield at
/// damage time by <see cref="PreventsPermanentDamage"/> and <see cref="PreventsPlayerDamage"/>.
/// </summary>
internal static partial class DamagePreventionStatics
{
    private enum Kind { All, CombatOnly, NoncombatOnly }
    private enum TargetMode
    {
        Self, EnchantedHost, EquippedHost, AnyCreature, ControlledCreature, OtherControlledCreature,
        ControlledTokenCreature, AttackingControlledCreature, AttackingArtifactControlledCreature,
        OtherAttackingControlledSoldier, Player, PlayerOrControlledCreature, PlayerOrOtherControlledPermanent,
    }
    private enum SourceMode
    {
        Any, Creature, ArtifactCreature, ArtifactSource, FirstStrikeCreature, EnchantedCreature,
        BlockingShielded, BlockedByShielded, ControlledSource, ControlledCreatureSource,
        EnchantedHost, EquippedHost, Self,
    }

    private sealed record Shield(Kind Kind, TargetMode? To, SourceMode? By, bool Either, bool YourTurnOnly);

    [GeneratedRegex(@"\APrevent all (?<kind>combat |noncombat )?damage that would be dealt to and dealt by (?<who>.+?)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ToAndByLine();

    [GeneratedRegex(@"\APrevent all (?<kind>combat |noncombat )?damage that would be dealt to (?<to>.+?)(?: by (?<by>.+?))?\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ToLine();

    [GeneratedRegex(@"\APrevent all (?<kind>combat |noncombat )?damage that would be dealt by (?<by>.+?)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ByLine();

    private static readonly ConcurrentDictionary<string, Shield?> Cache = new(StringComparer.Ordinal);

    internal static bool IsLine(CardDefinition definition, string line) => Read(definition.Name, line) is not null;

    internal static bool Has(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(line => IsLine(definition, line));

    private static Shield? Read(string name, string line)
    {
        var text = ExactActivationBody.WithoutReminder(line.Trim()).Trim();
        if (text.Length == 0) return null;
        return Cache.GetOrAdd(name + "|" + text, _ => Parse(name, text));
    }

    private static Shield? Parse(string name, string text)
    {
        var yourTurn = false;
        if (text.StartsWith("During your turn, ", StringComparison.Ordinal))
        {
            yourTurn = true;
            text = text["During your turn, ".Length..];
        }
        var kind = Kind.All;
        string kindText;
        Match match;
        if (ToAndByLine().Match(text) is { Success: true } both)
        {
            kindText = both.Groups["kind"].Value;
            if (ParseKind(kindText) is not { } parsedKind) return null;
            var who = both.Groups["who"].Value;
            var to = ParseTarget(name, who);
            var by = ParseSource(name, who);
            return to is null || by is null ? null : new Shield(parsedKind, to, by, Either: true, yourTurn);
        }
        if (ToLine().Match(text) is { Success: true } toLine)
        {
            kindText = toLine.Groups["kind"].Value;
            if (ParseKind(kindText) is not { } parsedKind) return null;
            var to = ParseTarget(name, toLine.Groups["to"].Value);
            if (to is null) return null;
            var byText = toLine.Groups["by"].Success ? toLine.Groups["by"].Value : null;
            var by = byText is null ? SourceMode.Any : ParseSource(name, byText);
            return by is null ? null : new Shield(parsedKind, to, by, Either: false, yourTurn);
        }
        if (ByLine().Match(text) is { Success: true } byLine)
        {
            kindText = byLine.Groups["kind"].Value;
            if (ParseKind(kindText) is not { } parsedKind) return null;
            var by = ParseSource(name, byLine.Groups["by"].Value);
            return by is null ? null : new Shield(parsedKind, To: null, by, Either: true, yourTurn);
        }
        return null;
    }

    private static Kind? ParseKind(string text) => text switch
    {
        "" => Kind.All, "combat " => Kind.CombatOnly, "noncombat " => Kind.NoncombatOnly, _ => null,
    };

    private static TargetMode? ParseTarget(string name, string who) => who.Trim() switch
    {
        "you" => TargetMode.Player,
        "you and creatures you control" => TargetMode.PlayerOrControlledCreature,
        "you and other permanents you control" => TargetMode.PlayerOrOtherControlledPermanent,
        "creatures" => TargetMode.AnyCreature,
        "creatures you control" => TargetMode.ControlledCreature,
        "other creatures you control" => TargetMode.OtherControlledCreature,
        "creature tokens you control" => TargetMode.ControlledTokenCreature,
        "attacking creatures you control" => TargetMode.AttackingControlledCreature,
        "attacking artifact creatures you control" => TargetMode.AttackingArtifactControlledCreature,
        "other attacking Soldiers you control" => TargetMode.OtherAttackingControlledSoldier,
        "enchanted creature" => TargetMode.EnchantedHost,
        "equipped creature" => TargetMode.EquippedHost,
        _ when IsSelf(who, name) => TargetMode.Self,
        _ => null,
    };

    private static SourceMode? ParseSource(string name, string who) => who.Trim() switch
    {
        "creatures" => SourceMode.Creature,
        "artifact creatures" => SourceMode.ArtifactCreature,
        "artifact sources" => SourceMode.ArtifactSource,
        "creatures with first strike" => SourceMode.FirstStrikeCreature,
        "enchanted creatures" => SourceMode.EnchantedCreature,
        "creatures blocking it" => SourceMode.BlockingShielded,
        "creatures it's blocking" => SourceMode.BlockedByShielded,
        "sources you control" => SourceMode.ControlledSource,
        "creatures you control" => SourceMode.ControlledCreatureSource,
        "enchanted creature" => SourceMode.EnchantedHost,
        "equipped creature" => SourceMode.EquippedHost,
        _ when IsSelf(who, name) => SourceMode.Self,
        _ => null,
    };

    private static bool IsSelf(string who, string name) => who == name
        || who is "this creature" or "this permanent" or "this artifact" or "this enchantment" or "this land"
        || name.IndexOf(", ", StringComparison.Ordinal) is > 0 and var comma && who == name[..comma];

    internal static bool PreventsPermanentDamage(MatchState state, CardInstanceId source, CardInstanceId target, bool combat) =>
        Apply(state, source, target, targetPlayer: false, player: default, combat);

    internal static bool PreventsPlayerDamage(MatchState state, CardInstanceId source, PlayerId target, bool combat) =>
        Apply(state, source, targetCard: default, targetPlayer: true, player: target, combat);

    private static bool Apply(MatchState state, CardInstanceId source, CardInstanceId targetCard, bool targetPlayer, PlayerId player, bool combat)
    {
        foreach (var shieldCard in state.Battlefields)
        {
            if (shieldCard.IsFaceDown || shieldCard.PhasedOut) continue;
            var definition = state.Cards.GetDefinition(shieldCard.Id);
            if (!definition.OracleText.Contains("Prevent all ", StringComparison.Ordinal)) continue;
            foreach (var line in definition.OracleText.Split('$'))
            {
                if (Read(definition.Name, line) is not { } shield) continue;
                // The damage pipeline named this shield as the one that still prevented the bolt (DamagePreventedEvent "prevention"): a permanent
                // that switched its own prevention off (Glittering Lion/Lynx, paid by any player) is not shielded by its printed line any more.
                if (shield is { To: TargetMode.Self, Either: false } && shieldCard.HasTurnBound(DisableOwnDamagePreventionEffect.Kind)) continue;
                if (shield.YourTurnOnly && state.ActivePlayer != shieldCard.Controller) continue;
                if (shield.Kind == Kind.CombatOnly && !combat) continue;
                if (shield.Kind == Kind.NoncombatOnly && combat) continue;
                if (shield.Either)
                {
                    if (shield.To is { } to && MatchesTarget(state, shieldCard, definition, to, targetCard, targetPlayer, player))
                        return true;
                    if (shield.By is { } by && MatchesSource(state, shieldCard, definition, by, source, targetCard))
                        return true;
                    continue;
                }
                if (shield.To is { } requiredTo && !MatchesTarget(state, shieldCard, definition, requiredTo, targetCard, targetPlayer, player))
                    continue;
                if (shield.By is { } requiredBy && !MatchesSource(state, shieldCard, definition, requiredBy, source, targetCard))
                    continue;
                return true;
            }
        }
        return false;
    }

    private static bool MatchesTarget(MatchState state, CardInstance shieldCard, CardDefinition shieldDefinition,
        TargetMode mode, CardInstanceId targetCard, bool targetPlayer, PlayerId player)
    {
        if (mode is TargetMode.Player or TargetMode.PlayerOrControlledCreature or TargetMode.PlayerOrOtherControlledPermanent)
        {
            if (targetPlayer) return player == shieldCard.Controller;
            if (!targetCard.IsValid || state.Cards.TryGet(targetCard) is not { Zone.Kind: ZoneKind.Battlefield } target) return false;
            if (mode == TargetMode.Player) return false;
            if (target.Controller != shieldCard.Controller) return false;
            if (mode == TargetMode.PlayerOrControlledCreature)
                return MagicRules.HasCurrentType(state, targetCard, MagicCardTypes.Creature);
            return targetCard != shieldCard.Id;
        }
        if (targetPlayer || !targetCard.IsValid || state.Cards.TryGet(targetCard) is not { Zone.Kind: ZoneKind.Battlefield } card) return false;
        return mode switch
        {
            TargetMode.Self => targetCard == shieldCard.Id,
            TargetMode.EnchantedHost => shieldCard.AttachedTo == targetCard
                && AuraAttachment.IsAura(shieldDefinition) && AuraAttachment.HasLegalHost(state, shieldCard),
            TargetMode.EquippedHost => shieldCard.AttachedTo == targetCard && EquipmentAttachment.IsEquipment(shieldDefinition),
            TargetMode.AnyCreature => MagicRules.HasCurrentType(state, targetCard, MagicCardTypes.Creature),
            TargetMode.ControlledCreature => MagicRules.HasCurrentType(state, targetCard, MagicCardTypes.Creature)
                && card.Controller == shieldCard.Controller,
            TargetMode.OtherControlledCreature => targetCard != shieldCard.Id
                && MagicRules.HasCurrentType(state, targetCard, MagicCardTypes.Creature) && card.Controller == shieldCard.Controller,
            TargetMode.ControlledTokenCreature => card.IsToken
                && MagicRules.HasCurrentType(state, targetCard, MagicCardTypes.Creature) && card.Controller == shieldCard.Controller,
            TargetMode.AttackingControlledCreature => card.IsAttacking
                && MagicRules.HasCurrentType(state, targetCard, MagicCardTypes.Creature) && card.Controller == shieldCard.Controller,
            TargetMode.AttackingArtifactControlledCreature => card.IsAttacking
                && MagicRules.HasCurrentType(state, targetCard, MagicCardTypes.Creature)
                && MagicRules.HasCurrentType(state, targetCard, MagicCardTypes.Artifact)
                && card.Controller == shieldCard.Controller,
            TargetMode.OtherAttackingControlledSoldier => targetCard != shieldCard.Id && card.IsAttacking
                && MagicRules.HasCurrentType(state, targetCard, MagicCardTypes.Creature)
                && card.Controller == shieldCard.Controller && MagicRules.HasCurrentSubtype(state, targetCard, "Soldier"),
            _ => false,
        };
    }

    private static bool MatchesSource(MatchState state, CardInstance shieldCard, CardDefinition shieldDefinition,
        SourceMode mode, CardInstanceId source, CardInstanceId targetCard)
    {
        if (mode == SourceMode.Any) return true;
        if (!source.IsValid || state.Cards.TryGet(source) is not { } sourceCard) return false;
        return mode switch
        {
            SourceMode.Creature => MagicRules.HasCurrentType(state, source, MagicCardTypes.Creature),
            SourceMode.ArtifactCreature => MagicRules.HasCurrentType(state, source, MagicCardTypes.Creature)
                && MagicRules.HasCurrentType(state, source, MagicCardTypes.Artifact),
            SourceMode.ArtifactSource => MagicRules.HasCurrentType(state, source, MagicCardTypes.Artifact),
            SourceMode.FirstStrikeCreature => MagicRules.HasCurrentType(state, source, MagicCardTypes.Creature)
                && MagicRules.HasBlockingKeyword(state, sourceCard, MagicKeywords.FirstStrike),
            SourceMode.EnchantedCreature => MagicRules.HasCurrentType(state, source, MagicCardTypes.Creature)
                && state.Battlefields.Any(aura => aura.Id != source && aura.AttachedTo == source && !aura.IsFaceDown
                    && AuraAttachment.IsAura(state.Cards.GetDefinition(aura.Id)) && AuraAttachment.HasLegalHost(state, aura)),
            SourceMode.BlockingShielded => targetCard.IsValid && state.Cards.TryGet(targetCard) is { } target
                && target.BlockedBy.Contains(source),
            SourceMode.BlockedByShielded => targetCard.IsValid && state.Cards.TryGet(targetCard) is { } blocked
                && sourceCard.BlockedBy.Contains(targetCard),
            SourceMode.ControlledSource => sourceCard.Controller == shieldCard.Controller,
            SourceMode.ControlledCreatureSource => sourceCard.Controller == shieldCard.Controller
                && MagicRules.HasCurrentType(state, source, MagicCardTypes.Creature),
            SourceMode.EnchantedHost => shieldCard.AttachedTo == source
                && AuraAttachment.IsAura(shieldDefinition) && AuraAttachment.HasLegalHost(state, shieldCard),
            SourceMode.EquippedHost => shieldCard.AttachedTo == source && EquipmentAttachment.IsEquipment(shieldDefinition),
            SourceMode.Self => source == shieldCard.Id,
            _ => false,
        };
    }
}
