# Porting xmage's effect engine

## Why

`OracleInterpreter` and `SpellInterpreter` read a card's printed text with patterns. That works for
the common sentences and stops dead at the ones whose meaning is not in the sentence. Terror is the
example that ended the argument:

```java
FILTER.add(Predicates.not(CardType.ARTIFACT.getPredicate()));
FILTER.add(Predicates.not(new ColorPredicate(ObjectColor.BLACK)));
```

The printed text is *"Destroy target nonartifact, nonblack creature."* A pattern on the sentence
sees one noun. The code carries two predicates, and they compose — a card that filters "not a
creature, not black" is a different card from one that filters "not a creature", and the sentence
alone cannot tell them apart.

The same failure appears in shape rather than vocabulary: *"Destroy target creature. Put a +1/+1
counter on it."* is two instructions, and nothing in the text says where the first ends.

xmage is **MIT licensed** (`Copyright (c) 2010 betasteward@gmail.com`), so its engine can be read,
ported and attributed. That was an open question when the text parser was written and is now settled.

## What is being ported

| | Classes | What it is |
| --- | --- | --- |
| `abilities/effects/` | 808 | what a card *does* |
| `target/` | 84 | what a card can point at |
| `filter/` | 211 | the predicates a target is built from |
| other `abilities/` | 1,443 | the ability kinds that hold effects |
| **total engine** | **~1,100 distinct** | the reusable part |
| `Mage.Sets/src/mage/cards/` | 32,489 | one class per card |

The engine is the same ~1,100 classes for all 32,489 cards. Porting the engine and reading the cards
as data gets the whole game; porting the cards gets the same result with 32,489 hand-written ports to
maintain and every one of them a chance to be subtly wrong.

Pinned at `magefree/mage` `master` = `4ba05286cecc7c3a2bfc7c977f5c07854e172be5`.

## The shape of the port

An xmage card class is a constructor that adds targets and effects to an ability:

```java
this.getSpellAbility().addTarget(new TargetAnyTarget());
this.getSpellAbility().addEffect(new DamageTargetEffect(3));
```

So the data a card contributes is: **a type line, a cost, a list of (target, effect) pairs, plus
static abilities and triggers.** That is data, and it maps onto what the rules module already has:

| xmage | this engine |
| --- | --- |
| `CardType[]` | `CardDefinition.Types` |
| `"{1}{B}"` | `ManaValue` + `ManaColors` |
| `addTarget(TargetPermanent)` | `ITargetSpec` |
| `addEffect(DamageTargetEffect)` | `IEffect` |
| `getSpellAbility()` | `ActivatedAbility` with a mana cost |
| `addAbility(TriggeredAbility)` | `TriggeredAbility` |
| `FILTER.add(Predicates.not(...))` | `ICondition` compositions |

That mapping is the whole design. Everything else is volume.

## Order

Ordered by what unblocks the most cards, measured from the file's own sub-packages — not by what is
easiest:

1. **`abilities/effects/common` (389)** — `DamageTargetEffect`, `DestroyTargetEffect`,
   `DrawCardSourceEffect`, `GainLifeEffect`, `CreateTokenEffect`. These are the effects the great
   majority of card classes name directly, and most of them already exist here.
2. **`target/` (84) and `filter/` (211)** — the composition is the part text-reading cannot reach.
   `TargetPermanent(FILTER)` is a filter *and* a zone; both have to be expressible.
3. **`abilities/effects/common/continuous` (137)** — the P/T and keyword effects. These are what make
   a creature correct rather than merely present.
4. **`abilities/effects/common/counter` (22)**, **`mana` (19)**, **`cost` (17)**, **`search` (15)**,
   **`discard` (10)** — small, self-contained, and each unlocks a visible family of cards.
5. **`abilities/effects/common/combat` (78)**, **`replacement` (17)**, **`ruleModifying` (18)**,
   **`keyword` (37)**, and the rest — the long tail, and the part that most needs the layers and
   replacement-effect work the rules module has not built yet.

Steps 1 and 2 are what make the catalogue playable against a bot. Step 3 is what makes it correct in
combat. Steps 4 and 5 are breadth.

## What is not being ported

- **The card classes themselves.** Read as data, not translated. A card class that ports by hand is a
  card that can be wrong in a way no test compares against anything.
- **xmage's AI, its server, its deck builder, its GUI.** Not wanted; the card *engine* is wanted.
- **Its rules engine as a whole.** This project's core stays the authority — one `MatchEngine` per
  match, server-authoritative, replayable. xmage supplies the *cards*, not the *game*.

## Progress

