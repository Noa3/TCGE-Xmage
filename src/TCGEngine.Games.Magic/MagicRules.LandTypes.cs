// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private static readonly (string Type, MagicColors Color, ActivatedAbility Ability)[] IntrinsicLandTypes =
        new[] { ("Plains", MagicColors.White), ("Island", MagicColors.Blue), ("Swamp", MagicColors.Black),
            ("Mountain", MagicColors.Red), ("Forest", MagicColors.Green) }
        .Select(pair => (pair.Item1, pair.Item2, new ActivatedAbility(
            "magic.intrinsic-land:" + pair.Item2.Letter(), "Add {" + pair.Item2.Letter() + "}",
            new ICost[] { new TapCost() }, Array.Empty<ITargetSpec>(),
            new IEffect[] { new AddManaEffect(pair.Item2) }, isManaAbility: true))).ToArray();

    private static readonly int ForestMask = 1 << Array.FindIndex(IntrinsicLandTypes, type => type.Type == MagicBasicLands.Forest);

    internal static bool IsCurrentLand(MatchState state, CardInstance card) =>
        card.Zone.Kind == ZoneKind.Battlefield && !card.IsFaceDown
        && state.Cards.GetDefinition(card.Id).HasType(MagicCardTypes.Land);

    private readonly record struct LandGrant(PlayerId? Controller, int Mask, long Timestamp, bool BloodMoon = false);

    private static IEnumerable<LandGrant> GrantsOf(CardDefinition definition, PlayerId controller, long timestamp)
    {
        foreach (var effect in MagicCardPool.StaticEffectsOf(definition))
        {
            if (effect is PrismaticOmenRecipe.ControlledBasicLandTypes)
                yield return new(controller, (1 << IntrinsicLandTypes.Length) - 1, timestamp);
            else if (effect is AddLandTypeEffect global)
            {
                for (var index = 0; index < IntrinsicLandTypes.Length; index++)
                    if (IntrinsicLandTypes[index].Color == global.Colour) yield return new(null, 1 << index, timestamp);
            }
            else if (effect is BloodMoonStatics.BloodMoonEffect)
                yield return new(null, 0, timestamp, BloodMoon: true);
        }
    }

    private static LandGrant[] ReadAddedLandTypes(MatchState state) => state.Battlefields
        .Where(source => HasPrintedAbilities(source) && state.TryGetPlayer(source.Controller, out var controller) && !controller.HasLost)
        .SelectMany(source => GrantsOf(state.Cards.GetDefinition(source.Id), source.Controller,
            StampOf(source.TurnBound, AdditiveStamp) ?? long.MaxValue)).ToArray();

    private readonly record struct LandTypes(bool Replaced, int Mask)
    {
        internal bool HasBasic(CardDefinition definition, int index) => (Mask & (1 << index)) != 0
            || !Replaced && HasPrintedBasicLandType(definition, IntrinsicLandTypes[index].Type);
    }

    private static readonly int MountainMask = 1 << Array.FindIndex(IntrinsicLandTypes, type => type.Type == MagicBasicLands.Mountain);

    private static readonly int PlainsMask = 1 << Array.FindIndex(IntrinsicLandTypes, type => type.Type == MagicBasicLands.Plains);

    private static LandTypes ApplyLandTypes(PlayerId controller, long? forest, LandGrant[] grants, bool basicLand = false)
    {
        // Blood Moon replaces every nonbasic land's types with Mountain alone (basic lands are untouched).
        if (!basicLand && grants.Any(grant => grant.BloodMoon)) return new(true, MountainMask);
        var mask = forest.HasValue ? ForestMask : 0;
        foreach (var grant in grants)
            if ((grant.Controller is null || grant.Controller == controller) && (!forest.HasValue || grant.Timestamp > forest.Value))
                mask |= grant.Mask;
        return new(forest.HasValue, mask);
    }

    private static LandTypes LandTypesOf(MatchState state, CardInstance land, LandGrant[] grants)
    {
        var current = ApplyLandTypes(land.Controller, StampOf(land.TurnBound, LiegeForest), grants,
            state.Cards.GetDefinition(land.Id).HasType("Basic"));
        // Jinx: "becomes the basic land type of your choice until end of turn" replaces the basic types.
        if (LandTypeStamp.Of(state, land) is { } stampedType
            && Array.FindIndex(IntrinsicLandTypes, item => item.Type == stampedType) is { } stampedIndex && stampedIndex >= 0)
            current = new(true, 1 << stampedIndex);
        // Conversion: "All Mountains are Plains." The effective mask (printed bits included when
        // nothing replaced them yet) swaps Mountain for Plains; the result replaces, so printed
        // Mountains no longer read through HasBasic.
        if (ConversionStatics.Active(state))
        {
            var definition = state.Cards.GetDefinition(land.Id);
            var effective = current.Mask;
            if (!current.Replaced)
                for (var index = 0; index < IntrinsicLandTypes.Length; index++)
                    if (HasPrintedBasicLandType(definition, IntrinsicLandTypes[index].Type)) effective |= 1 << index;
            if ((effective & MountainMask) != 0)
                current = new(true, (effective & ~MountainMask) | PlainsMask);
        }
        // "Enchanted land is a Swamp." / "... the chosen type." Auras attached to this land add their types
        // on top of the layer-4 result (under a Blood Moon they add to the Mountain it became).
        var mask = current.Mask;
        foreach (var type in EnchantedLandType.LandTypeNames(state, land))
        {
            var index = Array.FindIndex(IntrinsicLandTypes, item => item.Type == type);
            if (index >= 0) mask |= 1 << index;
        }
        return new(current.Replaced, mask);
    }

    private int CountSavedControlledSwamps(MatchSnapshot.SnapshotState state, PlayerId controller)
    {
        // Reconstruct from the incoming board and effect order, never from the destination match.
        var living = state.Players.Where(player => !player.HasLost).Select(player => player.Id).ToHashSet();
        var board = state.Cards.Where(card => card.Zone == ZoneId.Battlefield && !card.IsFaceDown)
            .Select(card => (Card: card, Definition: _pool.Find(card.DefinitionId) ?? _pool.RuntimeTokenDefinitionOf(card.DefinitionId)))
            .Where(row => row.Definition is not null).ToArray();
        var grants = board.Where(row => living.Contains(row.Card.Controller.Value) && !row.Card.TurnBound.Any(e => e.Kind == LiegeForest))
            .SelectMany(row => GrantsOf(row.Definition!, row.Card.Controller, SavedStamp(row.Card, AdditiveStamp) ?? long.MaxValue)).ToArray();
        var swamp = Array.FindIndex(IntrinsicLandTypes, type => type.Type == MagicBasicLands.Swamp);
        return board.Count(row => row.Card.Controller == controller && row.Definition!.HasType(MagicCardTypes.Land)
            && ApplyLandTypes(controller, SavedStamp(row.Card, LiegeForest), grants, row.Definition.HasType("Basic")).HasBasic(row.Definition, swamp));
    }

    internal static bool HasPrintedBasicLandType(CardDefinition definition, string landType)
    {
        // Imported subtype fields can contain several whitespace-separated types, such as Plains Island.
        foreach (var field in definition.Types)
        {
            var remaining = field.AsSpan();
            while (!remaining.IsEmpty)
            {
                remaining = remaining.TrimStart();
                var end = 0;
                while (end < remaining.Length && !char.IsWhiteSpace(remaining[end])) end++;
                if (remaining[..end].Equals(landType.AsSpan(), StringComparison.OrdinalIgnoreCase)) return true;
                remaining = remaining[end..];
            }
        }
        return false;
    }

    internal static int CountCurrentControlledIslands(MatchState state, PlayerId controller) =>
        CountCurrentLands(state, controller, MagicBasicLands.Island);

    /// <summary>Land subtypes inherent to the card, including characteristic-defining types in other zones.</summary>
    internal static bool HasLandSubtype(CardDefinition definition, string type)
    {
        if (!definition.HasType(MagicCardTypes.Land)) return false;
        if (HasPrintedBasicLandType(definition, type)) return true;
        if (PlanarNexusRecipe.HasCharacteristic(definition))
            return type != MagicCardTypes.Land && PlanarNexusRecipe.Types.Contains(type, StringComparer.OrdinalIgnoreCase);
        if (type != "Urza’s") return false;
        // Preserve the legacy source spellings without changing what the catalogue records.
        if (HasPrintedBasicLandType(definition, "Urza's")) return true;
        if (!HasPrintedBasicLandType(definition, "Urza")) return false;
        var tokens = definition.Types.SelectMany(field => field.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return tokens.Zip(tokens.Skip(1)).Any(pair => pair.First.Equals("Urza", StringComparison.OrdinalIgnoreCase)
            && pair.Second.Equals("s", StringComparison.OrdinalIgnoreCase));
    }

    internal static int CountCurrentLands(MatchState state, PlayerId? controller, string? basicLandType, bool basicOnly = false)
    {
        // Use the same layer-4 result for mana, counts, landwalk and public types.
        var typeIndex = basicLandType is null ? -1 : Array.FindIndex(IntrinsicLandTypes, type => type.Type == basicLandType);
        if (basicLandType is not null && typeIndex < 0) throw new ArgumentOutOfRangeException(nameof(basicLandType));
        var added = basicLandType is null ? [] : ReadAddedLandTypes(state);
        return state.Battlefields.Count(card => (controller is null || card.Controller == controller) && IsCurrentLand(state, card)
            && (!basicOnly || state.Cards.GetDefinition(card.Id).HasType("Basic"))
            && (basicLandType is null || LandTypesOf(state, card, added).HasBasic(state.Cards.GetDefinition(card.Id), typeIndex)));
    }

    private static readonly HashSet<string> LandSubtypes = new(MagicBasicLands.All.Concat(PlanarNexusRecipe.Types.Skip(1))
        .Append("Urza's"), StringComparer.OrdinalIgnoreCase);

    internal static bool HasCurrentLandSubtype(MatchState state, CardInstance land, string type)
    {
        if (!IsCurrentLand(state, land)) return false;
        var definition = state.Cards.GetDefinition(land.Id);
        var index = Array.FindIndex(IntrinsicLandTypes, item => item.Type.Equals(type, StringComparison.OrdinalIgnoreCase));
        return index >= 0 ? LandTypesOf(state, land, ReadAddedLandTypes(state)).HasBasic(definition, index)
            : HasPrintedAbilities(land) && HasLandSubtype(definition, type);
    }

    public IReadOnlyList<string>? GetCardTypesForView(MatchState state, CardInstance card)
    {
        var projected = ProjectLandTypes(state, card);
        var types = projected ?? UnanimatedTypeSymbols(state, card);
        return Animated(state, card, types) ? AddAnimatedCreatureType(types) : projected;
    }

    private static IReadOnlyList<string>? ProjectLandTypes(MatchState state, CardInstance card)
    {
        if (IsFaceDownObject(card)) return null;
        var definition = state.Cards.GetDefinition(card.Id);
        if (IsBestowedAura(state, card)) return BestowRecipe.AuraTypes;
        var definingTypes = PlanarNexusRecipe.HasCharacteristic(definition) ? PlanarNexusRecipe.Types : null;
        // CurrentTypeSymbols calls this for lands. Project the land layer from its inputs, not from that result.
        if (!IsCurrentLand(state, card)) return definingTypes;
        var current = LandTypesOf(state, card, ReadAddedLandTypes(state));
        if (current.Mask == 0) return definingTypes;
        // CR 305.7 removes the land subtypes, not supertypes, other card types, or their subtypes.
        var types = current.Replaced ? definition.Types.Select(field => string.Join(' ', field.Replace("Urza s", "Urza's", StringComparison.Ordinal)
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Where(word => !LandSubtypes.Contains(word))))
                .Where(field => field.Length != 0).ToList()
            : (definingTypes ?? definition.Types).ToList();
        for (var index = 0; index < IntrinsicLandTypes.Length; index++)
            if ((current.Mask & (1 << index)) != 0 && (current.Replaced || !HasPrintedBasicLandType(definition, IntrinsicLandTypes[index].Type)))
                types.Add(IntrinsicLandTypes[index].Type);
        return types;
    }

    internal IEnumerable<ActivatedAbility> GetCurrentActivatedAbilities(MatchState state, CardInstance card)
    {
        // Phased out (CR 702.26): treated as though it does not exist; no abilities at all.
        if (card.PhasedOut) yield break;
        // Layer 6: a creature that has lost all abilities has no activated abilities, mana abilities included.
        if (SelfAnimation.HasNoAbilities(card)) yield break;
        // "Its activated abilities can't be activated" (an attached Aura): none, mana abilities included (CR 602.5a).
        if (GenericAura.Restricts(state, card, aura => aura.NoActivatedAbilities)) yield break;
        // Detain (CR 701.35a): its activated abilities can't be activated, mana abilities included.
        if (Detain.Is(state, card)) yield break;
        // Null Rod: "Activated abilities of artifacts can't be activated." - every activated
        // ability (mana abilities included) of an artifact permanent is suppressed.
        if (HasCurrentType(state, card.Id, MagicCardTypes.Artifact) && ArtifactActivationBan.Forbids(state)) yield break;
        // Faith's Fetters: activated abilities can't be activated unless they're mana abilities.
        var noNonManaAbilities = GenericAura.Restricts(state, card, aura => aura.NoActivatedUnlessMana);
        // Blood Moon: a nonbasic land loses all of its abilities (CR 613.6); the intrinsic Mountain tap below remains.
        var bloodMooned = BloodMoonStatics.Affects(state, card);
        // Titania's Song: an animated artifact has lost all its abilities, activated included.
        var titaniaAnimated = TitaniaSongStatics.Applies(state, card);
        var printed = !bloodMooned && !titaniaAnimated && HasPrintedAbilities(card) ? _pool.GetActivatedAbilities(state.Cards.GetDefinition(card.Id)) : [];
        // Graveyard abilities (Unearth, "Return ~ from your graveyard ...") do not function on the battlefield.
        foreach (var ability in printed)
            if (!GraveyardActivations.IsGraveyardAbility(ability) && !GraveyardActivations.IsHandAbility(ability)
                && (!noNonManaAbilities || ability.IsManaAbility))
                yield return ability.Activation.Contains(PowerUpCostReduction.Instance) && PowerUpCostReduction.Entered(state, card)
                    ? PowerUpCostReduction.Reduce(ability, _pool.GetManaCost(state.Cards.GetDefinition(card.Id))) : ability;
        // Mana abilities granted by an attached Aura or a "<type>s you control have" permanent (GrantedAbilities).
        if (!card.IsFaceDown && !bloodMooned)
            foreach (var granted in GrantedAbilities.For(state, card))
                if (!noNonManaAbilities || granted.IsManaAbility) yield return granted;
        if (!IsCurrentLand(state, card)) yield break;
        var definition = state.Cards.GetDefinition(card.Id);
        var current = LandTypesOf(state, card, ReadAddedLandTypes(state));
        for (var index = 0; index < IntrinsicLandTypes.Length; index++)
        {
            var intrinsic = IntrinsicLandTypes[index];
            // CR 305.6 applies to printed basic land types too, including nonbasic dual lands.
            if (!current.HasBasic(definition, index)) continue;
            // A printed unrestricted single-mana tap already supplies this exact capability.
            if (printed.Any(ability => ability.IsManaAbility && ability.Activation.Count == 0
                && ability.Costs is { Count: 1 } && ability.Costs[0] is TapCost && ability.Targets.Count == 0
                && ability.Effects is { Count: 1 } && ability.Effects[0] is AddManaEffect mana
                && mana.Color == intrinsic.Color && mana.Amount == 1)) continue;
            yield return intrinsic.Ability;
        }
    }
}
