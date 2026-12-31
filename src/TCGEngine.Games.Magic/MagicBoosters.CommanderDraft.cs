// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>One sheet of a pack: the certified entries a slot draws from (rares twice and mythic rares once on a rare sheet).</summary>
/// <param name="Kind">What the sheet holds; names the refusal sentence when it runs short.</param>
/// <param name="Entries">Certified entries, with a rare sheet's repetitions.</param>
/// <param name="Distinct">Different certified printings on the sheet.</param>
/// <param name="Share">Certified weight over the whole sheet's weight - the share of real draws this module can deal.</param>
internal sealed record BoosterSheet(string Kind, IReadOnlyList<LimitedSheetEntry> Entries, int Distinct, double Share)
{
    public bool IsEmpty => Entries.Count == 0;
}

/// <summary>One slot of a pack: how many cards, drawn from which sheet (with integer odds between alternatives).</summary>
internal sealed record BoosterSlot(int Count, IReadOnlyList<(int Weight, BoosterSheet Sheet)> Branches)
{
    /// <summary>Commander Legends: the two legends are never two mythic rares.</summary>
    public bool NoTwoMythics { get; init; }

    /// <summary>The certified share of this slot's real draws: each alternative's share at its published odds.</summary>
    public double Share => Branches.Sum(branch => branch.Weight * branch.Sheet.Share) / Branches.Sum(branch => branch.Weight);
}

public sealed partial class LimitedBoosterSet
{
    /// <summary>The slots of a Commander Draft pack, in pack order, without the foil; empty for a core set.</summary>
    internal IReadOnlyList<BoosterSlot> Slots { get; init; } = Array.Empty<BoosterSlot>();

    /// <summary>The Commander Draft sets' legend sheets (legendary creatures and planeswalkers), for coverage and bots.</summary>
    public IReadOnlyList<LimitedSheetEntry> Legends { get; init; } = Array.Empty<LimitedSheetEntry>();
}

public static partial class MagicBoosters
{
    // Sheet kinds; each names one refusal sentence (CommanderShortageReason).
    private const string CommonSheet = "common";
    private const string UncommonSheet = "uncommon";
    private const string RareSheetKind = "rare";
    private const string LegendSheet = "legend";
    private const string LegendUncommonSheet = "legend-uncommon";
    private const string LegendRareSheet = "legend-rare";
    private const string BackgroundSheet = "background";
    private const string BackgroundRareSheet = "background-rare";
    private const string SpecialSheet = "special";

    /// <summary>A legendary creature or planeswalker - the cards of a legend slot (a Background has its own slot).</summary>
    internal static bool IsLegendPrinting(LimitedPrinting printing)
    {
        var parts = printing.TypeLine.Split('—');
        var types = parts[0];
        var subtypes = parts.Length > 1 ? parts[1] : string.Empty;
        return types.Contains("Legendary", StringComparison.Ordinal)
            && (types.Contains("Creature", StringComparison.Ordinal) || types.Contains("Planeswalker", StringComparison.Ordinal))
            && !subtypes.Contains("Background", StringComparison.Ordinal);
    }

    /// <summary>A legendary Background enchantment (CR 702.124k) - the card of Battle for Baldur's Gate's Background slot.</summary>
    internal static bool IsBackgroundPrinting(LimitedPrinting printing)
    {
        var parts = printing.TypeLine.Split('—');
        return parts.Length > 1 && parts[0].Contains("Legendary", StringComparison.Ordinal)
            && parts[1].Contains("Background", StringComparison.Ordinal);
    }

