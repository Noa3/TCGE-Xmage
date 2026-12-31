#!/bin/bash
# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

# card-index.sh <mage-server folder> <out.gz>: the printings of a release's card database, for the bridge's XmageCardIndex.
# XMage sends a pack, a pool and a sideboard as printings only (mage.view.SimpleCardView: set code and collector number),
# and its own client looks the name up in the card database it ships. The bridge has no such database; this file is the
# part of one it needs: every set (code, name, release date, whether it has boosters and basic lands) and every printing
# (number, name, rarity). After a new XMage release: run it on that release's mage-server folder (the server must have
# started once, so its db/cards.h2.mv.db exists) and commit the result as src/TCGEngine.XMage.Bridge/xmage-cards.tsv.gz.
# Needs Java 17 (JAVA=<java>); the H2 driver is the release's own jar. Reads a copy of the database, never the original.
[ -f "$1/db/cards.h2.mv.db" ] && [ -n "$2" ] || { echo "card-index.sh <mage-server folder> <out.gz>" >&2; exit 2; }
H2=$(ls "$1"/lib/h2-*.jar | head -1); WORK=$(mktemp -d); trap 'rm -rf "$WORK"' EXIT
cp "$1/db/cards.h2.mv.db" "$WORK/cards.h2.mv.db"
TAB=$(printf '\t')
"${JAVA:-java}" -cp "$H2" org.h2.tools.Shell -url "jdbc:h2:$WORK/cards.h2;ACCESS_MODE_DATA=r" -user "" -sql "
CALL CSVWRITE('$WORK/sets.tsv', 'SELECT CODE, NAME, LEFT(RELEASEDATE, 10), BOOSTERS, BASICLANDS, TYPE FROM EXPANSION ORDER BY RELEASEDATE, CODE', 'charset=UTF-8 fieldSeparator=$TAB fieldDelimiter= writeColumnHeader=false');
CALL CSVWRITE('$WORK/cards.tsv', 'SELECT SETCODE, CARDNUMBER, NAME, RARITY FROM CARD WHERE NIGHTCARD = FALSE AND SPLITCARDHALF = FALSE ORDER BY SETCODE, CARDNUMBERASINT, CARDNUMBER, NAME', 'charset=UTF-8 fieldSeparator=$TAB fieldDelimiter= writeColumnHeader=false');
" > /dev/null || exit 1
VERSION=$(ls "$1"/lib/mage-server-*.jar | head -1 | sed 's/.*mage-server-\(.*\)\.jar/\1/')
# One block per set: "S code name release flags" (b = boosters, l = basic lands, s = a core set or expansion that was in
# Standard, e = another set of the eternal formats: SetType.isStandardLegal and isEternalLegal), then "number name rarity" per printing,
# the first row of a printing only (a card's other faces share its number).
awk -F'\t' -v version="$VERSION" '
  BEGIN { OFS = "\t"; print "# XMage " version " printings: tools/xmage/card-index.sh" }
  FNR == NR { cards[$1] = cards[$1] $2 "\t" $3 "\t" tolower(substr($4, 1, 1)) "\n"; next }
  { flags = ($4 == "TRUE" ? "b" : "-") ($5 == "TRUE" ? "l" : "-") kind($6); print "S", $1, $2, $3, flags; printf "%s", dedupe(cards[$1]) }
  function kind(type) {
    if (type ~ /^(CORE|EXPANSION|SUPPLEMENTAL_STANDARD_LEGAL)$/) return "s"
    return type ~ /^(CUSTOM_SET|JOKE_SET|REMIX|MAGIC_ARENA)$/ ? "-" : "e" }
  function dedupe(block,   n, i, lines, key, seen, out, parts) {
    n = split(block, lines, "\n"); out = ""
    for (i = 1; i <= n; i++) { if (lines[i] == "") continue; split(lines[i], parts, "\t"); if (parts[1] in seen) continue; seen[parts[1]] = 1; out = out lines[i] "\n" }
    return out }
' "$WORK/cards.tsv" "$WORK/sets.tsv" | gzip -9n > "$2"
