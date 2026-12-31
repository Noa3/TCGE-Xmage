# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Tests of tools/generate_magic_finishes.py on made-up Scryfall printings and catalogue rows (no download needed).

    python -m unittest discover -s tools -p test_generate_magic_finishes.py -v
"""
import unittest

import generate_magic_finishes as gen


def card(set_code, number, name, finishes=('nonfoil', 'foil'), faces=()):
    printing = {'set': set_code, 'collector_number': number, 'name': name, 'finishes': list(finishes),
                'frame': '2015', 'released_at': '2020-01-01'}
    if faces:
        printing['card_faces'] = [{'name': face} for face in faces]
    return printing


CODES = {'Test Set': ['TST']}


class NearTests(unittest.TestCase):
    def test_one_letter_apart_ties_from_eight_letters_on(self):
        self.assertTrue(gen.near(gen.plain('Amoeboid Changling'), gen.plain('Amoeboid Changeling')))
        self.assertTrue(gen.near('abcdefgh', 'abcdefgx'))

    def test_a_name_under_eight_letters_ties_only_when_equal(self):
        self.assertFalse(gen.near('abcdefg', 'abcdefx'))
        self.assertTrue(gen.near('abcdefg', 'abcdefg'))

    def test_two_letters_apart_ties_only_from_sixteen_letters_on(self):
        self.assertFalse(gen.near('abcdefghijklmno', 'abcdefghijklmxy'))  # 15 letters
        self.assertTrue(gen.near('abcdefghijklmnop', 'abcdefghijklmnxy'))  # 16 letters
        self.assertFalse(gen.near('abcdefghijklmnop', 'abcdefghijklmxyz'))  # three apart

    def test_lengths_further_apart_than_the_limit_never_tie(self):
        self.assertFalse(gen.near('abcdefghij', 'abcdefghijkl'))


class FaceNamesTests(unittest.TestCase):
    def test_a_card_of_two_faces_has_two_names_and_a_reversible_one_has_one(self):
        self.assertEqual(2, len(gen.face_names(card('TST', '1', 'Gumdrop Poisoner // Tempt with Treats',
                                                    faces=('Gumdrop Poisoner', 'Tempt with Treats')))))
        self.assertEqual(1, len(gen.face_names(card('TST', '2', 'Plains // Plains', faces=('Plains', 'Plains')))))
        self.assertEqual(1, len(gen.face_names(card('TST', '3', 'Shock'))))


class ReadBackTests(unittest.TestCase):
    LINE = 'Test Set|nf.t|7=f.t 9=?|1..5,8,128a'

    def test_a_run_holds_its_first_and_last_number_and_nothing_past_it(self):
        read = gen.read_back(self.LINE)
        self.assertEqual(['nf.t'] * 3, [read('1'), read('3'), read('5')])
        self.assertIsNone(read('6'))
        self.assertIsNone(read('0'))

    def test_numbers_written_out_and_differing_numbers_read_as_written(self):
        read = gen.read_back(self.LINE)
        self.assertEqual(('nf.t', 'nf.t', 'f.t', '?'), (read('8'), read('128a'), read('7'), read('9')))

    def test_a_leading_zero_or_a_letter_is_another_number(self):
        read = gen.read_back(self.LINE)
        self.assertIsNone(read('01'))
        self.assertIsNone(read('1a'))
        self.assertIsNone(read('128'))


class CoveredTests(unittest.TestCase):
    def test_runs_of_whole_numbers_and_every_other_number_as_it_is(self):
        self.assertEqual('1..3,5,7..8,4a,012', gen.covered(['8', '1', '2', '3', '5', '7', '4a', '012']))


class BuildTests(unittest.TestCase):
    def value(self, cards, rows, number):
        return gen.build(cards, CODES, rows).values['Test Set'].get(number)

    def test_a_misspelled_row_is_tied_to_the_card_its_number_holds(self):
        cards = [card('TST', '1', 'Amoeboid Changeling', finishes=('foil',))]
        self.assertEqual('f.t', self.value(cards, [('Amoeboid Changling', 'Test Set', '1')], '1'))

    def test_a_row_named_like_another_real_card_is_not_tied_to_the_card_its_number_holds(self):
        cards = [card('TST', '1', 'Golgari Guildmage'), card('XYZ', '9', 'Golgari Guildgate')]
        self.assertEqual('?', self.value(cards, [('Golgari Guildgate', 'Test Set', '1')], '1'))

    def test_an_untied_row_beside_a_tied_one_leaves_the_number_unknown(self):
        cards = [card('TST', '1', 'Shock')]
        table = gen.build(cards, CODES, [('Shock', 'Test Set', '1'), ('Angelic Blessing', 'Test Set', '1')])
        self.assertEqual('?', table.values['Test Set']['1'])
        self.assertEqual([('Test Set', '1')], table.beside)

    def test_beside_a_card_of_two_faces_a_name_no_card_has_is_taken_for_the_other_face(self):
        cards = [card('TST', '1', 'Gumdrop Poisoner // Tempt with Treats',
                      faces=('Gumdrop Poisoner', 'Tempt with Treats'))]
        rows = [('Gumdrop Poisoner', 'Test Set', '1'), ('Tempt with Sweets', 'Test Set', '1')]
        self.assertEqual('nf.t', self.value(cards, rows, '1'))

    def test_beside_a_card_of_two_faces_a_row_named_like_another_real_card_leaves_the_number_unknown(self):
        cards = [card('TST', '1', 'Gumdrop Poisoner // Tempt with Treats',
                      faces=('Gumdrop Poisoner', 'Tempt with Treats')),
                 card('XYZ', '5', 'Shock', finishes=('nonfoil',))]
        rows = [('Gumdrop Poisoner', 'Test Set', '1'), ('Shock', 'Test Set', '1')]
        self.assertEqual('?', self.value(cards, rows, '1'))

    def test_beside_a_reversible_card_an_untied_row_leaves_the_number_unknown(self):
        cards = [card('TST', '1', 'Plains // Plains', faces=('Plains', 'Plains'))]
        rows = [('Plains', 'Test Set', '1'), ('Plians', 'Test Set', '1')]
        self.assertEqual('?', self.value(cards, rows, '1'))

    def test_two_cards_on_one_number_that_tie_to_different_finishes_leave_it_unknown(self):
        cards = [card('TST', '274', 'Stone Quarry', finishes=('nonfoil',)),
                 card('TST', '275', 'Liliana, Death Wielder', finishes=('foil',))]
        rows = [('Stone Quarry', 'Test Set', '274'), ('Liliana, Death Wielder', 'Test Set', '274')]
        self.assertEqual('?', self.value(cards, rows, '274'))


class ReadBackProblemTests(unittest.TestCase):
    VALUES = {'Test Set': {str(n): 'nf.t' for n in range(1, 11)} | {'20': 'f.t', '22': '?', '7a': 'nf.t'}}

    def test_the_rendered_table_reads_back_as_it_was_tied(self):
        self.assertIsNone(gen.read_back_problem(gen.render(self.VALUES, 1, 1), self.VALUES))

    def test_a_run_written_one_short_or_one_long_is_refused(self):
        text = gen.render(self.VALUES, 1, 1)
        self.assertIn('1..10', text)
        self.assertIn('reads back as None', gen.read_back_problem(text.replace('1..10', '1..9'), self.VALUES))
        self.assertIn('never saw', gen.read_back_problem(text.replace('1..10', '1..11'), self.VALUES))

    def test_a_set_left_out_of_the_text_is_refused(self):
        text = gen.render(self.VALUES, 1, 1)
        kept = '\n'.join(line for line in text.splitlines() if not line.startswith('Test Set'))
        self.assertIn('missing', gen.read_back_problem(kept, self.VALUES))


if __name__ == '__main__':
    unittest.main()
