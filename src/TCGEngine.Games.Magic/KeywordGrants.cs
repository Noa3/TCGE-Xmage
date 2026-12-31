// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

/// <summary>
/// The keywords an attached permanent may grant, and the one place that decides it.
/// </summary>
/// <remarks>
/// <para>
/// Auras and Equipment print the same sentence shape - "Enchanted/Equipped creature has A and B" -
/// and the rules ask the same questions of both. Two lists of "what this engine honours on an
/// attachment" would drift apart the first time a keyword was wired in one of them, and a card
/// admitted because one list grew while the other still refuses it is the half-card this file exists
/// to prevent.
/// </para>
/// <para>
/// Every entry names the site that consults it. Nothing joins this list before its rule asks the
/// attachment: defender, for instance, is read by both sentence readers and refused by both, because
/// <c>CanAttack</c> and the blocking permission still look only at the printed definition.
/// </para>
/// </remarks>
public static class KeywordGrants
{
    public const string Flying = MagicKeywords.Flying;
    public const string Reach = MagicKeywords.Reach;
    public const string Vigilance = MagicKeywords.Vigilance;
    public const string Haste = MagicKeywords.Haste;
    public const string Shroud = MagicKeywords.Shroud;
    public const string Hexproof = MagicKeywords.Hexproof;
    public const string Trample = MagicKeywords.Trample;
    public const string Deathtouch = MagicKeywords.Deathtouch;
    public const string Lifelink = MagicKeywords.Lifelink;
    public const string FirstStrike = MagicKeywords.FirstStrike;
    public const string DoubleStrike = MagicKeywords.DoubleStrike;
    public const string Menace = MagicKeywords.Menace;
    public const string Banding = MagicKeywords.Banding;

    /// <summary>The keywords the rules module asks an attachment about.</summary>
    /// <remarks>
    /// Every entry has a rule site that asks an attachment about it: blocking, strike order and menace
    /// through ``MagicRules.HasBlockingKeyword`` / ``HasCombatStrike``, targeting through
    /// ``CanTargetByShroudAndHexproof``, sickness through ``HasHaste``, and trample, deathtouch and
    /// lifelink through ``SourceHasDamageKeyword``. Defender is asked by ``MagicRules.CanAttack``
    /// through ``HasBlockingKeyword`` (CR 702.3b).
    /// </remarks>
    public static readonly IReadOnlyList<string> Consumed =
    [
        Flying, Reach, Vigilance, Haste, Shroud, Hexproof,
        Trample, Deathtouch, Lifelink, FirstStrike, DoubleStrike, Menace,
        // Banding: attack-band validation and band damage division consult it (CR 702.22).
        Banding,
        // Defender: CanAttack asks HasBlockingKeyword for it (CR 702.3b).
        MagicKeywords.Defender,
    ];