    /// <summary>Prepares one Commander Draft set: its sheets and slots as its collation has them, coverage, offer.</summary>
    private static LimitedBoosterSet BuildCommander(MagicCardPool pool, LimitedSet set, Dictionary<(string Set, LimitedPrinting Printing), string> resolved,
        IReadOnlySet<string> certified)
    {
        var collation = CollationOf(set);

        // A sheet of every printing matching the predicate; rares twice and mythic rares once when weighted.
        BoosterSheet Sheet(string kind, Func<LimitedPrinting, bool> predicate, bool rareWeighted = false)
        {
            var printings = set.Printings.Where(predicate).ToArray();
            int Weight(LimitedPrinting printing) => rareWeighted && printing.Rarity == BoosterRarity.Rare ? 2 : 1;
            var entries = new List<LimitedSheetEntry>();
            var distinct = 0;
            foreach (var printing in printings)
            {
                if (!resolved.TryGetValue((set.Code, printing), out var id) || !certified.Contains(id))
                    continue;
                distinct++;
                for (var i = 0; i < Weight(printing); i++)
                    entries.Add(new LimitedSheetEntry(printing, id));
            }

            var total = printings.Sum(Weight);
            return new BoosterSheet(kind, entries, distinct, total == 0 ? 0 : (double)entries.Count / total);
        }

        static bool Rarity(LimitedPrinting p, params BoosterRarity[] rarities) => rarities.Contains(p.Rarity);
        bool Plain(LimitedPrinting p) => !IsLegendPrinting(p) && !IsBackgroundPrinting(p) && !p.IsBasicLand;

        var common = Sheet(CommonSheet, p => Plain(p) && Rarity(p, BoosterRarity.Common));
        var uncommon = Sheet(UncommonSheet, p => Plain(p) && Rarity(p, BoosterRarity.Uncommon));
        // "Non-legendary" rare: not a legend of the legend slots (a legendary land such as Baldur's Gate is here).
        var rare = Sheet(RareSheetKind, p => Plain(p) && Rarity(p, BoosterRarity.Rare, BoosterRarity.Mythic), rareWeighted: true);
        var special = Sheet(SpecialSheet, p => p.Rarity == BoosterRarity.Special && !IsBackgroundPrinting(p));
        var legends = Sheet(LegendSheet, p => IsLegendPrinting(p) && Rarity(p, BoosterRarity.Uncommon, BoosterRarity.Rare, BoosterRarity.Mythic));
        var legendUncommon = Sheet(LegendUncommonSheet, p => IsLegendPrinting(p) && Rarity(p, BoosterRarity.Uncommon));
        var legendRare = Sheet(LegendRareSheet, p => IsLegendPrinting(p) && Rarity(p, BoosterRarity.Rare, BoosterRarity.Mythic), rareWeighted: true);
        var background = Sheet(BackgroundSheet, p => IsBackgroundPrinting(p) && Rarity(p, BoosterRarity.Common, BoosterRarity.Uncommon));
        var backgroundRare = Sheet(BackgroundRareSheet, p => IsBackgroundPrinting(p) && Rarity(p, BoosterRarity.Rare));

        static BoosterSlot Slot(int count, BoosterSheet sheet) => new(count, new[] { (1, sheet) });
        static BoosterSlot Either(int count, int firstWeight, BoosterSheet first, int secondWeight, BoosterSheet second) =>
            new(count, new[] { (firstWeight, first), (secondWeight, second) });

        // The slots of each collation, in the order the published contents list them (see BoosterCollation).
        IReadOnlyList<BoosterSlot> slots = collation switch
        {
            BoosterCollation.CommanderLegendsDraftBooster => new[]
            {
                Slot(12, common),
                // "about 1 in every 6 packs, the Prismatic Piper appears in place of a common"
                Either(1, 5, common, 1, special),
                Slot(3, uncommon),
                Slot(1, rare),
                Slot(2, legends) with { NoTwoMythics = true },
            },
            BoosterCollation.BattleForBaldursGateDraftBooster => new[]
            {
                // "1 Legendary creature or planeswalker (rare or mythic rare in 31% of boosters)"
                Either(1, 69, legendUncommon, 31, legendRare),
                // "1 Legendary Background (rare in 1 of 12 boosters)"
                Either(1, 11, background, 1, backgroundRare),
                Slot(1, rare),
                Slot(3, uncommon),
                Slot(13, common),
            },
            BoosterCollation.CommanderMastersDraftBooster => new[]
            {
                Slot(10, common),
                // "In every sixth booster, one common is replaced with the Prismatic Piper."
                Either(1, 5, common, 1, special),
                Slot(3, uncommon),
                Slot(2, legendUncommon),
                Slot(1, legendRare),
                Slot(1, rare),
                // "1 Nonlegendary uncommon (in two thirds of boosters) or nonlegendary rare or mythic rare (one third)"
                Either(1, 2, uncommon, 1, rare),
            },
            _ => Array.Empty<BoosterSlot>(),
        };

        // Added basic lands (CR 100.2b): the set's own basic printings where it has certified ones (Commander Masters),
        // otherwise the pool's basic land of that name - Commander Legends and Battle for Baldur's Gate print none.
        var basics = set.Printings.Where(p => p.IsBasicLand)
            .Where(p => resolved.TryGetValue((set.Code, p), out var id) && certified.Contains(id))
            .Select(p => new LimitedSheetEntry(p, resolved[(set.Code, p)]))
            .ToList();
        var basicDefinitions = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in MagicBasicLands.All)
        {
            if (basics.FirstOrDefault(entry => entry.Printing.FaceName == name) is { } own)
                basicDefinitions[name] = own.DefinitionId;
            else if (pool.Find(name) is { } definition && MagicBasicLands.Is(definition)
                && MagicLimitedCertification.Admissible(pool, new[] { definition.Id }).Contains(definition.Id))
                basicDefinitions[name] = definition.Id;
        }

