// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    internal static (int Power, int Toughness)? CharacteristicBase(MatchState state, CardInstance card, CardDefinition definition) =>
        PlagueRatsRecipe.CurrentBase(state, card, definition) ?? SwampCreatureStatsRecipe.CurrentBase(state, card, definition)
        ?? KeldonWarlordRecipe.CurrentBase(state, card, definition)
        ?? CountingCharacteristics.CurrentBase(state, card, definition);

    public (int Power, int Toughness)? GetCardStatsForView(MatchState state, CardInstance card)
    {
        // Concealed objects keep the separate masked projection, not their underlying identity.
        if (card.IsFaceDown) return null;
        if (IsBestowedAura(state, card)) return (0, 0); // No printed creature stats in Aura form.
        var definition = state.Cards.GetDefinition(card.Id);
        // Outside the battlefield show a zone-independent CDA and perpetual growth, never battlefield-only buffs.
        if (card.Zone.Kind != ZoneKind.Battlefield)
        {
            var cda = CharacteristicBase(state, card, definition);
            var bonus = PerpetualStatBonus(card);
            if (bonus == 0 || !definition.HasType(MagicCardTypes.Creature)) return cda;
            var (power, toughness) = cda ?? (definition.Stats.Power, definition.Stats.Toughness);
            return (BoundedCurrentStat(power + bonus), BoundedCurrentStat(toughness + bonus));
        }
        if (!HasCurrentType(state, card.Id, MagicCardTypes.Creature)) return null;
        return (PowerOf(state, card), ToughnessOf(state, card));
    }

    public IReadOnlyList<string>? GetCardKeywordsForView(MatchState state, CardInstance card)
    {
        // Project supported live grants, not arbitrary TurnBound metadata or private printed faces.
        if (card.Zone.Kind != ZoneKind.Battlefield || card.IsFaceDown)
            return null;
        if (SelfAnimation.HasNoAbilities(card))
            return SelfAnimation.KeywordsAfterNoAbilities(card).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var printed = state.Cards.GetDefinition(card.Id).Keywords;
        List<string>? current = !HasPrintedAbilities(card) && printed.Count != 0 ? [] : null;
        if (PrimordialHydraRecipe.HasTrample(state, card)) Append(MagicKeywords.Trample);
        foreach (var landwalk in AlphaSubtypeLandwalkRecipe.LandwalksFor(state, card.Id)) Append(landwalk);
        foreach (var granted in StaticCreatureGrants.KeywordsFor(state, card)) Append(granted);
        foreach (var granted in Soulbond.KeywordsFor(state, card)) Append(granted);
        foreach (var effect in card.TurnBound)
        {
            if (effect.Keyword is not { } keyword || !OracleInterpreter.ReadKeywords.Add(keyword)) continue;
            if (current is null)
            {
                if (printed.Contains(keyword, StringComparer.Ordinal)) continue;
                current = printed.ToList();
            }
            if (!current.Contains(keyword, StringComparer.Ordinal)) current.Add(keyword);
        }
        // Keyword counters grant their keyword ("flying counter", CR 122.1f).
        foreach (var counter in card.Counters)
            if (counter.Amount > 0 && OracleInterpreter.ReadKeywords.Add(counter.Type)) Append(counter.Type);
        // Traverse the card store once per host, not once for every keyword.
        // Reuse the live consumers' readers and their distinct legality policies.
        HashSet<string>? genericKeywords = null;
        HashSet<string>? singleAuraKeywords = null;
        var hasForge = false;
        var hasAvacyn = false;
        foreach (var source in state.Battlefields)
        {
            if (!hasForge) hasForge = DarksteelForgeRecipe.IsGrantingSource(state, source, card.Controller);
            if (!hasAvacyn) hasAvacyn = AvacynStatics.IsGrantingSource(state, source, card.Controller, card.Id);
            if (source.IsFaceDown || source.AttachedTo != card.Id || source.Id == card.Id) continue;
            var definition = state.Cards.GetDefinition(source.Id);
            if (WardRecipe.ForDefinition(definition) is { } ward && HasCurrentType(state, card.Id, MagicCardTypes.Creature))
            {
                Append(ward.Keyword);
                continue;
            }
            if (EquipmentAttachment.IsEquipment(definition) && state.Cards.TryGet(source.Id) is { } equipmentCard
                && EquipmentAttachment.ActiveRules(state, equipmentCard, card.Id) is { } equipment)
            {
                foreach (var keyword in EquipmentAttachment.ConsumedKeywordGrants)
                    if (equipment.Grants(keyword)) GrantGeneric(keyword);
                // "During your turn, equipped creature has flying." (Dragoon's Lance), held only on its controller's turn.
                if (state.ActivePlayer == card.Controller)
                    foreach (var line in definition.OracleText.Split('$'))
                    {
                        var trimmed = line.Trim();
                        if (!trimmed.StartsWith("During your turn, equipped creature has ", StringComparison.Ordinal)) continue;
                        if (KeywordGrants.Parse(trimmed["During your turn, equipped creature has ".Length..].TrimEnd('.')) is { } conditionalKeywords)
                            foreach (var keyword in conditionalKeywords) Append(keyword);
                    }
                continue;
            }
            if (!AuraAttachment.IsAura(definition) || !AuraAttachment.HasLegalHost(state, source)) continue;
            if (WardRecipe.ForDefinition(definition) is { } attachedWard)
                Append(attachedWard.Keyword);
            if (FearAuraRecipe.Matches(definition) && !LoseSourceKeywordEffect.PrecedesLoss(source, MagicKeywords.Fear))
                Append(MagicKeywords.Fear);
            if (BurrowingRecipe.Matches(definition))
            {
                Append(MagicKeywords.Mountainwalk);
                continue;
            }
            var vigilance = AuraAttachment.ReadVigilance(definition);
            if (vigilance is not null) GrantSingle(MagicKeywords.Vigilance);
            if (vigilance is { GrantsFlying: true } || AuraAttachment.ReadFlying(definition) is not null)
                GrantSingle(MagicKeywords.Flying);
            if (AuraAttachment.ReadReach(definition) is not null) GrantSingle(MagicKeywords.Reach);
            if (AuraAttachment.ReadHaste(definition) is not null) GrantSingle(MagicKeywords.Haste);
            if (AuraAttachment.ReadKeywordGrant(definition) is { } generic)
                foreach (var keyword in generic.Keywords)
                    if (KeywordGrants.IsConsumed(keyword)) GrantGeneric(keyword);
            if (CountedAuraRecipe.ReadModifier(definition)?.Keyword is { } countedKeyword)
                GrantGeneric(countedKeyword);
            if (GenericAura.Of(definition) is { } genericAura)
                foreach (var keyword in genericAura.Keywords)
                    if (KeywordGrants.IsConsumed(keyword) && !LoseSourceKeywordEffect.PrecedesLoss(source, keyword)) GrantGeneric(keyword);
        }
        if (hasForge && DarksteelForgeRecipe.IsArtifact(state, card)) Append(MagicKeywords.Indestructible);
        if (hasAvacyn) Append(MagicKeywords.Indestructible);
        if (genericKeywords is not null)
            foreach (var keyword in KeywordGrants.Consumed)
                if (genericKeywords.Contains(keyword)) Append(keyword);
        if (singleAuraKeywords is not null)
            foreach (var keyword in new[] { MagicKeywords.Flying, MagicKeywords.Reach, MagicKeywords.Vigilance, MagicKeywords.Haste })
                if (singleAuraKeywords.Contains(keyword)) Append(keyword);
        // Use the actual combat consumers for keywords affected by a layer-6 loss.
        foreach (var keyword in LoseSourceKeywordEffect.RemovableKeywords)
        {
            if (LoseSourceKeywordEffect.LastLoss(card, keyword) < 0) continue;
            if (keyword == MagicKeywords.Trample ? SourceHasDamageKeyword(state, card.Id, keyword) : HasBlockingKeyword(state, card, keyword))
                Append(keyword);
            else
                (current ??= printed.ToList()).Remove(keyword);
        }
        return current;

        void GrantGeneric(string keyword) => (genericKeywords ??= new HashSet<string>(StringComparer.Ordinal)).Add(keyword);
        void GrantSingle(string keyword) => (singleAuraKeywords ??= new HashSet<string>(StringComparer.Ordinal)).Add(keyword);
        void Append(string keyword)
        {
            current ??= printed.ToList();
            if (!current.Contains(keyword, StringComparer.Ordinal)) current.Add(keyword);
        }
    }
}
