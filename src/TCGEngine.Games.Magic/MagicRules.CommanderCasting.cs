// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    internal static string CommanderCastCountKey(CardInstanceId card) => $"magic.commander.casts:{card.Value}";

    private void RecordCompletedCommanderCast(MatchState state,PlayerId payer,CardInstanceId card,ZoneId origin)
    {
        // Oathbreaker's Signature Spell is taxed per cast from the command zone like the commander (MagicRules.Oathbreaker.cs).
        if (origin!=ZoneId.Of(ZoneKind.CommandZone,payer) || !CountsCommandZoneCast(card))
            return;
        var resources=state.Player(payer).Resources;
        var key=CommanderCastCountKey(card);
        resources.Set(key,checked(resources[key]+1));
    }

    private string? SpellCostFor(MatchState state, CardInstance card, CardDefinition definition, PlayerId payer,
        IReadOnlyList<string>? choices, out MagicMana.ManaCost cost, IReadOnlyList<CardInstanceId>? targets = null,
        int playerTargetCount = 0, IReadOnlyList<StackItemId>? stackTargets = null)
    {
        // The definition of a chosen mode holds that mode's sentence only; what the cast costs is printed on the card.
        if (definition.Extra.ContainsKey(ModalSpells.SelectedModeKey)) definition = _pool.Find(definition.Id) ?? definition;
        // CR 702.146a: a card cast transformed from the graveyard for its disturb cost (the definition is its back face).
        if (Disturb.IsChosen(choices))
        {
            var front = _pool.FrontFaceOf(definition) ?? definition;
            if (Disturb.CostOf(front) is not { } disturb || !IsDisturbCast(card, front, payer, choices) && card.Zone.Kind != ZoneKind.Stack)
            {
                cost = default;
                return "This card cannot be cast for its disturb cost now.";
            }
            cost = disturb;
            return null;
        }
        if (!MagicPrintedManaCost.IsSupported(definition))
        {
            cost=default;
            return "This card's printed mana cost is not supported.";
        }
        // Invigorate: the opponent's 3-life gain replaces the mana cost while you control a Forest.
        if (InvigorateAlt.IsChosen(choices))
        {
            cost = new MagicMana.ManaCost(0, []);
            return InvigorateAlt.LifeOf(definition) > 0 && InvigorateAlt.ControlsForest(state, payer)
                ? null : "This card cannot be cast for its alternative cost now.";
        }
        // Rouse: "you may pay 2 life rather than pay ~'s mana cost" while controlling a Swamp.
        if (LifeInsteadCost.IsChosen(choices))
        {
            cost = new MagicMana.ManaCost(0, []);
            return LifeInsteadCost.Of(definition) is { } lifeInstead
                && LifeInsteadCost.ControlsLand(state, payer, lifeInstead.LandType)
                && state.Player(payer).Life >= lifeInstead.Life
                ? null : "This card cannot be cast for life instead of mana now.";
        }
        // Pitch casts (Force of Will, Pyrokinesis): the exile-and-life cost replaces the mana cost.
        if (PitchCast.IsChosen(choices))
        {
            cost = new MagicMana.ManaCost(0, []);
            return card.Zone.Kind == ZoneKind.Hand && PitchCast.OfAny(definition) is not null
                ? null : "This card cannot be cast for its pitch cost now.";
        }
        // Flare casts: sacrificing a nontoken creature of the printed color replaces the mana cost.
        if (Flare.IsChosen(choices))
        {
            cost = new MagicMana.ManaCost(0, []);
            return card.Zone.Kind == ZoneKind.Hand && Flare.Of(definition) is not null
                ? null : "This card cannot be cast for its flare cost now.";
        }
        // Thwart casts: returning the printed permanents replaces the mana cost instead.
        if (CastReturn.IsChosen(choices) && CastReturn.Of(definition) is { Alternative: true })
        {
            cost = new MagicMana.ManaCost(0, []);
            return card.Zone.Kind == ZoneKind.Hand
                ? null : "This card cannot be cast for its return cost now.";
        }
        // Foil casts: discarding an Island card and another card replaces the mana cost.
        if (FoilCast.IsChosen(choices))
        {
            cost = new MagicMana.ManaCost(0, []);
            return card.Zone.Kind == ZoneKind.Hand && FoilCast.Of(definition)
                ? null : "This card cannot be cast for its foil cost now.";
        }

        // CR 702.85a: a card cascade exiled is cast without paying its mana cost; a Mad Wizard's Lair
        // revealed card likewise (DungeonLairEffect's offer tag).
        if (Cascade.IsChosen(choices))
        {
            cost = new MagicMana.ManaCost(0, []);
            return Cascade.IsOffered(card) || DungeonLairEffect.IsOffered(card) || HideawayPlayEffect.IsOffered(card) || BeseechTheMirror.IsOffered(card)
                || SunforgerEffect.IsOffered(card)
                ? null : "This card may not be cast without paying its mana cost.";
        }
        // "you may play that card without paying its mana cost" (Mind's Desire's free impulse grant).
        if (ImpulsePermission.IsFreeChosen(choices))
        {
            cost = new MagicMana.ManaCost(0, []);
            return ImpulsePermission.AllowsFree(state, card, payer, IsLand(definition))
                ? null : "This card may not be cast without paying its mana cost.";
        }
        // CR 702.170d: a plotted card is cast without paying its mana cost.
        if (Plot.IsChosen(choices))
        {
            cost = new MagicMana.ManaCost(0, []);
            return Plot.CanCast(state, card, payer) ? null : "This card is not plotted from an earlier turn.";
        }
        // CR 702.35a: a madness card discarded into exile is cast for its madness cost.
        if (Madness.IsChosen(choices))
        {
            cost = Madness.CostOf(definition) ?? new MagicMana.ManaCost(0, []);
            return card.Zone.Kind == ZoneKind.Exile && card.Tags.Contains(Madness.Tag) && Madness.CostOf(definition) is not null
                ? null : "This card can't be cast for its madness cost now.";
        }
        var alternate = BestowRecipe.IsChoice(choices) ? BestowRecipe.Read(definition) : null;
        // CR 702.34a: the flashback cost replaces the mana cost of a cast from the graveyard
        // (a granted flashback - Snapcaster Mage, Archmage's Newt - when the card has one).
        var flashback = card.Zone == ZoneId.Of(ZoneKind.Graveyard, payer)
            ? Flashback.GrantedCost(state, card, definition, _pool)
                ?? (Flashback.SacrificeCountOf(definition) > 0 ? new MagicMana.ManaCost(0, []) : Flashback.CostOf(definition)) : null;
        // "Flashback {cost}, Pay N life." (Deep Analysis): the life part belongs to the printed cost, so a
        // granted flashback replaces it whole; insufficient life cannot pay it (CR 119.4).
        var flashbackLife = flashback is not null && Flashback.GrantedCost(state, card, definition, _pool) is null
            ? Flashback.LifeCostOf(definition) : 0;
        if (flashbackLife > 0 && state.Player(payer).Life < flashbackLife)
        {
            cost = default;
            return $"Not enough life to pay this spell's flashback life cost.";
        }
        var printed = alternate?.AlternateCost ?? flashback ?? _pool.GetManaCost(definition);
        // CR 107.4e / 601.2f: the announced hybrid split decides which halves are paid.
        if (alternate is null && flashback is null && HybridMana.Has(definition.PrintedManaCost))
        {
            // Unannounced: the first split the payer's pool can pay, else the first split.
            var split = HybridMana.ChoiceOf(choices) ?? HybridMana.Choices(definition.PrintedManaCost!)
                .FirstOrDefault(choice => HybridMana.Cost(definition.PrintedManaCost!, choice) is { } candidate
                    && MagicMana.CanPay(state, payer, candidate) is null);
            if (HybridMana.Cost(definition.PrintedManaCost!, split) is not { } hybrid)
            {
                cost = default;
                return "This hybrid split does not fit the printed mana cost.";
            }
            printed = hybrid;
        }
        // Phyrexian mana (CR 107.4f): symbols announced as paid with life leave the mana cost;
        // the life itself is paid in CompleteSpellCast.
        if (alternate is null && flashback is null && definition.PrintedManaCost is { } phyrexianCost
            && PhyrexianMana.ColorsOf(phyrexianCost) is { } phyrexianColors && !HybridMana.Has(phyrexianCost))
        {
            if (PhyrexianMana.MaskOf(choices, phyrexianColors.Count) is not { } phyrexianMask)
            {
                cost = default;
                return "This spell has no such phyrexian payment choice.";
            }
            printed = new MagicMana.ManaCost(printed.Value,
                PhyrexianMana.ColorsWithMask(phyrexianCost, phyrexianMask), printed.Snow);
        }
        // CR 702.37c: casting a card face down costs {3}.
        if (Morph.IsChosen(choices))
        {
            if (Morph.CostOf(definition) is null && !definition.Extra.ContainsKey(Morph.SelectedKey) || flashback is not null)
            {
                cost = default;
                return "This card cannot be cast face down here.";
            }
            printed = new MagicMana.ManaCost(3, []);
        }
        // Splice: the revealed card's splice cost is paid on top of this spell's cost.
        if (Splice.TryChosen(choices, out var spliceCard))
        {
            if (!Splice.CanSplice(state, card, definition, payer, spliceCard, _pool)
                || Splice.Of(state.Cards.GetDefinition(spliceCard)) is not { } splice)
            {
                cost = default;
                return "This spell cannot splice that card here.";
            }
            printed = new MagicMana.ManaCost(printed.Value + splice.Cost.Value,
                [.. printed.Colors, .. splice.Cost.Colors], printed.Snow + splice.Cost.Snow);
        }
        // "You may cast ~ as though it had flash if you pay {2} more to cast it." (Rout): the
        // printed cost plus the additional amount, at instant timing (ValidatePlayCard).
        if (FlashPayCast.IsChosen(choices))
        {
            if (FlashPayCast.ExtraCostOf(definition, card) is not { } extra || alternate is not null || flashback is not null)
            {
                cost = default;
                return "This card cannot be cast as though it had flash here.";
            }
            printed = new MagicMana.ManaCost(printed.Value + extra.Value,
                [.. printed.Colors, .. extra.Colors], printed.Snow + extra.Snow);
        }
        // CR 702.138a: the escape cost is an alternative cost paid from the graveyard (the exile is a casting card cost).
        if (Escape.IsChosen(choices))
        {
            if (Escape.CostOf(definition) is not { } escape || card.Zone != ZoneId.Of(ZoneKind.Graveyard, payer) || alternate is not null
                || Evoke.IsEvoked(choices) || Morph.IsChosen(choices))
            {
                cost = default;
                return "This card has no escape cost here.";
            }
            printed = escape.Mana;
        }
        // CR 702.119a: the emerge cost reduced by the sacrificed creature's mana value (generic part only).
        if (Emerge.CreatureIn(choices) is { } emerged)
        {
            if (Emerge.CostOf(definition) is not { } emerge || card.Zone.Kind != ZoneKind.Hand || alternate is not null
                || state.Cards.TryGet(emerged) is not { Zone.Kind: ZoneKind.Battlefield } victim)
            {
                cost = default;
                return "This card cannot be cast for its emerge cost now.";
            }
            printed = new MagicMana.ManaCost((int)Math.Max(0L, emerge.Value - Math.Max(0L, MagicPermanentManaValue.Of(state, victim))), emerge.Colors, emerge.Snow);
        }
        // Web-slinging: an alternative cost from the hand (the returned creature is a casting card cost).
        if (WebSlinging.IsChosen(choices))
        {
            if (WebSlinging.CostOf(definition) is not { } slung || card.Zone.Kind != ZoneKind.Hand || alternate is not null)
            {
                cost = default;
                return "This card has no web-slinging cost here.";
            }
            printed = slung;
        }
        // Borderpost: an alternative cost from the hand (the returned basic land is a casting card cost).
        if (BorderpostAltCost.IsChosen(choices))
        {
            if (BorderpostAltCost.CostOf(definition) is not { } borderpostCost || card.Zone.Kind != ZoneKind.Hand || alternate is not null)
            {
                cost = default;
                return "This card has no Borderpost alternative cost here.";
            }
            printed = borderpostCost;
        }
        // CR 702.190a: the sneak cost is an alternative cost from the hand during your declare blockers step;
        // Ninja Teen level 3 grants it to creature cards in the graveyard instead.
        if (Sneak.IsChosen(choices))
        {
            if (NinjaTeenSneak.CostFor(state, card, definition, payer) is not { } paid || alternate is not null || !Sneak.IsWindow(state, payer))
            {
                cost = default;
                return "This card cannot be cast for its sneak cost now.";
            }
            printed = paid;
        }
        // Mayhem: a card discarded this turn is cast from the graveyard for its mayhem cost.
        if (Mayhem.IsChosen(choices))
        {
            if (Mayhem.CostOf(definition) is not { } paid || !Mayhem.CanCast(state, card, definition, payer) || alternate is not null)
            {
                cost = default;
                return "This card was not discarded this turn or has no mayhem cost.";
            }
            printed = paid;
        }
        // CR 702.143a: a foretold card is cast for its foretell cost (an alternative cost).
        if (Foretell.IsChosen(choices))
        {
            if (Foretell.CostOf(definition) is not { } foretell || !Foretell.CanCast(state, card, payer) || alternate is not null)
            {
                cost = default;
                return "This card is not foretold from an earlier turn.";
            }
            printed = foretell;
        }
        // CR 702.137a / 702.117a: the spectacle and surge costs are alternative costs while their condition holds.
        if (ConditionalAlternativeCost.ChoiceIn(choices) is { } conditional)
        {
            if (ConditionalAlternativeCost.CostOf(definition, conditional) is not { } paid || card.Zone.Kind != ZoneKind.Hand || alternate is not null
                || flashback is not null || Evoke.IsEvoked(choices) || Morph.IsChosen(choices) || Dash.IsDashed(choices) || Blitz.IsChosen(choices)
                || !ConditionalCostHolds(state, payer, conditional))
            {
                cost = default;
                return "This alternative cost is not available now.";
            }
            printed = paid;
        }
        // CR 702.152a: the blitz cost is an alternative cost.
        if (Blitz.IsChosen(choices))
        {
            if (Blitz.CostOf(definition) is not { } blitz || card.Zone.Kind != ZoneKind.Hand || alternate is not null || flashback is not null
                || Evoke.IsEvoked(choices) || Morph.IsChosen(choices) || Dash.IsDashed(choices) || Warp.IsChosen(choices))
            {
                cost = default;
                return "This card has no blitz cost here.";
            }
            printed = blitz;
        }
        // CR 702.185a: the warp cost is an alternative cost paid from the hand.
        if (Warp.IsChosen(choices))
        {
            if (Warp.CostOf(definition) is not { } warp || card.Zone.Kind != ZoneKind.Hand || alternate is not null || flashback is not null
                || Evoke.IsEvoked(choices) || Morph.IsChosen(choices) || Dash.IsDashed(choices) || Escape.IsChosen(choices))
            {
                cost = default;
                return "This card has no warp cost here.";
            }
            printed = warp;
        }
        // CR 702.109a: the dash cost is an alternative cost too.
        if (Dash.IsDashed(choices))
        {
            if (Dash.CostOf(definition) is not { } dash || flashback is not null || alternate is not null || Evoke.IsEvoked(choices))
            {
                cost = default;
                return "This spell has no dash cost here.";
            }
            printed = dash;
        }
        // CR 702.176a: the impending cost is an alternative cost from the hand.
        if (Impending.IsChosen(choices))
        {
            if (Impending.CostOf(definition) is not { } impending || card.Zone.Kind != ZoneKind.Hand || alternate is not null || flashback is not null
                || Evoke.IsEvoked(choices) || Morph.IsChosen(choices) || Dash.IsDashed(choices) || Warp.IsChosen(choices) || Blitz.IsChosen(choices))
            {
                cost = default;
                return "This card has no impending cost here.";
            }
            printed = impending.Cost;
        }
        // CR 702.96a: the overload cost is an alternative cost.
        if (Overload.IsChosen(choices))
        {
            if (Overload.CostOf(definition) is not { } overload || flashback is not null || alternate is not null || Evoke.IsEvoked(choices)
                || Dash.IsDashed(choices) || Morph.IsChosen(choices))
            {
                cost = default;
                return "This spell has no overload cost here.";
            }
            printed = overload;
        }
        // CR 702.113a: the awaken cost is an alternative cost (the rider runs only for that cast).
        if (Awaken.IsChosen(choices))
        {
            if (Awaken.CostOf(definition) is not { } awaken || flashback is not null || alternate is not null || Evoke.IsEvoked(choices)
                || Dash.IsDashed(choices) || Overload.IsChosen(choices) || Morph.IsChosen(choices))
            {
                cost = default;
                return "This spell has no awaken cost here.";
            }
            printed = awaken;
        }
        // Raid alternate cost (Admiral's Order): the printed alt cost replaces the mana cost while the raid condition holds.
        if (RaidAltCast.IsChosen(choices))
        {
            if (RaidAltCast.Of(definition) is not { } raidCost || !RaidAltCast.AttackedThisTurn(state, payer))
            {
                cost = default;
                return "This card cannot be cast for its raid cost now.";
            }
            printed = raidCost;
        }
        // "If you control a commander, you may cast this spell without paying its mana cost.": nothing printed is paid; taxes still are.
        if (CommanderFreeCast.IsChosen(choices))
        {
            if (card.Zone.Kind != ZoneKind.Hand || flashback is not null || alternate is not null || !CommanderFreeCast.IsOpen(state, payer, definition))
            {
                cost = default;
                return "This card is cast without paying its mana cost only while you control a commander.";
            }
            printed = new MagicMana.ManaCost(0, []);
        }
        // CR 702.74a: the evoke cost is an alternative cost, paid instead of the mana cost.
        if (Evoke.IsEvoked(choices))
        {
            if (Evoke.CostOf(definition, choices) is not { } evoke || flashback is not null || alternate is not null)
            {
                cost = default;
                return "This spell has no evoke cost here.";
            }
            printed = evoke;
        }
        // CR 702.33c / 601.2f: a paid kicker is an additional cost added to the total.
        // CR 702.166: a bargained cast carries the kicker choice but pays a sacrifice, not mana.
        if (Kicker.IsKicked(choices) && Bargain.IsChosen(choices) && !Bargain.Has(definition))
        {
            cost = default;
            return "This spell has no bargain.";
        }
        if (Kicker.IsKicked(choices) && !Bargain.IsChosen(choices) && !ViciousOffering.Of(definition))
        {
            if (Kicker.CostOf(definition) is not { } kick)
            {
                cost = default;
                return "This spell has no kicker cost.";
            }
            printed = new MagicMana.ManaCost(printed.Value + kick.Value, [.. printed.Colors, .. kick.Colors], printed.Snow + kick.Snow);
        }
        // CR 702.33c: each multikicker payment adds the kicker cost again.
        if (Multikicker.TimesIn(choices) is > 0 and var multikicks)
        {
            if (Multikicker.CostOf(definition) is not { } multikick)
            {
                cost = default;
                return "This spell has no multikicker cost.";
            }
            printed = new MagicMana.ManaCost(printed.Value + multikick.Value * multikicks,
                [.. printed.Colors, .. Enumerable.Repeat(multikick.Colors, multikicks).SelectMany(colors => colors)],
                printed.Snow + multikick.Snow * multikicks);
        }
        // CR 702.172b: a spree cast pays each chosen mode's additional cost beyond the first.
        if (ModalSpells.SpreeAdditionalCost(_pool.Find(definition.Id) ?? definition, choices) is { } spreeAdditional)
            printed = new MagicMana.ManaCost(printed.Value + spreeAdditional.Value,
                [.. printed.Colors, .. spreeAdditional.Colors], printed.Snow + spreeAdditional.Snow);
        // CR 702.42: an entwined cast pays the entwine cost in addition to the mana cost.
        if (choices?.Contains(ModalSpells.EntwineChoice) == true
            && ModalSpells.EntwineOf(_pool.Find(definition.Id) ?? definition) is { } entwine)
            printed = new MagicMana.ManaCost(printed.Value + entwine.Value,
                [.. printed.Colors, .. entwine.Colors], printed.Snow + entwine.Snow);
        // Escalate (CR 702.121): each mode beyond the first pays the escalate cost again.
        if (ModalSpells.EscalateOf(_pool.Find(definition.Id) ?? definition) is { } escalate
            && ModalSpells.ChoiceIndices(choices ?? []) is { Length: > 1 } escalatedModes)
        {
            var extra = escalatedModes.Length - 1;
            printed = new MagicMana.ManaCost(printed.Value + escalate.Value * extra,
                [.. printed.Colors, .. Enumerable.Repeat(escalate.Colors, extra).SelectMany(colors => colors)],
                printed.Snow + escalate.Snow * extra);
        }
        // CR 702.27a / 601.2f: a paid buyback is an additional cost added to the total.
        if (Buyback.IsChosen(choices))
        {
            if (Buyback.CostOf(definition) is not { } buyback)
            {
                cost = default;
                return "This spell has no buyback cost.";
            }
            printed = new MagicMana.ManaCost(printed.Value + buyback.Value, [.. printed.Colors, .. buyback.Colors], printed.Snow + buyback.Snow);
        }
        // Discard-or-pay: the pay-mana shape adds its printed generic amount to the total cost.
        if (DiscardOrPay.IsPayChosen(choices)
            && DiscardOrPay.Of(definition) is { IsLife: false } discardOrPayMana)
            printed = new MagicMana.ManaCost(printed.Value + discardOrPayMana.Amount, printed.Colors, printed.Snow);
        // Sacrifice-or-pay: the pay shape adds its printed generic amount to the total cost.
        if (CastSacrifice.IsPayChosen(choices)
            && CastSacrifice.Of(definition) is { HasPayAlternative: true } castSacrificePay)
            printed = new MagicMana.ManaCost(printed.Value + castSacrificePay.PayAmount, printed.Colors, printed.Snow);
        // Tap/blight-or-pay: the pay shape adds its printed generic amount to the total cost.
        if (CastTapOrPay.IsPayChosen(choices)
            && CastTapOrPay.Of(definition) is { } castTapOrPayPay)
            printed = new MagicMana.ManaCost(printed.Value + castTapOrPayPay.PayAmount, printed.Colors, printed.Snow);
        var x = 0;
        if (RequiresX(definition) && !XValue.TryRead(choices, out x))
        {
            cost = default;
            return "Choose a nonnegative value for X before paying this spell's cost.";
        }
        if (AnnouncedXSpell.Matches(definition) && !AnnouncedXSpell.Supports(definition, x))
        {
            cost = default;
            return FormattableString.Invariant($"{definition.Name} is not read for X = {x}.");
        }
        // CR 601.2f / 903.8: add commander tax before reducing the total generic cost.
        var generic = Math.Max(0, printed.Value + (flashback is null ? (long)x * VariableEntryCreatureRecipe.XSymbols(definition) : 0)
            + PerTargetExtraCost.Extra(definition, (targets?.Count ?? 0) + playerTargetCount)
            + SpellGenericAdjustment(state, card, definition, payer, alternate is not null, targets, stackTargets, choices));
        if (generic>int.MaxValue-printed.Colors.Count-printed.Snow)
        {
            cost=default;
            return "The total spell cost exceeds the supported mana range.";
        }
        // Pending payments persist symbol counts, so X casts use the same color order when restored.
        var colorList = (RequiresX(definition) ? printed.Colors.Order().ToArray() : printed.Colors.ToArray()).ToList();
        // CR 601.2f: colored increases ("Black spells you cast cost {B} more") add their
        // symbols before colored reductions remove any.
        colorList.AddRange(KindCostReduction.ColoredIncreaseFor(state, definition, payer));
        // CR 601.2e: a colored cost reduction ("cost {R}{G} less") removes that mana from the total
        // cost, one symbol of each named color where the cost has it to give.
        foreach (var reduced in KindCostReduction.ColoredFor(state, definition, payer))
        {
            var at = colorList.IndexOf(reduced);
            if (at >= 0) colorList.RemoveAt(at);
        }
        cost=new MagicMana.ManaCost((int)generic,colorList,printed.Snow);
        // CR 702.51a: the announced convoke creatures pay part of the total cost.
        if (Convoke.ChoiceOf(choices) is { } convoked)
        {
            if (!Convoke.Has(definition)) return "This spell has no convoke.";
            var convokeError = Convoke.Reduce(state, payer, card.Id, convoked, cost, out cost);
            if (convokeError is not null) return convokeError;
        }
        // Gonti: "you may spend mana as though it were mana of any type to cast it": the same
        // coloured-symbols-become-generic conversion for the exiled card.
        if (ImpulsePermission.AllowsAnyColor(state, card, payer))
            cost = new MagicMana.ManaCost(cost.Value + cost.Colors.Count, [], cost.Snow);
        // "as though it were mana of any color": colored symbols become generic, {C} stays colorless (CR 609.4b, 107.4c).
        else if (ImpulsePermission.AllowsAnyColorOnly(state, card, payer))
            cost = new MagicMana.ManaCost(cost.Value + cost.Colors.Count(color => color != MagicColors.Colorless),
                [.. cost.Colors.Where(color => color == MagicColors.Colorless)], cost.Snow);
        // Rogue Class level 3: "you may spend mana as through it were mana of any color to cast them":
        // the coloured symbols become generic for this cast (snow symbols still ask for snow mana).
        if (RogueClassExile.Allows(state, card, payer))
            cost = new MagicMana.ManaCost(cost.Value + cost.Colors.Count, [], cost.Snow);
        return null;
    }

    private static bool RequiresX(CardDefinition definition) => VariableDamageSpellRecipe.Knows(definition.Name)
        || VariableEntryCreatureRecipe.Knows(definition.Name) || BraingeyserRecipe.IsCandidate(definition)
        || StreamOfLifeRecipe.Matches(definition) || HowlFromBeyondRecipe.Matches(definition) || SpellBlastRecipe.Matches(definition)
        || AnnouncedXSpell.Matches(definition) || PowerSinkRecipe.Matches(definition) || CounterUnlessPayRecipe.Matches(definition) || CullingRitualRecipe.Matches(definition) || PullFromTomorrowRecipe.Matches(definition) || MindTwistRecipe.Matches(definition) || MartialCoupRecipe.Matches(definition) || DamnablePactRecipe.Matches(definition) || ExsanguinateRecipe.Matches(definition) || DebtToTheDeathlessRecipe.Matches(definition) || TormentOfHailfireRecipe.Matches(definition) || WhiteSunsZenithRecipe.Matches(definition) || DecreeOfJusticeRecipe.Matches(definition) || EmptyThePitsRecipe.Matches(definition) || ShoalCast.IsShoal(definition)
        || BattleAtTheBridgeRecipe.Matches(definition) || CurseOfTheSwineRecipe.Matches(definition) || CometStormRecipe.Matches(definition) || DividedXRecipe.IsAnnounced(definition) || GazeOfGraniteRecipe.Matches(definition) || XManaValueSpells.Matches(definition) || DetonateRecipe.Matches(definition) || BlackSunsZenithRecipe.Matches(definition) || ConflagrateRecipe.Matches(definition) || RecallRecipe.Matches(definition);

    private long SpellGenericAdjustment(MatchState state, CardInstance card, CardDefinition definition, PlayerId payer, bool noncreatureAura = false,
        IReadOnlyList<CardInstanceId>? targets = null, IReadOnlyList<StackItemId>? stackTargets = null,
        IReadOnlyList<string>? choices = null)
    {
        var casts = CanCastFromCommandZone(state, card, payer) ? state.Player(payer).Resources[CommanderCastCountKey(card.Id)] : 0;
        return 2L * casts + KindCostReduction.IncreaseFor(state, definition, payer) + TargetedSpellTax.For(state, payer, targets)
            - MagicMana.GenericReduction(state, payer) - OriginSpellDiscounts.NonHandFor(state, card, payer)
            - SelfCostReductionOf(state, definition, payer, card, targets, this, stackTargets, choices) - (noncreatureAura ? 0 : StandingCostReductionOf(state, definition, payer));
    }

    private bool CanCastCommanderFromCommandZone(CardInstance card,PlayerId player) =>
        Commander?.IsDesignatedCommander(card.Id)==true && card.Owner==player
        && card.Zone==ZoneId.Of(ZoneKind.CommandZone,player);
}