        // Expected share of a real pack: every slot at its published odds, the foil like a card of any of the others.
        var cards = slots.Sum(slot => slot.Count);
        var nonFoil = slots.Sum(slot => slot.Count * slot.Share);
        var foil = cards == 0 ? 0 : nonFoil / cards;
        var packShare = slots.Count == 0 ? 0 : (nonFoil + foil) / CommanderDraftPackSize;

        // A sheet runs short when no alternative of a slot can fill it, counting every slot that draws from it.
        var needed = new Dictionary<BoosterSheet, int>(ReferenceEqualityComparer.Instance);
        foreach (var slot in slots)
            foreach (var (_, sheet) in slot.Branches)
                needed[sheet] = needed.GetValueOrDefault(sheet) + slot.Count;
        string? shortage = null;
        foreach (var slot in slots)
        {
            if (slot.Branches.Any(branch => branch.Sheet.Distinct >= needed[branch.Sheet]))
                continue;
            // The first alternative names the slot (the Prismatic Piper's replacement slot is a common slot).
            var (_, sheet) = slot.Branches[0];
            shortage = CommanderShortageReason(set, sheet.Kind, sheet.Distinct, needed[sheet]);
            break;
        }

        var reason = collation is null || slots.Count == 0 ? $"{set.Name} has no pack shape in this module."
            : shortage
            ?? (basicDefinitions.Count < MagicBasicLands.All.Count ? $"{set.Name} lacks a supported printing of one of the five basic lands." : null)
            ?? (packShare < MinimumPackShare ? $"Only {packShare:P0} of a {set.Name} pack is supported; at least {MinimumPackShare:P0} is required." : null);

        int Count(Func<LimitedPrinting, bool> predicate) => set.Printings.Count(predicate);
        int Certified(Func<LimitedPrinting, bool> predicate) =>
            set.Printings.Where(predicate).Count(p => resolved.TryGetValue((set.Code, p), out var id) && certified.Contains(id));
        bool PlainOf(LimitedPrinting p, BoosterRarity rarity) => Plain(p) && p.Rarity == rarity;
        bool Legend(LimitedPrinting p) => IsLegendPrinting(p) && p.Rarity != BoosterRarity.Special;
        bool Background(LimitedPrinting p) => IsBackgroundPrinting(p) && p.Rarity != BoosterRarity.Special;

        var coverage = new LimitedSetCoverage
        {
            SetCode = set.Code,
            SetName = set.Name,
            Commons = Count(p => PlainOf(p, BoosterRarity.Common)),
            CertifiedCommons = Certified(p => PlainOf(p, BoosterRarity.Common)),
            Uncommons = Count(p => PlainOf(p, BoosterRarity.Uncommon)),
            CertifiedUncommons = Certified(p => PlainOf(p, BoosterRarity.Uncommon)),
            Rares = Count(p => PlainOf(p, BoosterRarity.Rare)),
            CertifiedRares = Certified(p => PlainOf(p, BoosterRarity.Rare)),
            Mythics = Count(p => PlainOf(p, BoosterRarity.Mythic)),
            CertifiedMythics = Certified(p => PlainOf(p, BoosterRarity.Mythic)),
            BasicLands = Count(p => p.IsBasicLand),
            CertifiedBasicLands = basics.Count,
            Legends = Count(Legend),
            CertifiedLegends = Certified(Legend),
            Backgrounds = Count(Background),
            CertifiedBackgrounds = Certified(Background),
            PackSize = CommanderDraftPackSize,
            Unresolved = set.Printings.Count(printing => !resolved.ContainsKey((set.Code, printing))),
            ExpectedPackShare = Math.Round(packShare, 4),
            Offered = reason is null,
            Reason = reason,
        };

