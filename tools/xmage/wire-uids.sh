#!/bin/bash
# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

# wire-uids.sh <xmage folder>: what a release's own jars expect of every class the bridge writes. After a new XMage release:
#   1. unpack mage-full_<version>.zip from https://github.com/magefree/mage/releases
#   2. tools/xmage/wire-uids.sh <unpacked>/xmage > tests/fixtures/xmage/uids-<version, such as 1.4.64-V1>.txt
#   3. diff it with the listing before it. No difference: raise XmageWireVersion.Newest. A changed number: also name the class
#      in XmageClasses.In. A changed field: the catalog needs a second shape of that class.
#   4. run the Xmage tests, then the live gates against that server (src/TCGEngine.XMage.Bridge/README.md)
# Needs a JDK 17 or newer (JAVA=<java>), not only a runtime: it compiles the one file beside it.
[ -d "$1/mage-server/lib" ] && [ -d "$1/mage-client/lib" ] || { echo "wire-uids.sh <folder with mage-client and mage-server>" >&2; exit 2; }
HERE=$(cd "$(dirname "$0")" && pwd); LIST=$(mktemp); trap 'rm -f "$LIST"' EXIT
awk '/^class /{print $2}' "$HERE/../../tests/fixtures/xmage/xmage-java-classes.txt" | tr -d '\r' | LC_ALL=C sort -u > "$LIST"
"${JAVA:-java}" -cp "$1/mage-client/lib/*:$1/mage-server/lib/*" "$HERE/WireUids.java" "$LIST" 2>/dev/null