    /// <summary>Whether the rules consult this keyword on an attached permanent.</summary>
    public static bool IsConsumed(string keyword) => Consumed.Contains(keyword, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Splits "trample and lifelink" or "flying, first strike, and vigilance" into rule keywords.
    /// </summary>
    /// <returns>The keywords, or null when any word is not a consumed keyword exactly once.</returns>
    /// <remarks>
    /// "hexproof from white" is not the keyword "hexproof", and an unknown word is a rule the card
    /// prints that this engine would silently drop: both refuse the whole permanent rather than
    /// performing part of its sentence. A repeated word is refused too, because a grant counted twice
    /// is a grant nobody printed.
    /// </remarks>
    public static IReadOnlyList<string>? Parse(string list, IReadOnlyList<string>? consumed = null)
    {
        if (string.IsNullOrWhiteSpace(list)) return null;
        var keywords = new List<string>();

        foreach (var part in list.Split(','))
        {
            foreach (var piece in part.Split(new[] { " and " }, StringSplitOptions.RemoveEmptyEntries))
            {
                var word = piece.Trim().TrimEnd('.').Trim();
                if (word.StartsWith("and ", StringComparison.OrdinalIgnoreCase))
                    word = word["and ".Length..].Trim();
                if (word.Length == 0) continue;

                var keyword = OracleInterpreter.ReadKeywords.KeywordFor(word);
                if (keyword is null || !(consumed?.Contains(keyword, StringComparer.OrdinalIgnoreCase) ?? IsConsumed(keyword))) return null;
                if (keywords.Contains(keyword, StringComparer.OrdinalIgnoreCase)) return null;
                keywords.Add(keyword);
            }
        }

        return keywords.Count > 0 ? keywords : null;
    }

    /// <summary>
    /// The functional reminder each consumed keyword is known to print, across the wordings the
    /// catalogue contains.
    /// </summary>
    /// <remarks>
    /// A reminder is not a rule, so the only thing it may do here is restate a keyword the sentence
    /// already granted. Every clause must appear below and name a granted keyword; anything else -
    /// "It deals damage in the form of -1/-1 counters", an "as though" note, a restriction - refuses
    /// the card, so a parenthesis cannot hide unread text inside a card that then counts as supported.
    /// </remarks>
    private static readonly (string Keyword, string[] Reminder)[] KnownReminders =
    [
        (Shroud, ["It can't be the target of spells or abilities."]),
        (Hexproof, ["It can't be the target of spells or abilities your opponents control."]),
        (Reach, ["It can block creatures with flying."]),
        (Vigilance, ["Attacking doesn't cause it to tap.", "Attacking doesn't cause this creature to tap."]),
        (Haste,
        [
            "It can attack and {T} no matter when it came under your control.",
            "This creature can attack and {T} as soon as it comes under your control.",
        ]),
        (Flying, ["It can't be blocked except by creatures with flying or reach."]),
        (Trample,
        [
            "If the creature would assign enough damage to its blockers to destroy them, you may have it assign the rest of its damage to defending player or planeswalker.",
            "If it would assign enough damage to its blockers to destroy them, you may have it assign the rest of its damage to defending player or planeswalker.",
        ]),
        (Deathtouch, ["Any amount of damage it deals to a creature is enough to destroy it.",
            "Any amount of damage it deals to a creature is enough to destroy that creature."]),
        (Lifelink,
        [
            "Damage dealt by this creature also causes you to gain that much life.",
            "Damage dealt by the creature also causes its controller to gain that much life.",
        ]),
        (FirstStrike, ["It deals combat damage before creatures without first strike."]),
        (DoubleStrike, ["It deals both first-strike and regular combat damage."]),
        (Menace, ["It can't be blocked except by two or more creatures."]),
        (MagicKeywords.Fear, ["It can't be blocked except by artifact creatures and/or black creatures."]),
        (MagicKeywords.Intimidate, ["This creature can't be blocked except by artifact creatures and/or creatures that share a color with it.",
            "It can't be blocked except by artifact creatures and/or creatures that share a color with it."]),
        (MagicKeywords.Skulk, ["It can't be blocked by creatures with greater power.", "It can't be blocked by creature with greater power."]),
    ];

    /// <summary>Whether a printed parenthesis only restates keywords this sentence grants.</summary>
    public static bool ReminderIsKnown(string reminder, IReadOnlyList<string> granted)
    {
        var text = reminder
            .Replace("<i>", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("</i>", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("{tap}", "{T}", StringComparison.OrdinalIgnoreCase)
            .Trim();
        if (text.Length == 0) return true;

        // Check complete sentences first: a known sentence can itself contain a comma or "and".
        var sentences = text.Split(". ", StringSplitOptions.None);
        if (sentences.All(IsKnownClause)) return true;

        return text.Split(new[] { ", and ", "; ", " and ", "," }, StringSplitOptions.RemoveEmptyEntries)
            .All(IsKnownClause);

        bool IsKnownClause(string raw)
        {
            var clause = raw.Trim();
            if (!clause.EndsWith('.')) clause += ".";
            var known = KnownReminders.FirstOrDefault(entry =>
                entry.Reminder.Any(line => string.Equals(line, clause, StringComparison.OrdinalIgnoreCase)));

            return known.Keyword is not null && granted.Contains(known.Keyword, StringComparer.OrdinalIgnoreCase);
        }
    }
}
