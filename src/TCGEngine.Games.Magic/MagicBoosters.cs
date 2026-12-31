// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Runtime.CompilerServices;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The pack shapes this module can open. Code, not data: a new shape is a reviewed change here.</summary>
public enum BoosterCollation
{
    /// <summary>
    /// The draft booster of the core sets Magic 2010 to Core Set 2021: one rare or mythic rare, three uncommons,
    /// ten commons and one basic land (Wizards, "Project Booster Fun", Making Magic, 2019-07-20, lists exactly
    /// these contents for a draft booster; the token/ad card is not a Magic card and is left out).
    /// </summary>
    CoreSetDraftBooster,

    /// <summary>
    /// The Commander Legends draft booster (20 cards): thirteen commons (The Prismatic Piper replaces one in about
    /// one pack of six), three uncommons, one rare or mythic rare that is not a legend, two legends (never two mythic
    /// rares) and one foil card of any rarity. Wizards: "20 Magic cards + one ad/token, with two legends, at least
    /// one rare, and one foil" (WPN, 2020-11-11); the slot list is Gavin Verhey's (Wizards) published breakdown.
    /// </summary>
    CommanderLegendsDraftBooster,

    /// <summary>
    /// The Commander Legends: Battle for Baldur's Gate draft booster (20 cards): one legendary creature or
    /// planeswalker (rare or mythic rare in 31%), one legendary Background (rare in 1 of 12), one non-legendary rare
    /// or mythic rare, three uncommons, thirteen commons and one traditional foil of any rarity (Wizards, "Commander
    /// Legends: Battle for Baldur's Gate Product Overview", 2022-05-17).
    /// </summary>
    BattleForBaldursGateDraftBooster,

    /// <summary>
    /// The Commander Masters draft booster (20 cards): eleven commons (The Prismatic Piper replaces one in every
    /// sixth), three non-legendary uncommons, two legendary uncommons, one legendary rare or mythic rare, one
    /// non-legendary rare or mythic rare, one non-legendary uncommon (two thirds) or rare or mythic rare (one third)
    /// and one traditional foil of any rarity (Wizards, "Collecting Commander Masters", 2023-07-11; WPN product page).
    /// </summary>
    CommanderMastersDraftBooster,
}

/// <summary>One card opened from a pack: a unique id for this event, and the pool definition it plays as.</summary>
/// <param name="CardId">Unique within one Limited event; picks, pools and decks name cards by it.</param>
/// <param name="DefinitionId">The card pool definition a deck built from this card is dealt.</param>
public sealed record LimitedCard(string CardId, string DefinitionId, string Name, BoosterRarity Rarity, string SetCode, string CollectorNumber)
{
    /// <summary>The pack's foil slot (Commander Draft boosters); a foil plays exactly like the same card unfoiled.</summary>
    public bool Foil { get; init; }
}

/// <summary>How much of one set's booster printings the module certifies, and whether the set is offered.</summary>
public sealed record LimitedSetCoverage
{
    public required string SetCode { get; init; }
    public required string SetName { get; init; }
    public int Commons { get; init; }
    public int CertifiedCommons { get; init; }
    public int Uncommons { get; init; }
    public int CertifiedUncommons { get; init; }
    public int Rares { get; init; }
    public int CertifiedRares { get; init; }
    public int Mythics { get; init; }
    public int CertifiedMythics { get; init; }
    public int BasicLands { get; init; }
    public int CertifiedBasicLands { get; init; }

    /// <summary>Commander Draft sets: the legendary creatures and planeswalkers of the legend slots (no Background).</summary>
    public int Legends { get; init; }
    public int CertifiedLegends { get; init; }

    /// <summary>Commander Legends: Battle for Baldur's Gate: the legendary Backgrounds of its Background slot.</summary>
    public int Backgrounds { get; init; }
    public int CertifiedBackgrounds { get; init; }

    /// <summary>The cards a pack of this set holds (15 for a core set, 20 for a Commander Draft set).</summary>
    public int PackSize { get; init; } = MagicBoosters.CoreSetPackSize;

    /// <summary>Booster printings the card pool has no definition for (not in the catalogue the server loaded).</summary>
    public int Unresolved { get; init; }

    /// <summary>
    /// The share of a real pack's fifteen cards whose printing the module certifies, in expectation: ten commons,
    /// three uncommons, the rare slot weighted like the rare sheet (each rare twice, each mythic once) and the land.
    /// </summary>
    public double ExpectedPackShare { get; init; }

    public bool Offered { get; init; }

    /// <summary>Why the set is not offered, or null when it is.</summary>
    public string? Reason { get; init; }
}

