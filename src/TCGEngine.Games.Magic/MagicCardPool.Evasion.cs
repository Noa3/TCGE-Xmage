// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicCardPool
{
    private readonly HashSet<string> _incompleteImportedEvasionText = new(StringComparer.Ordinal);
    private static readonly Regex LandwalkText = new(
        @"\b(?:plainswalk|islandwalk|swampwalk|mountainwalk|forestwalk|landwalk)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // These are whole observed keyword fields, not a license to discard arbitrary reminder/tail text.
    private static readonly HashSet<string> CompleteEvasionFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "Shadow", "Horsemanship", "Skulk", "Haste", "Lifelink", "Deathtouch", "Flying",
        "Plainswalk", "Islandwalk", "Swampwalk", "Mountainwalk", "Forestwalk",
        "Swampwalk (This creature is unblockable as long as defending player controls a Swamp.)",
        "Swampwalk (This creature can't be blocked as long as defending player controls a Swamp.)",
        "Forestwalk (This creature is unblockable as long as defending player controls a Forest.)",
        "Forestwalk (This creature can't be blocked as long as defending player controls a Forest.)",
        "Mountainwalk (This creature is unblockable as long as defending player controls a Mountain.)",
        "Mountainwalk (This creature can't be blocked as long as defending player controls a Mountain.)",
        "Islandwalk (This creature is unblockable as long as defending player controls an Island.)",
        "Shadow (This creature can block or be blocked by only creatures with shadow.)",
        "Shadow (This creature can block or be blocked by only creatures with shadow)",
        "Horsemanship (This creature can't be blocked except by creatures with horsemanship.)",
        "Skulk (This creature can't be blocked by creatures with greater power.)",
        "Skulk (This creature can't be blocked by creature with greater power.)",
        // This observed catalogue reminder is erroneous; preserve it, but execute the keyword's CR 702.118b.
        "Skulk (This creature can't be blocked except by creatures with greater power.)",
        "Lifelink (Damage dealt by this creature also causes you to gain that much life.)",
        "Deathtouch (Any amount of damage this deals to a creature is enough to destroy it.)",
    };

    // Keywords the rules already honour, so sharing a field with an evasion keyword drops nothing. Only the plain word or the
    // word plus its own parenthesised reminder counts; "legendary landwalk" and every other tail stay vetoed.
    private static readonly HashSet<string> HonouredCompanions = new(StringComparer.OrdinalIgnoreCase)
    {
        "Trample", "Vigilance", "First strike", "Double strike", "Reach", "Menace", "Defender", "Indestructible", "Hexproof", "Shroud",
    };
    private static readonly Regex CompanionWithReminder = new(@"^(?<word>[A-Za-z ]+?)(?: \(This creature [^()]*\))?$", RegexOptions.CultureInvariant);
    private static readonly Regex ProtectionFromColour = new(@"^Protection from (?:white|blue|black|red|green)(?: \(This creature [^()]*\))?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // Reminder text has no rules meaning, but a parenthesis can also hide real rules text ("Swampwalk (Draw a card.)"), so
    // only one "(This creature ...)" reminder at the very end of the field is dropped. Anything after it still fails.
    private static readonly Regex TrailingReminder = new(@"\s*\(This creature [^()]*\)\s*$", RegexOptions.CultureInvariant);
    private static string StripTrailingReminder(string field) => TrailingReminder.Replace(field.Trim(), string.Empty, 1);

    private static bool IsCompleteEvasionPart(string part) => CompleteEvasionFields.Contains(part)
        || ProtectionFromColour.IsMatch(part)
        || CompanionWithReminder.Match(part) is { Success: true } plain && HonouredCompanions.Contains(plain.Groups["word"].Value);

    private static readonly Regex EvasionWord = new(@"\b(?:plainswalk|islandwalk|swampwalk|mountainwalk|forestwalk|landwalk|shadow|horsemanship|skulk)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // A field that names no evasion keyword is judged by the ordinary line readers and gates; a field that does must be a
    // complete keyword list, or a group static whose granted keywords the board-wide grant path honours ("Other Elf
    // creatures get +1/+1 and have forestwalk.").
    private static bool IsEvasionOnlyField(string field) =>
        StripTrailingReminder(field).Split(["; ", ", ", " and "], StringSplitOptions.None).All(part => IsCompleteEvasionPart(part.Trim()));

    // "{B}: ~ gains swampwalk until end of turn." / "~ gains forestwalk until your next upkeep."
    // read whole: a turn-bound grant, which blocking sees (HasBlockingKeyword).
    private static readonly Regex TurnBoundEvasionGrant = new(
        @"\bgains? (?:(?:plainswalk|islandwalk|swampwalk|mountainwalk|forestwalk|shadow|horsemanship|skulk|fear|intimidate|menace|flying|trample|haste|first strike|vigilance|lifelink|deathtouch|reach)(?:, | and |, and )?)+ until (?:end of turn|your next upkeep)\.\z",
        RegexOptions.CultureInvariant);

    private static StaticCreatureGrants.Program? EvasionGrant(string field, string name)
    {
        var text = AbilityWords.Strip(StripTrailingReminder(field).Trim());
        return StaticCreatureGrants.Read(text, name)
            ?? (name.Length > 0 ? StaticCreatureGrants.ReadSelf(text, name) ?? StaticCreatureGrants.ReadConditionalGroup(text, name) : null);
    }

    // Only when the interpreter read every line of the card.
    private static bool IsCompleteEvasionField(string field, string name = "") =>
        !EvasionWord.IsMatch(field)
        // "Creatures without flying or islandwalk can't attack.": the keyword is the attack permission KeywordAttackGate checks.
        || KeywordAttackGate.IsLine(field)
        || TurnBoundEvasionGrant.IsMatch(StripTrailingReminder(field).Trim())
        || StripTrailingReminder(field).Split(["; ", ", ", " and "], StringSplitOptions.None).All(part => IsCompleteEvasionPart(part.Trim()))
        || EvasionGrant(field, name) is { } grant
            && grant.Keywords.Any(keyword => EvasionWord.IsMatch(keyword));

    internal void RecordImportedEvasionAvailability(CardDefinition definition, int unreadLines = int.MaxValue)
    {
        var hasEvasion = definition.HasKeyword(MagicKeywords.Shadow)
            || definition.HasKeyword(MagicKeywords.Horsemanship) || definition.HasKeyword(MagicKeywords.Skulk)
            || definition.HasKeyword(MagicKeywords.Plainswalk) || definition.HasKeyword(MagicKeywords.Islandwalk)
            || definition.HasKeyword(MagicKeywords.Swampwalk) || definition.HasKeyword(MagicKeywords.Mountainwalk)
            || definition.HasKeyword(MagicKeywords.Forestwalk)
            // Own unread variants too: e.g. Flying must not authorize dropping snow/nonbasic landwalk.
            || LandwalkText.IsMatch(definition.OracleText);
        if (!hasEvasion)
        {
            _incompleteImportedEvasionText.Remove(definition.Id);
            return;
        }
        // A complete finite creation program may give landwalk to its token, not its source.
        var complete = ImportedTextCoverage.AcceptFixedEntryToken(this, definition)
            || SpellProgramGrantsEvasion(definition)
            || BurrowingRecipe.Accept(this, definition)
            || ImportedTextCoverage.AcceptAlphaSubtypeLandwalk(this, definition)
            || definition.Name == EntryBounceRecipe.SunCe && ImportedTextCoverage.AcceptEntryBounce(this, definition)
            || PrintedCannotBlockCreatures.KnowsCompanion(definition.Name)
                && ImportedTextCoverage.AcceptPrintedCannotBlockCreature(this, definition)
            || ImportedTextCoverage.AcceptRishadanDockhand(this, definition)
            // A GenericAura grants its evasion keywords to its host through the attachment queries (HasBlockingKeyword).
            || unreadLines == 0 && GenericAura.Of(definition) is { } aura && aura.Keywords.Any(GenericAura.Evasion.Contains)
            || IslandSanctuaryStatics.Accept(this, definition)
            || unreadLines == 0 && definition.OracleText.Split('$').Any(field => BlockPermissionStatics.IsLine(definition.Name, field))
            // Text-changing spells name landwalk words only as examples to substitute (Magical Hack,
            // Mind Bend, Whim of Volrath).
            || unreadLines == 0 && definition.OracleText.Contains("Change the text of target", StringComparison.Ordinal)
            // A modal spell whose every mode reads executes the evasion word inside its own mode program
            // (Funeral Charm's swampwalk mode, Piracy Charm's islandwalk mode).
            || unreadLines == 0 && ModalSpells.IsModalSpell(definition)
                && ModalSpells.ReadModes(definition, new MagicMana.ManaCost(0, Array.Empty<MagicColors>())) is not null
            // Chasm Skulker's islandwalk word belongs to its registered Squid token, not to itself.
            || unreadLines == 0 && ChasmSkulkerTriggers.TokenOf(definition) is not null
            || (definition.HasType(MagicCardTypes.Creature)
                    || unreadLines == 0 && definition.OracleText.Split('$').Any(field => EvasionGrant(field, definition.Name) is { } grant
                        && grant.Keywords.Any(keyword => EvasionWord.IsMatch(keyword))))
                && definition.OracleText.Split('$').Where(field => field.Trim().Length > 0)
                    .All(field => unreadLines == 0 ? IsCompleteEvasionField(field, definition.Name) : IsEvasionOnlyField(field));
        if (!complete) _incompleteImportedEvasionText.Add(definition.Id);
        else _incompleteImportedEvasionText.Remove(definition.Id);
    }

    private bool SpellProgramGrantsEvasion(CardDefinition definition)
    {
        if (SpellEntryOf(definition.Id) is not ActivatedAbility spell) return false;
        foreach (var effect in spell.Effects)
        {
            if (effect is GrantKeywordUntilEndOfTurnEffect grant
                && grant.Keywords.Any(keyword => EvasionWord.IsMatch(keyword))) return true;
            if (effect is SubjectGroupEffect { Kind: SubjectGroup.Kind.Keyword, Keyword: { } keyword }
                && EvasionWord.IsMatch(keyword)) return true;
            if (effect is CreateTokenEffect token
                && token.TokenDefinitionId.Split(':').FirstOrDefault(part => part.StartsWith("keywords-", StringComparison.Ordinal)) is { } keywords
                && EvasionWord.IsMatch(keywords.Replace('-', ' '))) return true;
        }
        return false;
    }

    internal bool HasUnavailableImportedEvasionText(CardDefinition definition) =>
        _incompleteImportedEvasionText.Contains(definition.Id)
        || (_inherited?.HasUnavailableImportedEvasionText(definition) ?? false);
}