        var rareSheet = rare.Entries;
        return new LimitedBoosterSet(set, collation ?? BoosterCollation.CommanderLegendsDraftBooster, common.Entries, uncommon.Entries, rareSheet,
            basics, basicDefinitions, coverage)
        {
            Slots = slots,
            Legends = collation == BoosterCollation.CommanderLegendsDraftBooster ? legends.Entries : legendUncommon.Entries.Concat(legendRare.Entries).ToArray(),
        };
    }

    /// <summary>Why a Commander Draft set's packs cannot be filled from what this module supports - one sentence per sheet.</summary>
    private static string CommanderShortageReason(LimitedSet set, string sheet, int have, int need) => sheet switch
    {
        CommonSheet => $"{set.Name} has only {have} supported commons; a pack needs {need}.",
        UncommonSheet => $"{set.Name} has only {have} supported uncommons; a pack needs {need}.",
        RareSheetKind => $"{set.Name} has no supported rare or mythic rare.",
        LegendSheet => $"{set.Name} has only {have} supported legendary creatures or planeswalkers; its packs need {need}.",
        LegendUncommonSheet => $"{set.Name} has only {have} supported legendary uncommons; a pack needs {need}.",
        LegendRareSheet => $"{set.Name} has no supported legendary rare or mythic rare.",
        BackgroundSheet or BackgroundRareSheet => $"{set.Name} has no supported legendary Background.",
        _ => $"{set.Name} has no pack shape in this module.",
    };

    /// <summary>Opens one Commander Draft pack: every slot in order, then the foil.</summary>
    private static IReadOnlyList<LimitedCard> OpenCommanderPack(LimitedBoosterSet set, IRandomSource random, string idPrefix)
    {
        var drawn = new List<LimitedSheetEntry>(CommanderDraftPackSize);
        var taken = new HashSet<LimitedPrinting>();
        foreach (var slot in set.Slots)
        {
            var sheet = Branch(slot, random);
            for (var i = 0; i < slot.Count; i++)
            {
                var mythicTaken = slot.NoTwoMythics && i > 0 && drawn[^1].Printing.Rarity == BoosterRarity.Mythic;
                var entry = Draw(sheet, random, candidate => !taken.Contains(candidate.Printing)
                    && !(mythicTaken && candidate.Printing.Rarity == BoosterRarity.Mythic));
                taken.Add(entry.Printing);
                drawn.Add(entry);
            }
        }

        // The foil: a card of any rarity, drawn like one more card of a slot chosen by its share of the pack.
        var weights = set.Slots.Sum(slot => slot.Count);
        var pick = random.NextInt(weights);
        var foilSlot = set.Slots.First(slot => (pick -= slot.Count) < 0);
        var foil = Draw(Branch(foilSlot, random), random, _ => true);

        var cards = drawn.Select((entry, index) => Card(set, entry, $"{idPrefix}{index + 1:00}", foil: false)).ToList();
        cards.Add(Card(set, foil, $"{idPrefix}{drawn.Count + 1:00}", foil: true));
        return cards;
    }

    private static LimitedCard Card(LimitedBoosterSet set, LimitedSheetEntry entry, string cardId, bool foil) =>
        new(cardId, entry.DefinitionId, entry.Printing.FaceName, entry.Printing.Rarity, set.Set.Code, entry.Printing.CollectorNumber) { Foil = foil };

    /// <summary>One alternative of a slot by its odds, among the alternatives that have certified cards.</summary>
    private static BoosterSheet Branch(BoosterSlot slot, IRandomSource random)
    {
        var open = slot.Branches.Where(branch => !branch.Sheet.IsEmpty).ToArray();
        if (open.Length == 1)
            return open[0].Sheet;
        var pick = random.NextInt(open.Sum(branch => branch.Weight));
        return open.First(branch => (pick -= branch.Weight) < 0).Sheet;
    }

    /// <summary>A uniform draw from a sheet's entries that pass the filter (the offer rule guarantees there is one).</summary>
    private static LimitedSheetEntry Draw(BoosterSheet sheet, IRandomSource random, Func<LimitedSheetEntry, bool> allowed)
    {
        var candidates = sheet.Entries.Where(allowed).ToArray();
        if (candidates.Length == 0)
            candidates = sheet.Entries.ToArray();
        return candidates[random.NextInt(candidates.Length)];
    }
}
