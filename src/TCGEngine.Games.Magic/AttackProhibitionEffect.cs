// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Which players a printed prohibition names.</summary>
public enum AttackProhibitionScope
{
    /// <summary>The controller of the Aura itself - "can't attack you".</summary>
    AuraController,

    /// <summary>The Aura's controller and the planeswalkers they control - "you or planeswalkers you control".</summary>
    AuraControllerAndTheirWalkers,

    /// <summary>Nobody: the creature cannot attack at all - "can't attack or block".</summary>
    Nobody,

    /// <summary>Its own controller - "can't attack you or planeswalkers you control" read from the host's side.</summary>
    HostController,
}

/// <summary>
/// "Enchanted creature can't attack you or planeswalkers you control" - 11 sentences in the 82 decks.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is a rule about declaring an attack, not a stat.</b> "Charm", "Ancient Seal", "Soul
/// Prison" and four others in the corpus print the same sentence, and none of it is visible in a
/// power or a keyword: the creature is otherwise a perfectly ordinary creature that cannot declare an
/// attack at a particular seat. Reading it as a stat would give a card that fights normally, and the
/// player who cast it would never learn why their creature sat at home.
/// </para>
/// <para>
/// <b>Checked where the choice is made, not where the card is.</b> The rule lives in
/// <c>ValidateAttack</c> - the step where an attacker is named and a defender is chosen. Rejecting
/// there is what makes it a rule; resolving it later, when the attack is already declared, would
/// leave the combat state containing an attack the rules never allowed.
/// </para>
/// <para>
/// <b>"You" is the Aura's controller, not the reader's.</b> This is the trap in all 11: the
/// prohibition is written from the Aura's point of view and the Aura is the permanent, so "you" is
/// whoever controls the Aura. Read as the host's controller it would invert - the card would forbid
/// its own controller from attacking with the very creature it buffs, which is a card nobody owns
/// twice.
/// </para>
/// <para>
/// <b>Planeswalkers are included, and that is half the sentence.</b> "can't attack you or
/// planeswalkers you control" names two kinds of thing; a reader that stops at "you" reads a card
/// that can still attack a planeswalker, and in a Commander game where the walker is usually the
/// real threat that is the whole of the card's use.
/// </para>
/// <para>
/// <b>Refused rather than partial.</b> "can't attack or block" also takes away blocking, and
/// blocking is a different declaration with a different validator; a reader that took the attack half
/// and dropped the block half would produce a creature that can be attacked but cannot attack back.
/// Both halves are named in the tests, and only the pair is read.
/// </para>
/// </remarks>
public sealed class AttackProhibitionEffect : EffectComponent
{
    private AttackProhibitionEffect(AttackProhibitionScope scope)
    {
        Scope = scope;
    }

    /// <summary>Who the sentence names.</summary>
    public AttackProhibitionScope Scope { get; }

    /// <summary>True when the sentence also takes away blocking, which is a separate declaration.</summary>
    public bool AlsoBlocks { get; private init; }

    /// <summary>Whether a creature with this prohibition may attack a given seat.</summary>
    /// <remarks>Compatibility helper for isolated source queries; real declaration validation uses the source-bound overload.</remarks>
    public bool MayAttack(CardInstanceId attacker, PlayerId seat, MatchState state)
    {
        if (Scope == AttackProhibitionScope.Nobody)
            return false;

        // "You" ist der Controller der Aura, nicht der Gast. Die Aura ist das Permanent, und
        // der Satz steht in ihrem Text - er wird aus ihrer Sicht geschrieben.
        //
        // Ueber AttachedAuraBonus.AttachedTo statt ueber AttachedTo direkt, weil das die einzige
        // Stelle ist, die entscheidet, welche Aura ueberhaupt an einem Permanent haengt. Eine
        // Aura, die im Exil ist, deren Gast gestorben ist oder die im Vorarlag liegt, ist dort nicht
        // enthalten - und eine Regel, die sie trotzdem anwenden wuerde, benutzt eine Karte, die
        // nicht auf dem Feld ist.
        var aura = AttachedAuraBonus.AttachedTo(state, attacker).FirstOrDefault();

        if (aura is null)
            return true;

        return MayAttackWithSource(attacker, seat, state, aura);
    }

    /// <summary>Evaluates the rule against its actual live source, not an unrelated earlier attachment.</summary>
    public bool MayAttack(CardInstanceId attacker, PlayerId seat, MatchState state, CardInstanceId source)
    {
        var aura = state.Cards.TryGet(source);
        if (aura is not { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false } || aura.AttachedTo != attacker)
            return true;
        return MayAttackWithSource(attacker, seat, state, aura);
    }

    private bool MayAttackWithSource(CardInstanceId attacker, PlayerId seat, MatchState state, CardInstance aura) => Scope switch
    {
        AttackProhibitionScope.Nobody => false,
        AttackProhibitionScope.AuraController or AttackProhibitionScope.AuraControllerAndTheirWalkers => seat != aura.Controller,
        AttackProhibitionScope.HostController => seat != state.Cards.Get(attacker).Controller,
        _ => true,
    };

    /// <summary>Whether a creature with this prohibition may block at all.</summary>
    public bool MayBlock => !AlsoBlocks;

    // Only a whole-text validated attack-only Aura uses this; no block or activation restriction is added.
    internal static AttackProhibitionEffect ForbidAllAttacks() => new(AttackProhibitionScope.Nobody);

    /// <summary>
    /// Stable identity, so a snapshot or a replay can tell one prohibition from another.
    /// </summary>
    /// <remarks>
    /// Part of <see cref="IEffect"/> even though it never resolves. It is a standing rule, and a
    /// rule that only exists while something is resolving it is not a rule - it would be gone the
    /// moment the Aura finished being played, which is exactly when it is supposed to start working.
    /// </remarks>
    public override string Id => $"attack_prohibition:{Scope}{(AlsoBlocks ? "+block" : string.Empty)}";