/// <summary>A set prepared against one card pool: printings resolved to definitions, certified, sorted into sheets.</summary>
public sealed partial class LimitedBoosterSet
{
    internal LimitedBoosterSet(LimitedSet set, BoosterCollation collation, IReadOnlyList<LimitedSheetEntry> commons,
        IReadOnlyList<LimitedSheetEntry> uncommons, IReadOnlyList<LimitedSheetEntry> rareSheet, IReadOnlyList<LimitedSheetEntry> basics,
        IReadOnlyDictionary<string, string> basicLandDefinitions, LimitedSetCoverage coverage)
    {
        Set = set;
        Collation = collation;
        Commons = commons;
        Uncommons = uncommons;
        RareSheet = rareSheet;
        Basics = basics;
        BasicLandDefinitions = basicLandDefinitions;
        Coverage = coverage;
    }

    public LimitedSet Set { get; }
    public BoosterCollation Collation { get; }

    /// <summary>Certified non-basic commons, one entry each.</summary>
    public IReadOnlyList<LimitedSheetEntry> Commons { get; }

    /// <summary>Certified uncommons, one entry each.</summary>
    public IReadOnlyList<LimitedSheetEntry> Uncommons { get; }

    /// <summary>The rare slot's sheet: every certified rare twice and every certified mythic rare once.</summary>
    public IReadOnlyList<LimitedSheetEntry> RareSheet { get; }

    /// <summary>Certified basic land printings, one entry each.</summary>
    public IReadOnlyList<LimitedSheetEntry> Basics { get; }

    /// <summary>The definition a deck builder's added basic land of each type is dealt as (Plains .. Forest).</summary>
    public IReadOnlyDictionary<string, string> BasicLandDefinitions { get; }

    public LimitedSetCoverage Coverage { get; }
    public bool Offered => Coverage.Offered;
}

/// <summary>One printing on a sheet: the printing and the pool definition it resolved to.</summary>
public sealed record LimitedSheetEntry(LimitedPrinting Printing, string DefinitionId);

/// <summary>
/// Booster packs for Limited play: the collation this module implements, drawn from the match seed, and only from
/// cards the module certifies.
/// </summary>
/// <remarks>
/// <para>
/// <b>Collation is not a game rule.</b> The comprehensive rules say what a limited deck may contain (CR 100.2b),
/// never how a pack is assembled. Wizards collates packs from print sheets whose layout is not public; this module
/// implements the published contents of a draft booster (<see cref="BoosterCollation.CoreSetDraftBooster"/>) with
/// uniform draws inside each slot, no duplicate within one slot, and a rare slot drawn from a sheet that holds each
/// rare twice and each mythic rare once. That is an approximation of the real print runs, and
/// <see cref="CollationNotice"/> says so to the player.
/// </para>
/// <para>
/// <b>Only certified cards.</b> A pack is drawn from the printings this module's match admission accepts
/// (<see cref="MagicLimitedCertification"/>); a set is offered only when its packs would still be mostly the real
/// set (<see cref="MinimumPackShare"/>), and <see cref="LimitedSetCoverage"/> carries the numbers.
/// </para>
/// </remarks>
public static partial class MagicBoosters
{
    /// <summary>Cards a <see cref="BoosterCollation.CoreSetDraftBooster"/> pack holds.</summary>
    public const int CoreSetPackSize = 15;

    public const int CoreSetCommons = 10;
    public const int CoreSetUncommons = 3;

    /// <summary>
    /// The least expected share of a real pack the module must certify before a set is offered. Below it a pack
    /// would be a noticeably different set from the one printed on its wrapper.
    /// </summary>
    public const double MinimumPackShare = 0.80;

    /// <summary>The sentence a client shows with every Limited event: what a pack is, and what it is not.</summary>
    public static string CollationNotice
    {
        get
        {
            // A local named "notice": the server-text scanner lists it, so clients can translate the sentence.
            const string notice = "Packs follow the published contents of a draft booster (one rare or mythic rare, three uncommons, ten commons and one basic land), drawn at random from the cards this game supports; this approximates Wizards' print sheets and is not a game rule.";
            return notice;
        }
    }

    private static readonly ConditionalWeakTable<MagicCardPool, PreparedPool> Prepared = new();

    /// <summary>The collation a catalogued set is opened with, or null for a set this module cannot open.</summary>
    public static BoosterCollation? CollationOf(LimitedSet set) => set.Code switch
    {
        "M10" or "M11" or "M12" or "M13" or "M14" or "M15" or "ORI" or "M19" or "M20" or "M21" => BoosterCollation.CoreSetDraftBooster,
        "CMR" => BoosterCollation.CommanderLegendsDraftBooster,
        "CLB" => BoosterCollation.BattleForBaldursGateDraftBooster,
        "CMM" => BoosterCollation.CommanderMastersDraftBooster,
        _ => null,
    };