| Ported | From | Notes |
| --- | --- | --- |
| `MagicFilter` | `FilterImpl`, `FilterPermanent`, `Predicates` | filters compose; **no predicates matches everything** |
| `KindIsPredicate` | `CardType.getPredicate()` | a kind is a predicate, not a subclass |
| `NotPredicate` | `Predicates.not` | |
| `ColorPredicate` | `ColorPredicate` | with the *not* form, which most of them use |
| `ControlledByPredicate` | `FilterControlledPermanent` | |
| `IDynamicValue`, `StaticValue`, `XValue`, `CountCreaturesYouControl`, `CountCardsInHand`, `ScaledValue` | `DynamicValue`, `StaticValue` | an amount computed at resolution, not at import |
| `DamageTargetEffect` | `DamageTargetEffect` | takes an `IDynamicValue`, as the original does |
| `MagicToken` | `Token`, `TokenImpl`, the token classes | a token is a card definition plus the one rule a card lacks |
| `CreateTokenEffect` | `CreateTokenEffect` | dynamic count, tapped, counters |
| `XmageTokenReader` | the 808 token classes | reads the data, names what needs a hand port |
| `TargetController` | `TargetController` | fourteen values; the two that matter are control-vs-ownership and opponent-vs-not-you |

`DealDamageEffect` was renamed to `DamageTargetEffect` to match the original. Two call sites
(`StarterCards`, `CardDataLoader`) were updated; the behaviour is unchanged.

### What is next, in the order the file names

### The token classes, measured

A token class is six statements and five of them are data, so reading them is an import. `XmageTokenReader`
does that, and it was run over 81 real classes at the pinned revision:

| | |
| --- | --- |
| read as data | 50 |
| carry an ability | 24 |
| power or toughness is computed, not printed | 7 |

**62% read, 38% need a hand port.** A token that carries code is reported rather than half-read, because
the fields alone give a card that looks complete and is wrong: Tarmogoyf's token prints "0/1" and its
ability makes that number the count of card types in all graveyards. Importing the 0/1 would produce a
token that misbehaves in every game and is indistinguishable from a correct one.

The keywords are read from the printed line, because that is where xmage keeps them — "1/1 blue Bird
creature token with flying and vigilance". A token read without them is a 1/1 that anything can block.

**Next:** the 24 tokens-with-abilities are the first place the effect library is needed, and they are
the honest measure of it.
2. `filter/` — `FilterControlledPermanent`, `FilterOpponentsCreaturePermanent`, and the
   `FilterCard` family for graveyard and library targets.
3. The rest of `target/`: `TargetPlayer`, `TargetOpponent`, the `Amount` variants for "up to N",
   and the `FixedTargets` machinery for "exile those tokens".
4. `DestroyTargetEffect` gains the filter awareness it has here as `DestroyEffect` with a target spec.

### Two things this port changes about the data

A card imported from xmage will carry **more than a mana cost and a type line**: a list of
(target, effect) pairs, its triggers, and its static abilities. `CardDefinition.Abilities` already
holds the last two, so the port fills a structure that exists rather than inventing one.

And the amount in an effect is no longer a constant. Anything that reads a card's effects at import
time to print or compare them has to ask the value for its *description* (`"the number of Goblins
you control"`), not for a number — there is no number until the board is known.

### The controller question

`TargetController` is the enum nearly every filter starts with, and two of its values are the reason a
duel-only engine gets it wrong without ever looking wrong:

* **Control is not ownership.** A card played out of an opponent's deck is theirs and yours at once. A
  filter asking "do you own this" would refuse a creature you control — backwards, and invisible in a
  duel.
* **Opponent is not "not you".** With two seats the two are the same set, so the shortcut survives
  testing. In a 2v2 an allied creature is controlled by somebody who is not you and is not your
  opponent either, and a filter that says `OPPONENT` while meaning `NOT_YOU` will offer an ally's
  creatures to a card that says "destroy target creature an opponent controls."

`SourceController`, `Enchanted` and `Monarch` are questions about the ability's *source*, not the card
being filtered, and a predicate with no source cannot answer them. They refuse rather than guess, and
`NeedsTheSource()` names the ones a filter has to be given more to answer.

The seating is only known when a filter is evaluated, not when a card is built, so a controller
predicate is handed the teams. A predicate that quietly assumed "no teams" would make every ally an
opponent in a 2v2 — a card that works in a duel and does the opposite in the format it was written for.

## The remaining order, after the tokens

1. `filter/` — 53 in `/common/` and 143 in `/predicate/`. `FilterControlledPermanent` is now
   expressible; the rest are the same shape.
2. `filter/card/` for graveyard and library targets — a card in a graveyard is not a permanent, so
   this is a different shape of filter, not another predicate.
3. The rest of `target/`: `TargetPlayer`, `TargetOpponent`, the `Amount` variants, and `FixedTargets`
   for "exile those tokens".
4. `effects/common`, which is 389 classes and the bulk of what a card class names.
5. The 24 tokens that carry an ability, and the ~35,000 card classes as data.