    /// <summary>
    /// Whether the sentence carries one of the printed prohibitions this reader answers.
    /// </summary>
    /// <remarks>
    /// Searches the whole clause, not just its first word, because the prohibition moves: it is at
    /// the front when the sentence is nothing but the rule, and at the end after a stat and a
    /// keyword. Both forms are printed, and only the front position is the obvious one.
    /// </remarks>
    private static bool EnthaeltVerbot(string rest) =>
        rest.Contains("can't attack", StringComparison.OrdinalIgnoreCase)
        || rest.Contains("cannot attack", StringComparison.OrdinalIgnoreCase)
        || rest.Contains("can't be blocked", StringComparison.OrdinalIgnoreCase)
        || rest.Contains("is goaded", StringComparison.OrdinalIgnoreCase);

    /// <summary>The sentence this reads, for logs and card views.</summary>
    public override string Describe() => Scope switch
    {
        AttackProhibitionScope.Nobody => AlsoBlocks
            ? "can't attack or block"
            : "can't attack",
        AttackProhibitionScope.HostController => "can't attack its controller",
        _ => AlsoBlocks
            ? "can't attack you or block"
            : "can't attack you or planeswalkers you control",
    };

    /// <summary>Nothing to do: the rule holds while the Aura is attached and is read from the board (CR 611.3a).</summary>
    public override void Resolve(EffectContext ctx) { }

    /// <summary>
    /// Reads a printed "Enchanted creature can't ..." sentence, or null when it is not one this
    /// reader answers.
    /// </summary>
    /// <param name="sentence">The printed sentence, starting at "Enchanted creature".</param>
    public static AttackProhibitionEffect? Read(string sentence)
    {
        var text = sentence.Trim().TrimEnd('.').Trim();

        if (!text.StartsWith("Enchanted creature", StringComparison.OrdinalIgnoreCase))
            return null;

        var rest = text["Enchanted creature".Length..].Trim();

        // "Enchanted creature can't attack you" - das Verbot steht DIREKT nach dem Subjekt.
        //
        // "Enchanted creature gets +2/+2, has intimidate, and can't attack you" - hier steht es
        // am ENDE, nachdem eine Zahl und ein Schluesselwort dazwischenlagen. Nur auf "can't" am
        // Anfang zu pruefen las die zweite Form nicht: rest beginnt mit "gets", die Bedingung
        // schlug fehl, und die Karte bekam KEIN Verbot - mit ihrem +2/+2, also eine Aura, die
        // bufft und kaempft. Der Test muss die Form suchen, in der das Verbot wirklich steht.
        if (!EnthaeltVerbot(rest))
            return null;

        // Bedingte Verboete werden nicht gelesen. "Otherwise, it can't attack or block" gilt nur,
        // wenn die Bedingung NICHT zutrifft - und sie zu uebernehmen, ohne die Bedingung zu lesen,
        // wuerde sie an allen Tagen wahr machen. Ein Verbot, das immer gilt, ist ein Verbot, das
        // die Karte toetet, und der Spieler sieht keinen Grund dafuer.
        if (rest.Contains("otherwise", StringComparison.OrdinalIgnoreCase)
            || rest.Contains("as long as", StringComparison.OrdinalIgnoreCase)
            || rest.Contains("while", StringComparison.OrdinalIgnoreCase)
            // A payable or state-dependent exception is not an unconditional prohibition.
            || rest.Contains("unless", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        // "can't attack or block" - beide Haelften. Nur die Angriffshaelfte zu lesen waere eine
        // Karte, die angegriffen werden kann und nicht zurueckschlagen, und das ist keine
        // Vereinfachung, das ist eine andere Karte.
        var auchBlock = rest.Contains("or block", StringComparison.OrdinalIgnoreCase);
        // "or block" heisst: die Regel nimmt das Blocken mit weg. "or a planeswalker" heisst es
        // nicht - das ist ein zweites Ziel, und der Unterschied entscheidet, ob die Karte eine
        // Blockregel traegt.
        var nurAngriff = !rest.Contains("or block", StringComparison.OrdinalIgnoreCase);

        if (rest.Contains("can't attack or block", StringComparison.OrdinalIgnoreCase))
        {
            return new AttackProhibitionEffect(AttackProhibitionScope.Nobody) { AlsoBlocks = true };
        }

        if (rest.Contains("can't be blocked", StringComparison.OrdinalIgnoreCase))
        {
            // Das ist kein Angriffsverbot, sondern eine Blockverhinderung - eine andere Regel mit
            // einem anderen Validator. Hier verweigert, weil eine Karte, die sich fuer
            // unverwundbar ausgibt und trotzdem geblockt werden kann, sichtbar falsch ist.
            return null;
        }

        // "can't attack you or planeswalkers you control" und "can't attack you" und
        // "can't attack a player other than you" - alle mit "you" als Aura-Controller.
        // "a planeswalker you control" UND "planeswalkers you control" - beide Druckformen stehen
        // im Katalog, und nur die zweite zu kennen heisst, die Haelfte der Karten nicht zu lesen.
        if (nurAngriff
            && (rest.Contains("can't attack you", StringComparison.OrdinalIgnoreCase)
                || rest.Contains("can't attack a planeswalker", StringComparison.OrdinalIgnoreCase)
                || rest.Contains("can't attack you or planeswalkers", StringComparison.OrdinalIgnoreCase)))
        {
            return new AttackProhibitionEffect(AttackProhibitionScope.AuraControllerAndTheirWalkers)
            {
                AlsoBlocks = auchBlock,
            };
        }

        return null;
    }
}
