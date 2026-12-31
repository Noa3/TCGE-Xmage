# XMage wire captures

Raw bytes of a real XMage session, recorded on 2026-12-11 as the reference material for the
XMage protocol layer in `src/TCGEngine.XMage/`. They exist so the Java-serialization subset can
be ported and then replayed against bytes a live server actually produced, instead of against a
description of them.

## How they were made

The reference client [`xmage-rust`](https://github.com/eddinn/xmage-rust) (MIT, version
`0.2.0-rc.12`, protocol `1.4.63-V2`) was built and run in its headless CLI mode against the
public server `beta.xmage.today:17171` as the guest `TCGWireProbe`. Because XMage's Bisocket
remoting opens a second port that the server names in its reply, the client was pointed at a
local logging proxy instead of at the server directly:

```sh
python3 tools/xmage_wire_proxy.py \
  "17199->beta.xmage.today:17171,17179->beta.xmage.today:17179" \
  ./wire 90
xmage-rust --server 127.0.0.1:17199 --guest TCGWireProbe --lobby
```

The proxy writes one file per direction per socket, so the files are the unmodified stream.

## What each file is

| File | Content |
| --- | --- |
| `2026-12-11-beta/wire_*_p17171.bin` | The invoker socket: the JBoss Remoting `InvocationRequest` / `InvocationResponse` calls of connect, login and the lobby snapshot. |
| `2026-12-11-beta/wire_*_p17179.bin` | The Bisocket control channel and the callback socket the server pushes game events over. The control channel carries the remoting handshake (`0x77 0x01 0x16`, then `CREATE_CONTROL_SOCKET` / `CREATE_CALLBACK_SOCKET` framing), not Java objects. |
| `2026-12-11-beta/lobby-snapshot.txt` | The lobby the reference client read from those bytes: 22 tables, 17 game modes. Useful as a human-readable check of a decoder. |
| `xmage-java-classes.txt` | `xmage-rust protocol-schema`: every Java class name, serialization UID and field the client writes, which is the contract the writer must match. |
| `uids-<version>.txt` | The same classes as the jars of that XMage release declare them, asked of Java itself with `tools/xmage/wire-uids.sh`. The script's head says what to do after a new release. |
| `java-collections.txt` | One line per collection class of the Java library with two letters in it, written by a JDK 17 (`java tools/xmage/CollectionSamples.java`). |

## Reading them

Every Java-serialization stream starts with the magic `ac ed 00 05`, then the remoting layer
opens with a block-data version byte (`77 01 16`, remoting version 22) and a stream reset (`79`).
Objects inside are chunked as block data (`77 <len> …`), which is why block lengths show up
between fields.

The control and callback sockets are not Java streams first: each opens with its Bisocket
command byte - `02` for the control socket, `04` for a callback socket - followed by the length
and text of the listener id it belongs to. After that the callback socket carries Java streams,
and the server's pushes there arrive wrapped in `mage.remote.traffic.ZippedObjectImpl`, whose
payload is a gzip stream inside the Java stream.

## Limits

These captures are one guest lobby visit: no table was joined and no game was played, so the
game-table message shapes are covered by `xmage-java-classes.txt` and by the stock client study,
not by these bytes. A capture of a real match is taken as part of the live gate once the bridge
can play, and will land in a dated folder beside this one.

## Restoring the Java-source check

`XmageJavaSourceContractTests` compares the C# class contract with the Java classes that define it,
which is the only check that can catch a wrong field order or a wrong `serialVersionUID`. It reads
the XMage sources, so on a machine without them it skips with a stated reason rather than passing
quietly. To make it run:

```sh
git clone --depth 1 --filter=blob:none --sparse https://github.com/magefree/mage.git \
  scratch/xmage-bridge/mage-src
cd scratch/xmage-bridge/mage-src
git sparse-checkout set Mage/src/main/java/mage Mage.Common/src/main/java/mage \
  Mage.Server/src/main/java/mage/server
```

The clone is about 30 MB and is deliberately not part of the repository.
