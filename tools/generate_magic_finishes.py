#!/usr/bin/env python3
# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Build src/TCGEngine.Games.Magic/Data/Finishes.txt: the finishes each printing of the catalogue was offered in.

WHY THIS EXISTS
---------------
A player can pick a foil or an etched copy of a card for a deck, and every player at the table sees that copy with
its effect. A finish only makes sense for a printing that was offered in it: Alpha has no foils, a surge foil exists
only for some Warhammer 40,000 cards. The catalogue (XMage's mtg-cards-data.txt) does not say which, so the deck
editor would have to guess what to offer, and the server would have to trust whatever a deck file claims. This table
says it, for every printing it can tie to Scryfall's record of that printing, and nothing is decided at run time
over the network.

WHAT IT WRITES
--------------
One line per catalogue set: "Set name|VALUE|NUMBER=VALUE NUMBER=VALUE ...|NUMBERS". The first VALUE is the one
most printings of the set carry; the list after it names every printing that differs; NUMBERS lists the printings
that carry the first VALUE (comma-separated, "a..b" for a run of whole numbers), so a number the table never saw -
the catalogue is supplied apart from this table and can be newer - reads as unknown. A VALUE is the finishes the
printing was offered in - n for nonfoil, f for foil, e for etched, in that order - and, for a printing with a foil or
etched finish, a dot and the treatment of that foil:

  t traditional   p pre-Modern   v From the Vault   s surge   g galaxy   x textured   c confetti   r fracture
  - a special foil this table has no name for (oil slick, neon ink, ...)

"?" marks a printing of a listed set that could not be tied to exactly one Scryfall printing; a set that is not
listed at all is unknown in the same way. Unknown means: offered as an ordinary copy only. Nothing is guessed from
a card's name, rarity or era.

The treatment follows TCGEngine.Core.CardFoilTreatment.FromMetadata, the rule the card picture download already
applies to the same Scryfall fields: a foil promo type it cannot name fails closed (-); a named one (surgefoil,
galaxyfoil, textured, confettifoil, fracturefoil) wins; otherwise an etched finish is foil-etched, and a foil is
From the Vault for that set type, pre-Modern on the old frame before 2003-07-28, and traditional otherwise. Only
the letter for the foil is stored; an etched finish without a named special treatment is always foil-etched.

HOW A PRINTING IS TIED TO SCRYFALL
----------------------------------
By the set's code from Data/SetCodes.txt and the collector number, where Scryfall's card there answers to the
row's name (its own name, a face's, or a half of "A // B"; case, accents and "Ae" folded). Where that finds nothing:
a number with an a/b suffix (a face of a two-faced or split card) by the number without it when Scryfall's card
carries the name; then by name when the set holds exactly one printing of that name in both the catalogue and
Scryfall; last by the number where Scryfall's name there differs from the row's by one letter (two in a name of 16
letters or more; never in a name under 8) and the row's name is no card's name on Scryfall, for the catalogue's
misspellings (Sensei's Diving Top, Amoeboid Changling, Jun n Efreet). Each such near tie is printed, for a look.

A row that is not tied leaves its number unknown, also where another row of the same number is tied: the table has
one value per number and cannot say whether the untied row is the same card misspelled or another one. Only beside a
card of two differently named faces or halves, and only for a name no card has, is it taken for the other face
(Wilds of Eldraine 93 names its adventure "Tempt with Sweets", Scryfall "Tempt with Treats"); each of these is
printed too.

Before writing, the generator reads the text it is about to write back the way MagicFinishes does and stops if any
number would read otherwise than it was tied, or a number next to the listed ones would read as known.
tools/test_generate_magic_finishes.py tests these rules on made-up printings:
  python -m unittest discover -s tools -p test_generate_magic_finishes.py -v

SOURCE
------
  https://api.scryfall.com/bulk-data/default-cards  ->  jsonl_download_uri (one file, about 80 MB gzipped)

Usage: generate_magic_finishes.py <default-cards.jsonl[.gz]> <catalogue mtg-cards-data.txt>
The download is made by hand and passed as a file, so a run is repeatable and makes no request of its own.
"""
import collections
import datetime
import gzip
import json
import os
import re
import sys
import unicodedata

HERE = os.path.dirname(os.path.abspath(__file__))
SET_CODES = os.path.join(HERE, '..', 'src', 'TCGEngine.Games.Magic', 'Data', 'SetCodes.txt')
OUT = os.path.join(HERE, '..', 'src', 'TCGEngine.Games.Magic', 'Data', 'Finishes.txt')

# CardFoilTreatment: the special foil promo types it names, in the order they win, and the ones it knows it
# cannot name although Scryfall spells them without a "foil" suffix.
NAMED = [('fracturefoil', 'r'), ('confettifoil', 'c'), ('galaxyfoil', 'g'), ('surgefoil', 's'), ('textured', 'x')]
UNNAMED = {'oilslick', 'doublerainbow', 'gilded', 'neonink', 'stepandcompleat', 'embossed', 'metal', 'plastic'}
MODERN_FRAME = datetime.date(2003, 7, 28)


def read_cards(path):
    opener = gzip.open if path.endswith('.gz') else open
    with opener(path, 'rt', encoding='utf-8') as source:
        text = source.read()
    if text.lstrip().startswith('['):
        return json.loads(text)
    return [json.loads(line) for line in text.splitlines() if line.strip()]


def value_of(card):
    """The table's value for one Scryfall printing, or None when its finishes are not ones this table knows."""
    finishes = card.get('finishes') or []
    if not finishes or any(f not in ('nonfoil', 'foil', 'etched') for f in finishes):
        return None
    letters = ''.join(letter for letter, name in (('n', 'nonfoil'), ('f', 'foil'), ('e', 'etched')) if name in finishes)
    if 'f' not in letters and 'e' not in letters:
        return letters
    promos = card.get('promo_types') or []
    if any((p.endswith('foil') and p not in dict(NAMED)) or p in UNNAMED for p in promos):
        return letters + '.-'
    for promo, letter in NAMED:
        if promo in promos:
            return letters + '.' + letter
    if card.get('set_type') == 'from_the_vault':
        return letters + '.v'
    released = card.get('released_at')
    if card.get('frame') in ('1993', '1997') and released and datetime.date.fromisoformat(released) < MODERN_FRAME:
        return letters + '.p'
    return letters + '.t'


def main():
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    cards = read_cards(sys.argv[1])
    rows = read_catalogue(sys.argv[2])
    table = build(cards, read_set_codes(SET_CODES), rows)
    for note in table.notes:
        print(note)
    text = render(table.values, len(cards), len(rows))
    problem = read_back_problem(text, table.values)
    if problem:
        sys.exit(problem + ': nothing written')
    with open(OUT, 'w', encoding='utf-8', newline='\n') as out:
        out.write(text)
    how, conflicted, beside = table.how, table.conflicted, table.beside
    unknown = sum(1 for known in table.values.values() for v in known.values() if v == '?')
    sets = sum(1 for line in text.splitlines() if line and not line.startswith('#'))
    print(f'wrote {OUT}: {sets} sets; tied by number {how["number"]}, by face {how["face"]}, by name {how["name"]},'
          f' near {how["near"]}, not tied {how["none"]}; numbers two cards share with different finishes {len(conflicted)};'
          f' numbers unknown for an untied row beside a tied one {len(beside)}; printings marked unknown {unknown}')


def read_set_codes(path):
    codes = {}
    with open(path, encoding='utf-8') as table:
        for line in table:
            if line.startswith('#') or not line.strip():
                continue
            parts = line.rstrip('\n').split('|')
            codes[parts[0]] = [p.upper() for p in parts[1:] if p]
    return codes


def read_catalogue(path):
    rows = []
    with open(path, encoding='utf-8', errors='replace') as catalogue:
        for line in catalogue:
            parts = line.rstrip('\n').split('|')
            if len(parts) > 3 and parts[0] and parts[1]:
                rows.append((parts[0], parts[1], parts[2]))
    return rows


Table = collections.namedtuple('Table', 'values how conflicted beside notes')


def build(cards, codes, rows):
    """Each catalogue row's Scryfall printing and the table's value for every (set, number), with the notes to print.
    cards: Scryfall printings; codes: set name -> Scryfall set codes; rows: (name, set name, number) per row."""
    by_number = {}
    by_name = collections.defaultdict(list)
    every_name = set()
    for card in cards:
        code = (card.get('set') or '').upper()
        by_number[(code, card.get('collector_number'))] = card
        for name in names_of(card):
            by_name[(code, name)].append(card)
            every_name.add(name)
    in_catalogue = collections.Counter((name, set_name) for name, set_name, _ in rows)

    def tie(name, set_name, number):
        set_codes = codes.get(set_name, [])
        # By number only where the names agree: old sets are numbered differently here and there, and the
        # catalogue has typos, so a number alone can name another card (Amonkhet 274 is Stone Quarry on Scryfall
        # and Liliana, Death Wielder in the catalogue).
        for code in set_codes:
            card = by_number.get((code, number))
            if card is not None and plain(name) in names_of(card):
                return card, 'number'
        face = re.match(r'^(\d+)[ab]$', number)
        if face:
            for code in set_codes:
                card = by_number.get((code, face.group(1)))
                if card is not None and name in (card.get('name') or ''):
                    return card, 'face'
        if in_catalogue[(name, set_name)] == 1:
            for code in set_codes:
                found = by_name.get((code, plain(name)), [])
                if len(found) == 1:
                    return found[0], 'name'
        # A misspelling is a name no card has: a row named like a real card (Golgari Guildgate beside Golgari
        # Guildmage) is that card, on a number the catalogue has wrong, never the card the number holds.
        if plain(name) not in every_name:
            for code in set_codes:
                card = by_number.get((code, number))
                if card is not None and any(near(plain(name), other) for other in names_of(card)):
                    return card, 'near'
        return None, 'none'

    values = collections.defaultdict(dict)
    how = collections.Counter()
    conflicted = set()
    untied = collections.defaultdict(list)
    two_faced = {}
    notes = []
    for name, set_name, number in rows:
        card, method = tie(name, set_name, number)
        how[method] += 1
        if method == 'near':
            notes.append(f'near tie: {set_name} {number} {name!r} -> {card.get("name")!r}')
        if card is None:
            untied[(set_name, number)].append(name)
        elif len(face_names(card)) > 1:
            two_faced[(set_name, number)] = card.get('name')
        value = value_of(card) if card is not None else None
        known = values[set_name]
        # A number two rows share is one printing for this table: the halves of a split card agree, and an unknown
        # half does not overwrite a known one. Two different cards the catalogue gives one number (Amonkhet 274)
        # that disagree cannot be told apart, so that number is unknown: never a finish one of them lacks.
        if value is None:
            known.setdefault(number, '?')
        elif (set_name, number) in conflicted:
            pass
        elif known.get(number, '?') in ('?', value):
            known[number] = value
        else:
            known[number] = '?'
            conflicted.add((set_name, number))
    # An untied row beside a tied one on the same number: the same card misspelled, or another card - unknown,
    # except beside a card of two faces, where a name no card has is taken for the other face, misnamed.
    beside = []
    for key in sorted(k for k in untied if values[k[0]].get(k[1], '?') != '?'):
        names = untied[key]
        if key in two_faced and not any(plain(name) in every_name for name in names):
            notes.append(f'other face: {key[0]} {key[1]} {names[0]!r} beside {two_faced[key]!r}')
        else:
            values[key[0]][key[1]] = '?'
            beside.append(key)
    return Table(values, how, conflicted, beside, notes)


def render(values, card_count, row_count):
    """The table's text: the header, then one line per set that has a known value."""
    lines = []
    for set_name in sorted(values, key=str.casefold):
        known = values[set_name]
        counted = collections.Counter(v for v in known.values() if v != '?')
        if not counted:
            continue
        default = counted.most_common(1)[0][0]
        rest = ' '.join(f'{number}={value}' for number, value in sorted(known.items(), key=lambda item: natural(item[0]))
                        if value != default)
        # The numbers that take the default are listed too: a number the table never saw (a catalogue newer than
        # the table) must read as unknown, not as the set's most common value.
        lines.append(f'{set_name}|{default}|{rest}|{covered([n for n, v in known.items() if v == default])}')
    header = [
        "# Finishes each printing of the catalogue was offered in, for a player's choice of a foil or etched copy.",
        '# Set name|value of most printings|number=value for every printing that differs, separated by blanks|',
        '# the numbers that take the first value, separated by commas, a..b for a run of whole numbers.',
        '# Value: n nonfoil, f foil, e etched; after a dot the treatment of the foil: t traditional, p pre-Modern,',
        '# v From the Vault, s surge, g galaxy, x textured, c confetti, r fracture, - a special foil without a name here.',
        '# ? = not tied to one Scryfall printing: offered as an ordinary copy only, as is every set not listed.',
        f'# Generated by tools/generate_magic_finishes.py from Scryfall default-cards ({card_count} cards),',
        f'# the catalogue ({row_count} rows) and Data/SetCodes.txt. Do not edit by hand.',
    ]
    return '\n'.join(header + lines) + '\n'


def read_back_problem(text, values):
    """The first number the text reads otherwise than it was tied, or a number next to the listed ones it reads as
    known; None when the text says exactly what was tied."""
    lines = {line.split('|', 1)[0]: line for line in text.splitlines() if line and not line.startswith('#')}
    for set_name, known in values.items():
        if set_name not in lines:
            if any(v != '?' for v in known.values()):
                return f'{set_name} is missing'
            continue
        read = read_back(lines[set_name])
        for number, value in known.items():
            if read(number) != value:
                return f'{set_name} {number} reads back as {read(number)!r}, not {value!r}'
        for number in known:
            for neighbour in (f'{number}0', f'0{number}', str(int(number) + 1) if number.isdigit() else ''):
                if neighbour and neighbour not in known and read(neighbour) is not None:
                    return f'{set_name} {neighbour}, a number the table never saw, reads back as known'
    if set(lines) - set(values):
        return f'{sorted(set(lines) - set(values))[0]} was never tied'
    return None


def plain(name):
    """A card name as both sources can agree on it: letters and digits only, case, accents and the ae ligature
    folded (Scryfall writes Kongming, "Sleeping Dragon" where the catalogue has single quotes)."""
    folded = unicodedata.normalize('NFKD', name.replace('Æ', 'Ae').replace('æ', 'ae').replace('&', 'and'))
    return ''.join(c for c in folded if c.isalnum()).casefold()


def names_of(card):
    """Every name a Scryfall printing answers to: its own, its faces', and the halves of an 'A // B' name."""
    names = {card.get('name') or ''} | {face.get('name') or '' for face in card.get('card_faces') or []}
    names |= set((card.get('name') or '').split(' // '))
    return {plain(n) for n in names if n}


def face_names(card):
    """The distinct names of a printing's faces or halves: two or more for a card of two faces, one for a reversible
    card that shows the same card on both sides (Plains // Plains)."""
    names = {face.get('name') or '' for face in card.get('card_faces') or []}
    names |= set((card.get('name') or '').split(' // '))
    return {plain(n) for n in names if n}


def near(a, b):
    """Whether two folded names differ by one letter (two from 16 letters on), both being 8 letters or longer."""
    if a == b or min(len(a), len(b)) < 8:
        return a == b
    limit = 2 if min(len(a), len(b)) >= 16 else 1
    if abs(len(a) - len(b)) > limit:
        return False
    previous = list(range(len(b) + 1))
    for i, x in enumerate(a, 1):
        current = [i]
        for j, y in enumerate(b, 1):
            current.append(min(previous[j] + 1, current[j - 1] + 1, previous[j - 1] + (x != y)))
        previous = current
    return previous[-1] <= limit


def read_back(line):
    """A table line read as MagicFinishes reads it: number -> value, or None for a number it does not know."""
    _, default, rest, field = line.split('|')
    listed = dict(pair.split('=', 1) for pair in rest.split())
    literal, runs = set(), []
    for item in field.split(','):
        if '..' in item:
            start, end = item.split('..')
            runs.append((int(start), int(end)))
        elif item:
            literal.add(item)

    def read(number):
        if number in listed:
            return listed[number]
        whole = number.isdigit() and number == str(int(number))
        if number in literal or (whole and any(a <= int(number) <= b for a, b in runs)):
            return default
        return None
    return read


def covered(numbers):
    """Collector numbers as a short list: runs of whole numbers as a..b, every other number as it is."""
    whole = sorted(int(n) for n in numbers if n.isdigit() and n == str(int(n)))
    other = sorted((n for n in numbers if not (n.isdigit() and n == str(int(n)))), key=natural)
    parts, start = [], None
    for i, n in enumerate(whole):
        if start is None:
            start = n
        if i + 1 == len(whole) or whole[i + 1] != n + 1:
            parts.append(str(start) if start == n else f'{start}..{n}')
            start = None
    return ','.join(parts + other)


def natural(number):
    """Collector numbers in reading order: 2 before 10, 10a after 10."""
    match = re.match(r'^(\D*)(\d*)(.*)$', number)
    if match is None:  # the pattern matches every string; this only satisfies the type checker
        return (number, -1, '')
    return (match.group(1), int(match.group(2)) if match.group(2) else -1, match.group(3))


if __name__ == '__main__':
    main()
