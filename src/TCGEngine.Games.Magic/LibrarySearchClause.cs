// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// A whole trigger body that searches its controller's library for one (or up to two) cards of a kind and puts them into the
/// hand, onto the battlefield (tapped) or on top of the shuffled library: "[you may] search your library for a Goblin card,
/// reveal it, put it into your hand, then shuffle", "search your library for a basic land card, put it onto the battlefield
/// tapped, then shuffle", "you may search your library for an Elf card, reveal it, then shuffle and put that card on top". The
/// bounded <see cref="EntryLibrarySearchEffect"/> asks the questions; the kind is read by the shared card-kind reader.
/// </summary>
internal static partial class LibrarySearchClause
{
    [GeneratedRegex(@"\A(?<may>you may )?search your library for (?:(?<any>a card)|(?:a|an) (?<kind>[A-Za-z ,'-]+?) card(?<mv> with (?:converted mana cost|mana value) \d{1,2} or (?:less|greater))?|up to (?<n>two|three) (?<kinds>[A-Za-z ,'-]+?) cards(?:(?<share> that share a land type))?)(?:(?<reveal>, reveal (?:it|that card|them))?(?:,| and) (?:and )?put (?:it|that card|them) (?<dest>into your hand|into your graveyard|onto the battlefield(?: tapped)?)(?:, then shuffle(?: your library)?|\. (?:If you do, shuffle(?: your library)?|Then shuffle(?: your library)?))|, reveal (?:it|that card), then shuffle(?: your library)? and put that card on top(?: of it)?(?<top>))\z", RegexOptions.CultureInvariant)]
    private static partial Regex Text();

    // Kinds the bounded search already names with its own subject words.
    private static readonly HashSet<string> NamedKinds = new(StringComparer.Ordinal)
    {
        "card", "artifact", "enchantment", "creature", "artifact or enchantment", "instant or sorcery", "sorcery", "basic land", "Forest",
        "Plains", "land", "Aura",
    };