    /// <summary>Every catalogued set prepared against this pool, offered or not, in catalogue order. Cached per pool.</summary>
    /// <remarks>
    /// One admission run covers every set, so a server pays for certifying the catalogue once, on the first Limited
    /// event, not once per pack.
    /// </remarks>
    public static IReadOnlyList<LimitedBoosterSet> PrepareAll(MagicCardPool pool)
    {
        ArgumentNullException.ThrowIfNull(pool);
        var shared = pool.SharedPool;
        return Prepared.GetValue(shared, PreparedPool.For).Duel.Value;
    }

    /// <summary>The prepared set with this code when it is offered on this pool, else null.</summary>
    public static LimitedBoosterSet? Offered(MagicCardPool pool, string? setCode) =>
        PrepareAll(pool).FirstOrDefault(set => set.Offered && string.Equals(set.Set.Code, setCode?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The printings of these sets resolved to this pool's definitions, and which of them the module's one-card
    /// admission certifies. One admission run per catalogue and pool.
    /// </summary>
    private static CataloguePreparation Certify(MagicCardPool pool, IReadOnlyList<LimitedSet> sets)
    {
        var catalogueSets = sets.Select(set => set.CatalogueSet).ToHashSet(StringComparer.Ordinal);
        // A paper set's catalogue rows can include an Alchemy rebalanced twin (the card catalogue files one under
        // Duskmourn: House of Horror); it is never a booster card, whatever printing names it.
        var byName = pool.Definitions
            .Where(definition => catalogueSets.Contains(definition.SetCode) && !MagicLimitedCatalogue.IsAlchemyName(definition.Name))
            .GroupBy(definition => (definition.SetCode, definition.Name))
            .ToDictionary(group => group.Key, group => group.OrderBy(definition => definition.Id, StringComparer.Ordinal).ToArray());

        var resolved = new Dictionary<(string Set, LimitedPrinting Printing), string>();
        foreach (var set in sets)
            foreach (var printing in set.Printings)
                if (Resolve(byName, set.CatalogueSet, printing) is { } id)
                    resolved[(set.Code, printing)] = id;

        return new CataloguePreparation(sets, resolved, MagicLimitedCertification.Admissible(pool, resolved.Values));
    }

    /// <summary>A catalogue resolved and certified against one pool, before a table narrows it.</summary>
    private sealed record CataloguePreparation(IReadOnlyList<LimitedSet> Sets,
        Dictionary<(string Set, LimitedPrinting Printing), string> Resolved, IReadOnlySet<string> Certified);

    /// <summary>
    /// The definition a booster printing plays as: the catalogue row of that set with the printing's front-face name,
    /// the exact collector number when several rows share the name, and nothing when that stays ambiguous.
    /// </summary>
    private static string? Resolve(Dictionary<(string, string), CardDefinition[]> byName, string catalogueSet, LimitedPrinting printing)
    {
        if (!byName.TryGetValue((catalogueSet, printing.FaceName), out var candidates))
            return null;
        if (candidates.Length == 1)
            return candidates[0].Id;
        var exact = candidates.Where(definition => string.Equals(definition.CollectorNumber.Trim(), printing.CollectorNumber,
            StringComparison.OrdinalIgnoreCase)).ToArray();
        return exact.Length == 1 ? exact[0].Id : null;
    }

    private static LimitedBoosterSet Build(LimitedSet set, Dictionary<(string Set, LimitedPrinting Printing), string> resolved,
        IReadOnlySet<string> certified)
    {
        var collation = CollationOf(set);
        List<LimitedSheetEntry> Certified(Func<LimitedPrinting, bool> predicate) => set.Printings
            .Where(predicate)
            .Where(printing => resolved.TryGetValue((set.Code, printing), out var id) && certified.Contains(id))
            .Select(printing => new LimitedSheetEntry(printing, resolved[(set.Code, printing)]))
            .ToList();
        int Count(Func<LimitedPrinting, bool> predicate) => set.Printings.Count(predicate);

        bool IsCommon(LimitedPrinting p) => p.Rarity == BoosterRarity.Common && !p.IsBasicLand;
        bool IsUncommon(LimitedPrinting p) => p.Rarity == BoosterRarity.Uncommon && !p.IsBasicLand;
        bool IsRare(LimitedPrinting p) => p.Rarity == BoosterRarity.Rare;
        bool IsMythic(LimitedPrinting p) => p.Rarity == BoosterRarity.Mythic;

        var commons = Certified(IsCommon);
        var uncommons = Certified(IsUncommon);
        var rares = Certified(IsRare);
        var mythics = Certified(IsMythic);
        var basics = Certified(p => p.IsBasicLand);
        var rareSheet = rares.SelectMany(entry => new[] { entry, entry }).Concat(mythics).ToList();

        var basicDefinitions = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in MagicBasicLands.All)
            if (basics.FirstOrDefault(entry => entry.Printing.FaceName == name) is { } basic)
                basicDefinitions[name] = basic.DefinitionId;

        double Share(int certifiedCount, int total) => total == 0 ? 0 : (double)certifiedCount / total;
        var (commonTotal, uncommonTotal, rareTotal, mythicTotal, basicTotal) =
            (Count(IsCommon), Count(IsUncommon), Count(IsRare), Count(IsMythic), Count(p => p.IsBasicLand));
        var rareSlot = Share(2 * rares.Count + mythics.Count, 2 * rareTotal + mythicTotal);
        var packShare = (CoreSetCommons * Share(commons.Count, commonTotal) + CoreSetUncommons * Share(uncommons.Count, uncommonTotal)
            + rareSlot + Share(basics.Count, basicTotal)) / CoreSetPackSize;

        var reason = collation is null ? $"{set.Name} has no pack shape in this module."
            : commons.Count < CoreSetCommons ? $"{set.Name} has only {commons.Count} supported commons; a pack needs {CoreSetCommons}."
            : uncommons.Count < CoreSetUncommons ? $"{set.Name} has only {uncommons.Count} supported uncommons; a pack needs {CoreSetUncommons}."
            : rareSheet.Count == 0 ? $"{set.Name} has no supported rare or mythic rare."
            : basicDefinitions.Count < MagicBasicLands.All.Count ? $"{set.Name} lacks a supported printing of one of the five basic lands."
            : packShare < MinimumPackShare ? $"Only {packShare:P0} of a {set.Name} pack is supported; at least {MinimumPackShare:P0} is required."
            : null;

        var coverage = new LimitedSetCoverage
        {
            SetCode = set.Code,
            SetName = set.Name,
            Commons = commonTotal,
            CertifiedCommons = commons.Count,
            Uncommons = uncommonTotal,
            CertifiedUncommons = uncommons.Count,
            Rares = rareTotal,
            CertifiedRares = rares.Count,
            Mythics = mythicTotal,
            CertifiedMythics = mythics.Count,
            BasicLands = basicTotal,
            CertifiedBasicLands = basics.Count,
            Unresolved = set.Printings.Count(printing => !resolved.ContainsKey((set.Code, printing))),
            ExpectedPackShare = Math.Round(packShare, 4),
            Offered = reason is null,
            Reason = reason,
        };
        return new LimitedBoosterSet(set, collation ?? BoosterCollation.CoreSetDraftBooster, commons, uncommons, rareSheet, basics,
            basicDefinitions, coverage);
    }

    /// <summary>The core sets prepared against one pool for the duel table, exactly as before tables existed.</summary>
    private static IReadOnlyList<LimitedBoosterSet> BuildCore(CataloguePreparation preparation, IReadOnlySet<string> certified) =>
        preparation.Sets.Select(set => Build(set, preparation.Resolved, certified)).ToArray();

    /// <summary>
    /// Opens one pack. The same set, the same random stream and the same id prefix give the same pack.
    /// </summary>
    /// <param name="idPrefix">Prefixed to each card's position to make its <see cref="LimitedCard.CardId"/> unique.</param>
    public static IReadOnlyList<LimitedCard> OpenPack(LimitedBoosterSet set, IRandomSource random, string idPrefix)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(random);
        if (!set.Offered)
            throw new InvalidOperationException($"{set.Set.Name} is not offered: {set.Coverage.Reason}");
        if (set.Collation != BoosterCollation.CoreSetDraftBooster)
            return OpenCommanderPack(set, random, idPrefix);

        var entries = new List<LimitedSheetEntry>(CoreSetPackSize)
        {
            set.RareSheet[random.NextInt(set.RareSheet.Count)],
        };
        entries.AddRange(Distinct(set.Uncommons, CoreSetUncommons, random));
        entries.AddRange(Distinct(set.Commons, CoreSetCommons, random));
        entries.Add(set.Basics[random.NextInt(set.Basics.Count)]);

        return entries.Select((entry, index) => new LimitedCard(
            $"{idPrefix}{index + 1:00}", entry.DefinitionId, entry.Printing.FaceName, entry.Printing.Rarity, set.Set.Code,
            entry.Printing.CollectorNumber)).ToArray();
    }

    /// <summary><paramref name="count"/> different entries, by a partial Fisher-Yates shuffle of a copy.</summary>
    private static IEnumerable<LimitedSheetEntry> Distinct(IReadOnlyList<LimitedSheetEntry> sheet, int count, IRandomSource random)
    {
        var copy = sheet.ToArray();
        for (var i = 0; i < count; i++)
        {
            var j = i + random.NextInt(copy.Length - i);
            (copy[i], copy[j]) = (copy[j], copy[i]);
            yield return copy[i];
        }
    }
}
