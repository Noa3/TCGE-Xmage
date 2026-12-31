// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>A flat bounded search with explicit commitment, destination and arrival policy.</summary>
internal partial class EntryLibrarySearchEffect(string subject, bool optionalSearch = true,
    bool toBattlefield = false, bool tapOnArrival = false, bool forSpell = false, int maximumCards = 1, bool splitToHand = false, bool forActivation = false, bool revealSelected = true, bool toLibraryTop = false, bool exileTargetController = false, bool toGraveyard = false, bool shareLandType = false,
    IReadOnlyList<string>? namedCards = null, bool includeGraveyard = false, bool anyNumber = false) : EffectComponent
{
    private enum SubjectKind { BasicLand, PanoramaBasicLand, PairedLandTypes, Aura, LargeCreature, Myr, MidValueArtifact, SmallCreature, SmallArtifact, TwoArtifact, ThreeArtifact, LargeArtifact, Forest, Plains, NonForestLandType, Land, BasicLandOrGate, Card, Artifact, Enchantment, Creature, ArtifactOrEnchantment, InstantOrSorcery, Sorcery, SmallToughnessCreature, Generic, Named }
    private readonly SubjectKind _kind = namedCards is { Count: > 0 } ? SubjectKind.Named : KindOf(subject);
    internal IReadOnlyList<string> NamedCards { get; } = namedCards is { Count: > 0 }
        ? Array.AsReadOnly(namedCards.Distinct(StringComparer.OrdinalIgnoreCase).ToArray()) : Array.Empty<string>();
    internal bool IncludeGraveyard { get; } = includeGraveyard;
    internal bool AnyNumber { get; } = anyNumber && namedCards is { Count: > 0 }
        ? true : anyNumber ? throw new ArgumentException("Only a named-card search can choose any number.") : false;
    // A card kind the shared kind reader understands ("Goblin", "instant or sorcery", "legendary creature"): read generically.
    private readonly Func<CardDefinition, bool>? _matches = TopCardsPickEffect.KindMatcher(subject);
    internal bool IsGenericSubject => _kind == SubjectKind.Generic;
    public string Subject { get; } = subject;
    public bool OptionalSearch { get; } = optionalSearch;
    public bool ToBattlefield { get; } = toBattlefield;
    public bool TapOnArrival { get; } = tapOnArrival;
    public bool ForSpell { get; } = forSpell;
    public bool ExileTargetController { get; } = exileTargetController;
    public bool ForActivation { get; } = forActivation && forSpell ? throw new ArgumentException("A search cannot be both a spell and an activation.") : forActivation;
    internal StackItemKind SourceKind => ForSpell ? StackItemKind.Spell : ForActivation ? StackItemKind.ActivatedAbility : StackItemKind.TriggeredAbility;
    public bool SplitToHand { get; } = splitToHand;
    public bool RevealSelected { get; } = revealSelected;
    public bool ToLibraryTop { get; } = toLibraryTop && (toBattlefield || splitToHand)
        ? throw new ArgumentException("Top-library placement cannot also use a battlefield or split destination.") : toLibraryTop;
    internal virtual int? AtomicLibraryPlacementIndex => null;
    // "search your library for a creature card and put that card into your graveyard": one card, not revealed (CR 701.23).
    public bool ToGraveyard { get; } = toGraveyard && (toBattlefield || splitToHand || toLibraryTop || exileTargetController
        || tapOnArrival || maximumCards != 1 || revealSelected)
        ? throw new ArgumentException("This graveyard search finds one card without revealing it.") : toGraveyard;
    /// <summary>"cards that share a land type" (Myriad Landscape): every chosen card must share a basic land type with the others.</summary>
    internal bool ShareLandType { get; } = shareLandType;
    internal bool RequiresFind => _kind == SubjectKind.Card;
    internal bool UsesLibraryPower => _kind == SubjectKind.SmallCreature;
    internal bool UsesLibraryToughness => _kind == SubjectKind.SmallToughnessCreature;
    internal bool UsesLiveLibraryStats => UsesLibraryPower || UsesLibraryToughness;
    internal LibraryCreatureStatsContext? ReadLibraryStatsContext(MatchState state, PlayerId owner) => UsesLiveLibraryStats
        ? new(MagicRules.CountCurrentLands(state, owner, MagicBasicLands.Swamp), PlagueRatsRecipe.Count(state),
            new(() => KeldonWarlordRecipe.Count(state, owner))) : null;
    internal virtual int MinimumCards(int availableCards) => RequiresFind ? Math.Min(1, availableCards) : 0;
    internal bool ExilesSelection => this is ThreeCardLibraryExileEffect or MyrIncubatorSearchEffect;
    public virtual int MaximumCards { get; } = anyNumber ? int.MaxValue
        : maximumCards is 1 or 2
        || maximumCards == 3 && (subject == "basic land" || namedCards is { Count: > 0 })
        || maximumCards == 10 && subject == "land" && forSpell && toBattlefield && tapOnArrival
            && !optionalSearch && !splitToHand && !forActivation && !toLibraryTop && !exileTargetController
        ? maximumCards : throw new ArgumentOutOfRangeException(nameof(maximumCards));
    public override string Id => "entry-library-search:" + Subject + (OptionalSearch ? string.Empty : ":mandatory")
        + (ToBattlefield ? ":battlefield" + (TapOnArrival ? ":tapped" : string.Empty) : string.Empty)
        + (MaximumCards switch { 2 => ":max2", 3 => ":max3", 10 => ":max10", _ => string.Empty })
        + (AnyNumber ? ":any" : string.Empty)
        + (IncludeGraveyard ? ":and-graveyard" : string.Empty)
        + (SplitToHand ? ":split-hand" : string.Empty)
        + (ForSpell ? ":spell" : ForActivation ? ":activation" : string.Empty)
        + (RevealSelected ? string.Empty : ":unrevealed")
        + (ToLibraryTop ? ":library-top" : string.Empty)
        + (ToGraveyard ? ":graveyard" : string.Empty)
        + (ExileTargetController ? ":exiled-controller" : string.Empty)
        + (ShareLandType ? ":share-type" : string.Empty);
    public override string Describe() => "search your " + (IncludeGraveyard ? "library and/or graveyard" : "library") + " for " + Description;
    internal string Description => AnyNumber ? "any number of " + SelectionDescription
        : MaximumCards == 1 ? Describe(true)
        : "up to " + EntryLibrarySearchRequest.SelectionNumber(MaximumCards) + " " + SelectionDescription;
    internal string SelectionDescription => Describe(false, MaximumCards > 1 || AnyNumber);
    internal static string DescriptionOf(string subject) => KindOf(subject) is var kind && kind == SubjectKind.Generic
        ? GenericDescription(subject, true, false) : DescribeSubject(kind, true);
    private string Describe(bool article, bool plural = false) =>
        _kind == SubjectKind.Named ? (plural ? "cards named " : "card named ") + string.Join(" or ", NamedCards)
        : _kind == SubjectKind.Generic ? GenericDescription(Subject, article, plural) : DescribeSubject(_kind, article, plural);
    private static string GenericDescription(string subject, bool article, bool plural) =>
        plural ? subject + " cards" : !article ? subject + " card" : ("aeiouAEIOU".Contains(subject[0]) ? "an " : "a ") + subject + " card";

    [System.Text.RegularExpressions.GeneratedRegex(@"\AChoose (?:up to (?:one|two|three)|any number of) .+ from your (?:library|library and/or graveyard)(?: to put onto the battlefield(?: tapped)?)?(?: to put on top of your library)? for this (?:triggered ability|spell|activated ability)\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex GenericSelectionPrompt();
    internal static bool HasSelectionPrompt(string prompt)
    {
        if (prompt is EntryLibrarySearchRequest.SplitSelectionPrompt or EntryLibrarySearchRequest.PlacementPrompt
            or EntryLibrarySearchRequest.CardSelectionPrompt or EntryLibrarySearchRequest.GraveyardSelectionPrompt
            or EntryLibrarySearchRequest.PrivateTopSelectionPrompt or EntryLibrarySearchRequest.ExiledControllerSelectionPrompt
            or EntryLibrarySearchRequest.TenLandSelectionPrompt or EntryLibrarySearchRequest.SpellGraveyardSelectionPrompt
            or EntryLibrarySearchRequest.CardTopSelectionPrompt or EntryLibrarySearchRequest.CardThirdSelectionPrompt
            or EntryLibrarySearchRequest.ThreeCardExileSelectionPrompt or EntryLibrarySearchRequest.ArtifactExileSelectionPrompt
            or EntryLibrarySearchRequest.ActivatedGraveyardSelectionPrompt or EntryLibrarySearchRequest.TriggeredGraveyardSelectionPrompt
            or EntryLibrarySearchRequest.ArtifactGraveyardSelectionPrompt or EntryLibrarySearchRequest.ArtifactGraveyardOrderPrompt) return true;
        if (GenericSelectionPrompt().IsMatch(prompt)) return true;
        foreach (var kind in Enum.GetValues<SubjectKind>())
        {
            if (kind is SubjectKind.Generic or SubjectKind.Named) continue;
            if (prompt == EntryLibrarySearchRequest.SelectionPrompt(DescribeSubject(kind, false))
                || prompt == EntryLibrarySearchRequest.SelectionPrompt(DescribeSubject(kind, false), true)
                || prompt == EntryLibrarySearchRequest.SelectionPrompt(DescribeSubject(kind, false), true, true)
                || prompt == EntryLibrarySearchRequest.SelectionPrompt(DescribeSubject(kind, false), true, false, true)
                || prompt == EntryLibrarySearchRequest.SelectionPrompt(DescribeSubject(kind, false), true, true, true)
                || prompt == EntryLibrarySearchRequest.SelectionPrompt(DescribeSubject(kind, false), false, false, true)
                || kind == SubjectKind.Enchantment && prompt == EntryLibrarySearchRequest.SelectionPrompt(DescribeSubject(kind, false), toLibraryTop: true)
                || prompt == EntryLibrarySearchRequest.SelectionPrompt(DescribeSubject(kind, false), forSpell: true, toLibraryTop: true)
                || prompt == EntryLibrarySearchRequest.SelectionPrompt(DescribeSubject(kind, false), forActivation: true)
                || prompt == EntryLibrarySearchRequest.SelectionPrompt(DescribeSubject(kind, false), true, true, forActivation: true)) return true;
            if (kind == SubjectKind.PairedLandTypes
                && prompt == EntryLibrarySearchRequest.SelectionPrompt(DescribeSubject(kind, false), battlefield: true, forActivation: true)) return true;
            if (kind is SubjectKind.BasicLand or SubjectKind.Forest or SubjectKind.BasicLandOrGate
                && (prompt == EntryLibrarySearchRequest.SelectionPrompt(DescribeSubject(kind, false, true), true, false, true, 2)
                    || prompt == EntryLibrarySearchRequest.SelectionPrompt(DescribeSubject(kind, false, true), true, true, true, 2))) return true;
            if (kind == SubjectKind.BasicLand
                && (prompt == EntryLibrarySearchRequest.SelectionPrompt(DescribeSubject(kind, false, true), maximumCards: 2, forActivation: true)
                    || prompt == EntryLibrarySearchRequest.SelectionPrompt(DescribeSubject(kind, false, true), true, true, maximumCards: 2, forActivation: true))) return true;
        }
        return false;
    }
    private static SubjectKind KindOf(string subject) => subject switch
    {
        "card" => SubjectKind.Card,
        "artifact" => SubjectKind.Artifact,
        "enchantment" => SubjectKind.Enchantment,
        "creature" => SubjectKind.Creature,
        "artifact or enchantment" => SubjectKind.ArtifactOrEnchantment,
        "instant or sorcery" => SubjectKind.InstantOrSorcery,
        "sorcery" => SubjectKind.Sorcery,
        "basic land" => SubjectKind.BasicLand,
        "Forest" => SubjectKind.Forest,
        "Plains" => SubjectKind.Plains,
        "Plains, Island, Swamp, or Mountain" => SubjectKind.NonForestLandType,
        "land" => SubjectKind.Land,
        "basic land or Gate" => SubjectKind.BasicLandOrGate,
        "Aura" => SubjectKind.Aura,
        "creature with mana value 6 or greater" => SubjectKind.LargeCreature,
        "Myr" => SubjectKind.Myr,
        "artifact with mana value 4 or 5" => SubjectKind.MidValueArtifact,
        "creature with power 2 or less" => SubjectKind.SmallCreature,
        "creature with toughness 2 or less" => SubjectKind.SmallToughnessCreature,
        "artifact with mana value 1 or less" => SubjectKind.SmallArtifact,
        "artifact with mana value 2" => SubjectKind.TwoArtifact,
        "artifact with mana value 3" => SubjectKind.ThreeArtifact,
        "artifact with mana value 6 or greater" => SubjectKind.LargeArtifact,
        _ when PanoramaLandRecipe.IsSearchSubject(subject) => SubjectKind.PanoramaBasicLand,
        _ when MirageFetchLandRecipe.IsSearchSubject(subject) || LifePaymentFetchLandRecipe.IsSearchSubject(subject)
            => SubjectKind.PairedLandTypes,
        _ when TopCardsPickEffect.KindMatcher(subject) is not null => SubjectKind.Generic,
        _ => throw new ArgumentOutOfRangeException(nameof(subject)),
    };
    private static string DescribeSubject(SubjectKind kind, bool article, bool plural = false)
    {
        var description = kind switch
        {
            SubjectKind.Card => "card",
            SubjectKind.Artifact => "artifact card",
            SubjectKind.Enchantment => "enchantment card",
            SubjectKind.Creature => "creature card",
            SubjectKind.ArtifactOrEnchantment => "artifact or enchantment card",
            SubjectKind.InstantOrSorcery => "instant or sorcery card",
            SubjectKind.Sorcery => "sorcery card",
            SubjectKind.BasicLand => "basic land card",
            SubjectKind.PanoramaBasicLand => "eligible basic land card",
            SubjectKind.PairedLandTypes => "eligible land card",
            SubjectKind.Forest => "Forest card",
            SubjectKind.Plains => "Plains card",
            SubjectKind.NonForestLandType => "Plains, Island, Swamp, or Mountain card",
            SubjectKind.Land => "land card",
            SubjectKind.BasicLandOrGate => "basic land card or Gate card",
            SubjectKind.Aura => "Aura card",
            SubjectKind.LargeCreature => "creature card with mana value 6 or greater",
            SubjectKind.Myr => "Myr card",
            SubjectKind.MidValueArtifact => "artifact card with mana value 4 or 5",
            SubjectKind.SmallCreature => "creature card with power 2 or less",
            SubjectKind.SmallToughnessCreature => "creature card with toughness 2 or less",
            SubjectKind.SmallArtifact => "artifact card with mana value 1 or less",
            SubjectKind.TwoArtifact => "artifact card with mana value 2",
            SubjectKind.ThreeArtifact => "artifact card with mana value 3",
            SubjectKind.LargeArtifact => "artifact card with mana value 6 or greater",
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        if (plural) return description.Replace(" card", " cards", StringComparison.Ordinal);
        return !article ? description : (kind is SubjectKind.ArtifactOrEnchantment or SubjectKind.InstantOrSorcery or SubjectKind.Artifact or SubjectKind.Enchantment or SubjectKind.Aura or SubjectKind.MidValueArtifact or SubjectKind.SmallArtifact or SubjectKind.TwoArtifact or SubjectKind.ThreeArtifact or SubjectKind.LargeArtifact ? "an " : "a ") + description;
    }
    internal bool Accepts(CardDefinition definition, LibraryCreatureStatsContext? statsContext) => _kind switch
    {
        SubjectKind.Card => true,
        SubjectKind.Artifact => definition.HasType(MagicCardTypes.Artifact),
        SubjectKind.Enchantment => definition.HasType(MagicCardTypes.Enchantment),
        SubjectKind.Creature => definition.HasType(MagicCardTypes.Creature),
        SubjectKind.ArtifactOrEnchantment => definition.HasType(MagicCardTypes.Artifact) || definition.HasType(MagicCardTypes.Enchantment),
        SubjectKind.InstantOrSorcery => definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery),
        SubjectKind.Sorcery => definition.HasType(MagicCardTypes.Sorcery),
        SubjectKind.BasicLand => definition.HasType("Basic") && definition.HasType(MagicCardTypes.Land),
        SubjectKind.PanoramaBasicLand => PanoramaLandRecipe.AcceptsBasic(Subject, definition),
        SubjectKind.PairedLandTypes => MirageFetchLandRecipe.IsSearchSubject(Subject)
            ? MirageFetchLandRecipe.AcceptsLand(Subject, definition)
            : LifePaymentFetchLandRecipe.AcceptsLand(Subject, definition),
        SubjectKind.Land => definition.HasType(MagicCardTypes.Land),
        // Gate is a land subtype, including characteristic-defining types in the library.
        SubjectKind.BasicLandOrGate => definition.HasType("Basic") && definition.HasType(MagicCardTypes.Land)
            || MagicRules.HasLandSubtype(definition, "Gate"),
        SubjectKind.Forest => definition.HasType(MagicCardTypes.Land) && MagicRules.HasPrintedBasicLandType(definition, "Forest"),
        SubjectKind.Plains => definition.HasType(MagicCardTypes.Land) && MagicRules.HasPrintedBasicLandType(definition, "Plains"),
        SubjectKind.NonForestLandType => definition.HasType(MagicCardTypes.Land)
            && new[] { "Plains", "Island", "Swamp", "Mountain" }.Any(type => MagicRules.HasPrintedBasicLandType(definition, type)),
        SubjectKind.Aura => definition.HasType(MagicCardTypes.Enchantment) && definition.HasType("Aura"),
        SubjectKind.LargeCreature => definition.HasType(MagicCardTypes.Creature) && MagicPermanentManaValue.OfDefinition(definition) >= 6,
        SubjectKind.Myr => CountSubtypePermanents.HasSubtype(definition, "Myr"),
        SubjectKind.MidValueArtifact => definition.HasType(MagicCardTypes.Artifact) && MagicPermanentManaValue.OfDefinition(definition) is 4 or 5,
        SubjectKind.SmallCreature => definition.HasType(MagicCardTypes.Creature)
            && MagicLibraryPower.TryReadKnown(definition, statsContext, out var power) && power <= 2,
        SubjectKind.SmallToughnessCreature => definition.HasType(MagicCardTypes.Creature)
            && MagicLibraryToughness.TryReadKnown(definition, statsContext, out var toughness) && toughness <= 2,
        SubjectKind.SmallArtifact => definition.HasType(MagicCardTypes.Artifact) && MagicPermanentManaValue.OfDefinition(definition) <= 1,
        SubjectKind.TwoArtifact => definition.HasType(MagicCardTypes.Artifact) && MagicPermanentManaValue.OfDefinition(definition) == 2,
        SubjectKind.ThreeArtifact => definition.HasType(MagicCardTypes.Artifact) && MagicPermanentManaValue.OfDefinition(definition) == 3,
        SubjectKind.LargeArtifact => definition.HasType(MagicCardTypes.Artifact) && MagicPermanentManaValue.OfDefinition(definition) >= 6,
        SubjectKind.Named => NamedCards.Any(name => string.Equals(definition.Name, name, StringComparison.OrdinalIgnoreCase)),
        SubjectKind.Generic => _matches!(definition),
        _ => false,
    };
    public override void Resolve(EffectContext context)
    {
        var recipient = context.Controller;
        if (ExileTargetController)
        {
            // Capture last-known control before the zone change; neither ownership nor the caster chooses.
            if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
            recipient = target.Controller;
            new ExileEffect().Resolve(context);
        }
        var question = OptionalSearch ? new DecisionRequest(context.Runtime.NewDecisionId(), recipient, DecisionKind.ChooseOne,
            EntryLibrarySearchRequest.OptionalPrompt(this), EntryLibrarySearchRequest.OptionalOptions,
            abilityId: EntryLibrarySearchRequest.Key(context.Resolution.Id, false, ExileTargetController ? recipient : null))
            : EntryLibrarySearchRequest.SelectionQuestion(context.State, recipient, this, context.Resolution.Id, context.Runtime);
        context.Resolution.SuspendForDecision(question.Id);
        context.Runtime.CreateDecision(question);
    }
}

internal abstract class ThreeCardLibraryExileEffect() : EntryLibrarySearchEffect("card", optionalSearch: false, forSpell: true, revealSelected: false)
{
    public sealed override int MaximumCards => 3;
    internal sealed override int MinimumCards(int availableCards) => Math.Min(MaximumCards, availableCards);

    internal static void ExileAndShuffle(EffectContext context, IReadOnlyList<CardInstanceId> cards)
    {
        if (cards.Count > 0) context.Runtime.ExileCardsTogether(cards);
        context.Runtime.Shuffle(ZoneId.Of(ZoneKind.Library, context.Controller));
    }
}

internal static partial class EntryLibrarySearchRequest
{
    // The search instruction leads its program; any instructions after it run once the search
    // completes (Manipulate Fate's draw, Cool but Rude's random discard).
    // An intervening-if gate may stand before the search (Land Tax's upkeep condition).
    internal static EntryLibrarySearchEffect? Instruction(ICardAbility? ability) =>
        ability is null ? null : NestedProgram.Find<EntryLibrarySearchEffect>(ability.Effects);
    /// <summary>The search of a resolving entry, also inside the program an X spell or {X} activation runs.</summary>
    internal static EntryLibrarySearchEffect? Instruction(AbilityResolution resolution) =>
        NestedProgram.Find<EntryLibrarySearchEffect>(AnnouncedXProgram.Of(resolution));

    internal const string Prefix = "magic.entry-library-search:";
    internal const string PrivateTopSelectionPrompt = "Choose one card from your library to put on top of it after shuffling. Then you lose 2 life.";
    internal const string CardSelectionPrompt = "Choose one card from your library for this spell.";
    internal const string GraveyardSelectionPrompt = "Choose one card from your library to put into your graveyard, then shuffle.";
    internal const string SpellGraveyardSelectionPrompt = "Choose one card from your library to put into your graveyard for this spell.";
    internal const string ActivatedGraveyardSelectionPrompt = "Choose one card from your library to put into your graveyard for this activated ability.";
    internal const string TriggeredGraveyardSelectionPrompt = "Choose one card from your library to put into your graveyard for this triggered ability.";
    internal const string CardTopSelectionPrompt = "Choose one card from your library to put on top of your library for this spell.";
    internal const string CardThirdSelectionPrompt = "Choose one card from your library to put third from the top for this spell.";
    internal const string ThreeCardExileSelectionPrompt = "Choose three cards from your library to exile for this spell (or all cards if fewer remain).";
    internal const string ArtifactExileSelectionPrompt = "Choose any number of artifact cards from your library to exile for this activated ability.";
    internal const string TenLandSelectionPrompt = "Choose up to ten land cards from your library to put onto the battlefield tapped for this spell.";
    internal const string ExiledControllerOptionalPrompt = "Search your library for a basic land card to put onto the battlefield tapped for the exiled creature?";
    internal const string ExiledControllerSelectionPrompt = "Choose up to one basic land card from your library to put onto the battlefield tapped for the exiled creature.";
    internal static IReadOnlyList<DecisionOption> OptionalOptions { get; } = Array.AsReadOnly(new[] {
        new DecisionOption("yes", "Search your library."), new DecisionOption("no", "Do not search.") });
    internal static string Key(AbilityInstanceId id, bool selecting, PlayerId? recipient = null) => Prefix + (selecting ? "select:" : "may:") + id.Value
        + (recipient is { } player ? ":recipient:" + player.Value : string.Empty);
    private static string Arrival(bool battlefield, bool tapped) => battlefield
        ? " to put onto the battlefield" + (tapped ? " tapped" : string.Empty) : string.Empty;
    internal static string OptionalPrompt(EntryLibrarySearchEffect effect) => effect.ExileTargetController ? ExiledControllerOptionalPrompt
        : "Search your " + (effect.IncludeGraveyard ? "library and/or graveyard" : "library") + " for " + effect.Description
        + Arrival(effect.ToBattlefield, effect.TapOnArrival) + " for this triggered ability?";
    internal static string SelectionPrompt(EntryLibrarySearchEffect effect) => effect is GraveyardLibrarySearchEffect
        ? effect.SourceKind switch
        {
            StackItemKind.Spell => SpellGraveyardSelectionPrompt,
            StackItemKind.ActivatedAbility => ActivatedGraveyardSelectionPrompt,
            _ => TriggeredGraveyardSelectionPrompt,
        }
        : effect.ExileTargetController ? ExiledControllerSelectionPrompt
        : effect is PrivateTopTutorSearchEffect ? PrivateTopSelectionPrompt
        : effect.ToGraveyard ? (effect.Subject == "card" && effect.ForSpell && !effect.OptionalSearch ? GraveyardSelectionPrompt
            : "Choose " + effect.Description + " from your library to put into your graveyard.")
        : effect is LongTermPlansSearchEffect ? CardThirdSelectionPrompt
        : effect is ThreeCardLibraryExileEffect ? ThreeCardExileSelectionPrompt
        : effect is MyrIncubatorSearchEffect ? ArtifactExileSelectionPrompt
        : effect is DisciplesOfGixSearchEffect ? ArtifactGraveyardSelectionPrompt
        : effect.RequiresFind ? (effect.ToLibraryTop ? CardTopSelectionPrompt : CardSelectionPrompt) : effect.SplitToHand ? SplitSelectionPrompt
        : effect.MaximumCards == 10 ? TenLandSelectionPrompt
        : SelectionPrompt(effect.SelectionDescription, effect.ToBattlefield, effect.TapOnArrival, effect.ForSpell, effect.MaximumCards, effect.ForActivation, effect.ToLibraryTop,
            effect.IncludeGraveyard, effect.AnyNumber);
    internal static string SelectionNumber(int maximumCards) => maximumCards switch { 1 => "one", 2 => "two", 3 => "three", 10 => "ten", _ => throw new ArgumentOutOfRangeException(nameof(maximumCards)) };
    internal static string SelectionPrompt(string description, bool battlefield = false, bool tapped = false, bool forSpell = false, int maximumCards = 1, bool forActivation = false, bool toLibraryTop = false,
        bool includeGraveyard = false, bool anyNumber = false) =>
        "Choose " + (anyNumber ? "any number of " : "up to " + SelectionNumber(maximumCards) + " ") + description
        + " from your " + (includeGraveyard ? "library and/or graveyard" : "library") + Arrival(battlefield, tapped)
        + (toLibraryTop ? " to put on top of your library" : string.Empty)
        + (forSpell ? " for this spell." : forActivation ? " for this activated ability." : " for this triggered ability.");
    internal static bool SupportsSource(CardDefinition definition, ICardAbility ability) =>
        SupportsReadSource(definition, ability) || (Instruction(ability) is not null
            || ability.Effects is [AnnouncedXActivationEffect or AnnouncedXProgramEffect or CountedProgramEffect]) && PrintedProgram.IsOf(definition, ability);

    private static bool SupportsReadSource(CardDefinition definition, ICardAbility ability) => ability.Effects is [FabledPassageSearchEffect]
        ? FabledPassageRecipe.Supports(definition, ability) : ability is TriggeredAbility trigger
        ? EntryLibrarySearchRecipe.Supports(definition, trigger)
            // A generic "Whenever ... search your library" body: the same exact sentence the admission gate re-reads.
            || LibrarySearchClause.SupportsTrigger(definition, trigger)
        : LandSearchSpellRecipe.Supports(definition, ability)
            || LandSearchActivationRecipe.Supports(definition, ability) || HandTutorSpellRecipe.Supports(definition, ability)
            || TopTutorSpellRecipe.Supports(definition, ability) || LifeLossTopTutorRecipe.Supports(definition, ability)
            || LongTermPlansRecipe.Supports(definition, ability) || ForesightRecipe.Supports(definition, ability)
            || ManipulateFateRecipe.Supports(definition, ability) || MyrIncubatorRecipe.Supports(definition, ability) || OriqLoremageRecipe.Supports(definition, ability)
            || EntombRecipe.Supports(definition, ability) || PathToExileRecipe.Supports(definition, ability)
            || PanoramaLandRecipe.Supports(definition, ability) || BlightedWoodlandRecipe.Supports(definition, ability)
            || KhalniHeartExpeditionRecipe.SupportsSearch(definition, ability)
            || GenericBasicFetchLandRecipe.Supports(definition, ability) || EscapeTunnelRecipe.SupportsSearch(definition, ability)
            || MirageFetchLandRecipe.Supports(definition, ability) || LifePaymentFetchLandRecipe.Supports(definition, ability)
            || LanderTokenRecipe.Supports(definition, ability) || LibrarySearchDestinationRecipe.SupportsEntomb(definition, ability)
            || PrivateTopTutorRecipe.Supports(definition, ability) || LibrarySearchClause.SupportsSpell(definition, ability)
            || LibrarySearchClause.SupportsActivation(definition, ability) || NamedLibrarySearch.Supports(definition, ability);
    private static bool SupportsCapturedSource(MatchState state, StackEntry entry)
    {
        var ability = entry.Resolution.Ability;
        if (state.Cards.TryGet(entry.SourceCard) is { } source
            && SupportsSource(state.Cards.GetDefinition(source.Id), ability))
            return true;
        // Removal of a departed owner's card does not remove a survivor's already controlled trigger.
        if (OmenEnchantmentRecipe.SearchEntrySource(ability) is { } omenId)
            return state.Players.Any(player => player.HasLost) && state.Cards.TryGetDefinition(omenId, out var omen)
                && OmenEnchantmentRecipe.SupportsSearchEntry(omen, ability);
        // The sacrificed Lander can cease to exist before its own ability resolves (CR 113.7a).
        return LanderTokenRecipe.SourceDefinitionId(ability) is { } tokenId
            && state.Cards.TryGetDefinition(tokenId, out var token) && LanderTokenRecipe.Supports(token, ability)
            || PrintedProgram.DefinitionOf(state, ability) is { } printed && PrintedProgram.IsOf(printed, ability);
    }
    internal static bool IsQuestion(DecisionRequest question) => question.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;
    internal static bool IsSelecting(DecisionRequest question) => question.AbilityId?.StartsWith(Prefix + "select:", StringComparison.Ordinal) == true;
    internal static StackEntry? EntryFor(MatchState state, DecisionRequest question)
    {
        var entry = state.Stack.LastOrDefault();
        return entry is { Countered: false }
            && state.TryGetPlayer(question.Player, out var player) && !player.HasLost
            && entry.Resolution.SuspendedDecision == question.Id
            && Instruction(entry.Resolution) is { } effect
            && (entry.Controller == question.Player || effect.ExileTargetController)
            // A spell may be read with a trigger's sentence, so the search itself does not say what kind of object it is on.
            && (entry.Kind is StackItemKind.Spell or StackItemKind.ActivatedAbility or StackItemKind.TriggeredAbility)
            && (IsGraveyardOrdering(question) ? effect is DisciplesOfGixSearchEffect && SelectedForGraveyardOrder(question.AbilityId, entry.Resolution.Id) is not null
                : IsPlacing(question) ? effect.SplitToHand && SelectedForPlacement(question.AbilityId, entry.Resolution.Id) is not null
                : question.AbilityId == Key(entry.Resolution.Id, IsSelecting(question), effect.ExileTargetController ? question.Player : null)) ? entry : null;
    }
    internal static DecisionOption[] Options(MatchState state, PlayerId player, EntryLibrarySearchEffect effect)
    {
        var statsContext = effect.ReadLibraryStatsContext(state, player);
        var library = ZoneId.Of(ZoneKind.Library, player);
        var graveyard = ZoneId.Of(ZoneKind.Graveyard, player);
        return (effect.IncludeGraveyard ? state.Zone(library).Order.Concat(state.Zone(graveyard).Order) : state.Zone(library).Order).Select(id =>
        {
            var definition = state.Cards.GetDefinition(id);
            // Once committed, searching permits inspection of the whole zone, not just eligible cards.
            return new DecisionOption("card:" + id.Value, definition.Name, id, Enabled: effect.Accepts(definition, statsContext));
        }).ToArray();
    }
    internal static bool MayInspect(MatchState state, DecisionRequest question, CardInstanceId card) =>
        (IsSelecting(question) || IsPlacing(question) || IsGraveyardOrdering(question) && question.Options.Any(option => option.Card == card))
        && EntryFor(state, question) is not null;
    internal static DecisionValidation Validate(MatchState state, DecisionRequest question, DecisionAnswer answer,
        bool departedSource = false)
    {
        var shape = DecisionValidator.Validate(question, answer); if (!shape.Success) return shape;
        var entry = EntryFor(state, question);
        if (entry is null || Instruction(entry.Resolution) is not { } effect
            || !(SupportsCapturedSource(state, entry) || departedSource))
            return DecisionValidation.Fail("The library search is not bound to its resolving source program.");
        if (IsGraveyardOrdering(question) && effect is DisciplesOfGixSearchEffect artifacts)
            return ValidateGraveyardOrder(state, entry, question, artifacts);
        if (question.RequiresOrdering
            || question.MoveToZone != QuestionDestination(effect, question.Player, IsSelecting(question), IsPlacing(question))
            || question.TapOnArrival != ((IsPlacing(question) || IsSelecting(question) && !effect.SplitToHand) && effect.TapOnArrival))
            return DecisionValidation.Fail("The library search is not bound to its resolving source program.");
        if (IsPlacing(question))
            return question.Kind == DecisionKind.ChooseCard && question.Prompt == PlacementPrompt
                && question.MinSelections == 1 && question.MaxSelections == 1
                && PlacementOptions(state, question.Player, effect, SelectedForPlacement(question.AbilityId, entry.Resolution.Id)) is { } revealed
                && question.Options.SequenceEqual(revealed)
                ? DecisionValidation.Ok : DecisionValidation.Fail("The revealed library cards are no longer available.");
        if (!IsSelecting(question))
            return effect.OptionalSearch && question.Kind == DecisionKind.ChooseOne && question.Prompt == OptionalPrompt(effect)
                && question.MinSelections == 1 && question.MaxSelections == 1 && question.Options.SequenceEqual(OptionalOptions)
                ? DecisionValidation.Ok : DecisionValidation.Fail("The optional library search is no longer available.");
        var options = Options(state, question.Player, effect);
        var shapeOk = (effect is not PrivateTopTutorSearchEffect || options.Length > 0)
            && question.Kind == DecisionKind.ChooseCard && question.Prompt == SelectionPrompt(effect)
            && question.MinSelections == effect.MinimumCards(options.Count(option => option.Enabled))
            && question.MaxSelections == Math.Min(effect.MaximumCards, options.Count(option => option.Enabled))
            && question.Options.SequenceEqual(options);
        if (!shapeOk)
            return DecisionValidation.Fail("The library or its search options are no longer available.");
        // "cards that share a land type": the chosen basic lands must share at least one basic land type.
        if (effect.ShareLandType)
        {
            var selected = answer.SelectedOptionIds
                .Select(id => question.Options.Single(option => option.Id == id).Card!.Value).ToArray();
            if (selected.Length > 1 && !MagicBasicLands.All.Any(type =>
                    selected.All(card => MagicRules.HasPrintedBasicLandType(state.Cards.GetDefinition(card), type))))
                return DecisionValidation.Fail("The chosen basic land cards must share a land type.");
        }
        return DecisionValidation.Ok;
    }
    internal static void BeginSelection(MatchState state, StackEntry entry, IEffectRuntime runtime, PlayerId? recipient = null)
    {
        var effect = Instruction(entry.Resolution)!;
        var question = SelectionQuestion(state, recipient ?? entry.Controller, effect, entry.Resolution.Id, runtime);
        entry.Resolution.SuspendForDecision(question.Id); runtime.CreateDecision(question);
    }
    internal static DecisionRequest SelectionQuestion(MatchState state, PlayerId player, EntryLibrarySearchEffect effect,
        AbilityInstanceId resolution, IEffectRuntime runtime) =>
        SelectionQuestion(state, player, effect, resolution, runtime.NewDecisionId());

    private static DecisionRequest SelectionQuestion(MatchState state, PlayerId player, EntryLibrarySearchEffect effect,
        AbilityInstanceId resolution, DecisionId id)
    {
        var options = Options(state, player, effect);
        var enabled = options.Count(option => option.Enabled);
        return new DecisionRequest(id, player, DecisionKind.ChooseCard,
            SelectionPrompt(effect), options, effect.MinimumCards(enabled), Math.Min(effect.MaximumCards, enabled), Key(resolution, true, effect.ExileTargetController ? player : null))
        { MoveToZone = QuestionDestination(effect, player, selecting: true, placing: false), TapOnArrival = effect.TapOnArrival && !effect.SplitToHand };
    }

    internal static ZoneId? QuestionDestination(EntryLibrarySearchEffect effect, PlayerId player, bool selecting, bool placing) => placing
        ? ZoneId.Battlefield : !selecting ? null : effect is GraveyardLibrarySearchEffect or DisciplesOfGixSearchEffect || effect.ToGraveyard ? ZoneId.Of(ZoneKind.Graveyard, player)
        : effect.ExilesSelection ? ZoneId.Of(ZoneKind.Exile, player)
        : effect.ToLibraryTop || effect.AtomicLibraryPlacementIndex is not null ? ZoneId.Of(ZoneKind.Library, player)
        : effect.ToBattlefield && !effect.SplitToHand ? ZoneId.Battlefield : null;

    internal static ZoneId? Destination(EntryLibrarySearchEffect effect, PlayerId player, bool selecting, bool placing = false) =>
        QuestionDestination(effect, player, selecting, placing);

    internal static void RefreshPowerSelectionAfterDeparture(MatchState state) =>
        RefreshStatSelectionAfterDeparture(state, static (_, _) => false);

    internal static void RefreshStatSelectionAfterDeparture(MatchState state, Func<MatchState, DecisionRequest, bool> hasDepartedGuardSource)
    {
        // A departure can remove creatures or land-type effects. Recompute the offered subset
        // without reissuing or advancing the question.
        if (state.Stack.LastOrDefault()?.Resolution.SuspendedDecision is not { } id
            || state.FindPendingDecision(id) is not { } question || !IsSelecting(question)
            || EntryFor(state, question) is not { Resolution: var resolving } entry
            || AnnouncedXProgram.Of(resolving) is not [EntryLibrarySearchEffect { UsesLiveLibraryStats: true } effect]
            || !(hasDepartedGuardSource(state, question) || SupportsCapturedSource(state, entry))) return;
        var updated = SelectionQuestion(state, question.Player, effect, entry.Resolution.Id, id);
        if (!question.Options.SequenceEqual(updated.Options))
            state.ReplacePendingDecisions(state.PendingDecisions.Select(item => item.Id == id ? updated : item).ToArray());
    }
    internal static bool FinishSearch(MatchState state, DecisionRequest question, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var entry = EntryFor(state, question)!;
        var effect = Instruction(entry.Resolution)!;
        if (effect.SplitToHand && !FinishSplitSearch(state, question, answer, runtime)) return false;
        CardInstanceId? foundForUntap = null;
        if (!effect.SplitToHand)
        {
            var selectedCards = answer.SelectedOptionIds.Select(selected => question.Options.Single(option => option.Id == selected).Card!.Value).ToArray();
            if (effect is DisciplesOfGixSearchEffect artifacts)
                return FinishArtifactGraveyardSearch(state, entry, question, selectedCards, artifacts, runtime);
            if (effect is MyrIncubatorSearchEffect)
            {
                MyrIncubatorSearchEffect.Finish(new EffectContext(state, entry.Controller, entry.Resolution, runtime), selectedCards);
                return true;
            }
            if (effect is ThreeCardLibraryExileEffect)
            {
                var context = new EffectContext(state, entry.Controller, entry.Resolution, runtime);
                ThreeCardLibraryExileEffect.ExileAndShuffle(context, selectedCards);
                if (effect is ForesightSearchEffect) ForesightSearchEffect.ScheduleDraw(context);
                return true;
            }
            if (effect is PrivateTopTutorSearchEffect)
            {
                PrivateTopTutorSearchEffect.Finish(runtime, question.Player, selectedCards.Single());
                return true;
            }
            // Reveal the entire chosen group before placement or shuffle, without granting ongoing visibility.
            if (!effect.ToBattlefield && effect.RevealSelected) foreach (var id in selectedCards)
            {
                var definition = state.Cards.GetDefinition(id);
                var stats = MagicRules.CharacteristicBase(state, state.Cards.Get(id), definition)
                    ?? (definition.Stats.Power, definition.Stats.Toughness);
                runtime.Log($"{question.Player} reveals {definition.Name} [{id}; {CardManaCost.FromDefinition(definition)}; "
                    + $"{string.Join(" ", definition.Types)}; {stats.Power}/{stats.Toughness}; {definition.OracleText}].");
            }
            if (effect.AtomicLibraryPlacementIndex is { } index)
            {
                // CR701.24b: keep the selected card out of the random sequence and publish only
                // the final library order for instructions that combine shuffling and placement.
                if (selectedCards is [var foundAtIndex]) runtime.ShuffleLibraryPuttingAtIndex(question.Player, foundAtIndex, index);
                else runtime.Shuffle(ZoneId.Of(ZoneKind.Library, question.Player));
                if (effect is LifeLossTopTutorSearchEffect)
                    runtime.LoseLife(question.Player, LifeLossTopTutorSearchEffect.LifeLoss);
                return true;
            }
            if (effect.ToLibraryTop)
            {
                // CR701.24b: found cards stay in the library but are excluded from this shuffle.
                runtime.ShuffleLibraryExcept(question.Player, selectedCards);
                foreach (var id in selectedCards) runtime.MoveCardToLibraryTop(id, question.Player);
                return true;
            }
            var libraryZone = ZoneId.Of(ZoneKind.Library, question.Player);
            var searchedLibrary = selectedCards.Length == 0
                || selectedCards.Any(id => state.Cards.TryGet(id)?.Zone == libraryZone);
            if (effect.ToBattlefield && selectedCards.Length > 1)
                runtime.MoveCardsToBattlefieldTogether(selectedCards);
            else
                foreach (var id in selectedCards) runtime.MoveCard(id,
                    QuestionDestination(effect, question.Player, selecting: true, placing: false) ?? ZoneId.Of(ZoneKind.Hand, question.Player));
            if (effect is FabledPassageSearchEffect && selectedCards is [var found]) foundForUntap = found;
            if (effect.IncludeGraveyard && !searchedLibrary) return true;
        }
        // A qualified hidden search may fail to find; performing the search still shuffles (CR701.23b).
        runtime.Shuffle(ZoneId.Of(ZoneKind.Library, question.Player));
        if (foundForUntap is { } land) FabledPassageSearchEffect.UntapFoundLand(state, question.Player, land, runtime);
        return true;
    }

    internal static bool EntersTapped(MatchState state, CardInstanceId id, ZoneId from, ZoneId to) =>
        to == ZoneId.Battlefield && state.Stack.LastOrDefault() is { Countered: false } entry
        // A counted program (Far Wanderings' threshold) runs the search it picked on resolution: that search is the one here.
        && (entry.Resolution.Ability.Effects is [EntryLibrarySearchEffect registered] ? registered
            : entry.Resolution.Ability.Effects is [CountedProgramEffect] ? Instruction(entry.Resolution) : null) is { ToBattlefield: true, TapOnArrival: true } effect
        && (effect.ExileTargetController ? from.Kind == ZoneKind.Library : from == ZoneId.Of(ZoneKind.Library, entry.Controller))
        && entry.Kind == effect.SourceKind
        && entry.Resolution.SuspendedDecision is { } decision
        // Only the atomic accepted-answer move: the question has been consumed, but its resolver is still on the stack.
        && !state.PendingDecisions.Any(question => question.Id == decision)
        && SupportsCapturedSource(state, entry)
        && effect.Accepts(state.Cards.GetDefinition(id), from.Owner is { } owner ? effect.ReadLibraryStatsContext(state, owner) : null);
}