    /// <summary>The search for a whole lower-case body without its final period, or null.</summary>
    internal static EntryLibrarySearchEffect? Read(string body, bool forSpell = false, bool forActivation = false)
    {
        if (Text().Match(body) is not { Success: true } match) return null;
        var two = match.Groups["kinds"].Success;
        var maximum = match.Groups["n"].Value == "three" ? 3 : two ? 2 : 1;
        var kind = two ? match.Groups["kinds"].Value : match.Groups["any"].Success ? "card" : match.Groups["kind"].Value + match.Groups["mv"].Value;
        if (!NamedKinds.Contains(kind) && TopCardsPickEffect.KindMatcher(kind) is null) return null;
        // "a Rebel permanent card": a creature type's permanents are creatures, never an Aura needing a host.
        var typedPermanent = kind.Split(' ') is [var subtype, "permanent", ..] && CreatureTypes.Canonical.ContainsKey(CreatureTypes.Normalize(subtype));
        // Two cards only for basic lands (the bounded search's two-card form).
        if (two && kind != "basic land") return null;
        var share = match.Groups["share"].Success;
        if (share && kind != "basic land") return null;
        var dest = match.Groups["dest"].Value;
        var battlefield = dest.StartsWith("onto the battlefield", StringComparison.Ordinal);
        // A permanent put straight onto the battlefield is a land, creature or artifact: no Aura attachment choice.
        // "nonland permanent with mana value N or less" (Guardian Sunmare) is the one generic permanent
        // search admitted anyway: an Aura picked this way enters unattached and the state-based actions
        // put it into its owner's graveyard, where a real attachment choice would have kept it.
        var nonlandPermanentByValue = kind.StartsWith("nonland permanent with mana value", StringComparison.Ordinal);
        if (battlefield && (kind is "card" or "enchantment" or "artifact or enchantment" or "Aura" || kind.Contains("permanent", StringComparison.Ordinal) && !typedPermanent && !nonlandPermanentByValue
                || kind.Contains("enchantment", StringComparison.Ordinal) || kind.Contains("instant", StringComparison.Ordinal)
                || kind.Contains("sorcery", StringComparison.Ordinal))) return null;
        var top = match.Groups["top"].Success;
        var graveyard = dest == "into your graveyard";
        if (graveyard && (two || match.Groups["reveal"].Success)) return null;
        try
        {
            return new EntryLibrarySearchEffect(kind, optionalSearch: match.Groups["may"].Success, toBattlefield: battlefield,
                tapOnArrival: dest.EndsWith(" tapped", StringComparison.Ordinal), forSpell: forSpell, maximumCards: maximum,
                forActivation: forActivation, revealSelected: !graveyard && (match.Groups["reveal"].Success || top), toLibraryTop: top,
                toGraveyard: graveyard, shareLandType: share);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>A trigger whose body begins with such a search, exactly as re-reading its printed sentence gives it.</summary>
    internal static bool SupportsTrigger(CardDefinition definition, TriggeredAbility ability)
    {
        // An intervening-if gate may stand before the search (Land Tax's upkeep condition).
        if (ability is not { Costs.Count: 0, Targets.Count: 0 }
            || ability.Effects.OfType<EntryLibrarySearchEffect>().FirstOrDefault(effect => !effect.ForSpell && !effect.ForActivation) is not { } search)
            return false;
        var card = new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText };
        // The same sentence can arrive through the ordinary trigger fallback or through an attached-attack head
        // ("Whenever equipped creature attacks, ..."); both must re-read to the registered program.
        var reread = ExactTriggerFallback.Read(card, ability.Text, 0) ?? AttachedAttackTriggers.Read(card, ability.Text, 0);
        return reread is { } trigger
            && trigger.Effects.OfType<EntryLibrarySearchEffect>().FirstOrDefault() is { } again
            && trigger.Trigger == ability.Trigger && trigger.Text == ability.Text && trigger.Step == ability.Step
            && trigger.Targets.Count == ability.Targets.Count && trigger.Costs.Count == ability.Costs.Count
            && trigger.Effects.Count == ability.Effects.Count
            && trigger.Effects.Zip(ability.Effects).All(pair => pair.First.Id == pair.Second.Id)
            && trigger.Conditions.Count == ability.Conditions.Count
            && trigger.Conditions.Zip(ability.Conditions).All(pair => pair.First.GetType() == pair.Second.GetType())
            && again.Id == search.Id;
    }

    /// <summary>
    /// A printed activated ability whose whole body is such a search ("{3}, {T}: Search your library for a Rebel permanent
    /// card ..."), exactly as re-reading the body after its cost gives it (ExactActivationBody).
    /// </summary>
    internal static bool SupportsActivation(CardDefinition definition, ICardAbility ability)
    {
        if (ability is not ActivatedAbility { Targets.Count: 0, IsManaAbility: false, Effects: [EntryLibrarySearchEffect { ForActivation: true } search] } activation
            || !definition.OracleText.Contains(activation.Text, StringComparison.Ordinal)) return false;
        var text = ExactActivationBody.WithoutReminder(activation.Text);
        foreach (var suffix in new[] { " Activate only as a sorcery.", " Activate this ability only any time you could cast a sorcery." })
            if (text.EndsWith(suffix, StringComparison.Ordinal)) text = text[..^suffix.Length];
        var at = text.IndexOf(": Search your library for ", StringComparison.Ordinal);
        return at > 0 && text.EndsWith('.')
            && Read("s" + text[(at + 3)..^1], forActivation: true) is { } again && again.Id == search.Id;
    }

    /// <summary>A printed instant or sorcery whose whole program is such a search, exactly as the spell reader reads it.</summary>
    internal static bool SupportsSpell(CardDefinition definition, ICardAbility ability) =>
        ability is ActivatedAbility { Targets.Count: 0, Effects: [EntryLibrarySearchEffect { ForSpell: true } search] }
        && SpellInterpreter.LibrarySearchOf(definition) is { } again && again.Id == search.Id;
}