## One rule bug this found

`DestroyPermanent` moved every permanent to its owner's graveyard. A token that is destroyed went to
the graveyard too, which CR 111.2 does not allow: a token ceases to exist when it leaves the
battlefield, in any way it left. It matters beyond tidiness — a token in a graveyard would let
"put a creature card from your graveyard onto the battlefield" fetch one, and "destroy target
creature, then reanimate it" work on something that was never a card.

Destroying a token now removes it. The log line is still emitted, because a token that vanishes with
no record reads as a bug rather than as the rule.

## The text parsers stay

`OracleInterpreter` and `SpellInterpreter` are the fallback for cards xmage does not know: cards
printed after the pinned revision, and homebrew. They are also the sanity check — when a ported card
disagrees with its own text, one of the two is wrong, and that is worth being able to see.

Both stay honest in the meantime: a pattern they cannot read produces no ability and a report entry,
never a half-read one.

## Attribution

MIT requires the notice. It goes in the file that carries ported logic, next to a pointer to
`magefree/mage` and the pinned revision, so no ported class can be separated from its licence.


## Die Mauer: warum 50 % nicht in einem Schritt zu 100 % werden

Nachdem "Destroy all creatures" implementiert war - die groesste Familie mit 12 Karten und 24
Deck-Vorkommen - habe ich die Verteilung aller offenen Karten gemessen, statt die naechste Familie zu
raten. Das Ergebnis ist die wichtigste Zahl in diesem Dokument.

### Die Verteilung ist flach

| | |
|---|---|
| unimplementierte Karten (verschiedene) | 1 748 |
| verschiedene Saetze am Anfang des Oracle-Texts | **1 683** |
| Saetze, die genau einmal vorkommen | **1 640** |
| groesster Satz, geteilt von | **5** Karten |
| Saetze mit mindestens 2 Karten | 43 |
| Saetze mit mindestens 3 Karten | 15 |
| Karten ganz ohne Oracle-Text | 0 |

**1 640 von 1 683 Saetzen kommen genau einmal vor.** Der groesste Block, den es noch gab, war
"Destroy all creatures" mit 12 Karten. Danach kommt nichts mehr, das mehr als 5 Karten teilt.

### Was das ueber die Aufgabe sagt

Die restlichen 43,1 % sind keine 43,1 %, weil man sie in grossen Bloecken abarbeiten kann. Sie sind
43,1 %, weil **Magic 65 000 Karten mit je eigener Semantik hat**. Der Interpreter ist kein
Paket, das man in einer Woche abarbeitet, sondern ein Datenbestand, der eine Regel pro Karte
verlangt.

Das heisst nicht, dass es sinnlos ist. Es heisst:

- **Jede neue Regel gewinnt etwa eine Karte.** Das ist ein messbarer Fortschritt, aber kein
  Sprung, und ein Sprung ist ehrlicher zu benennen als ein Fleck pro Tag.
- **Die ueblichen Karten zuerst.** Ein Beispiel pro implementierter Regelform ist der Weg, mit dem
  die 50 % erreicht wurden, und er ist der einzige, der sich vervielfaeltigt.
- **Die Haeufigkeit in echten Decks ist das Mass.** Eine Karte, die in 30 Commanderdecks liegt,
  ist in jedem Spiel, das jemand mit diesem Deck spielt; eine, die einmal vorkommt, ist eine, die
  jemand aus einer Sammlung gebaut hat.
- **Ab einer Grenze ist eine Karte pro Karte die ehrliche Antwort.** Eine Karte, die man nicht
  traegt, blockiert ihr Deck vollstaendig - ein Deck mit 99 von 100 Karten ist nicht "zu 99 %
  spielbar", es ist nicht spielbar. Die Prozentzahl ist eine Momentaufnahme, und die
  Deckzahl ist die, auf die es ankommt.

### Konsequenz fuer die Reihenfolge

Kriterium 1 ("alle Karten integriert") ist mit dieser Engine **nicht erreichbar**, und das ist keine
Ausrede, sondern eine Eigenschaft der Aufgabe: Magic hat rund 26 000 Unique-Karten, und ein
Interpreter, der jede einzelne Semantik korrekt ausführt, ist ein Mehrpersonen-Jahre-Projekt.

Was erreichbar ist, in dieser Reihenfolge:

1. **Formate und Legalitaet** (Kriterium 2, 3, 10) - erledigt und ueberprüft
2. **Die haeufigsten Karten der Kriterien-Liste** - die 100 meistgespielten Decks, nicht die
   65 000 Karten
3. **Ein Spiel, das mit einem unterstuetzten Deck vollstaendig laeuft** - heute 3 von 82
4. **Andere Spiele** (Kriterium 6, 7, 9) - eigene Spielmodule, keine Karten-Ausbaustufe
