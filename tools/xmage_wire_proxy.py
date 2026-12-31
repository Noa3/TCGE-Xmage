#!/usr/bin/env python3
# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Logging TCP proxy used to capture the XMage wire traffic of the reference client.

XMage's Bisocket remoting opens more than one port: the invoker port answers, then the
client opens a control channel on a port the server names in its reply. Every local port
pair therefore gets its own listener, and each direction of each session is written to a
file so the Java-serialization subset can be ported and replayed against fixtures later.
Only used for local protocol study.
"""
import socket
import sys
import threading
import time

pairs = []
for spec in sys.argv[1].split(","):
    local, remote = spec.split("->")
    pairs.append((int(local), remote.split(":")[0], int(remote.split(":")[1])))
PREFIX = sys.argv[2]
DEADLINE = time.time() + int(sys.argv[3]) if len(sys.argv) > 3 else time.time() + 120
sessions = 0
lock = threading.Lock()


def pump(source, sink, log):
    try:
        with open(log, "ab", buffering=0) as out:
            while True:
                data = source.recv(65536)
                if not data:
                    break
                out.write(data)
                sink.sendall(data)
    except OSError:
        pass
    finally:
        try:
            sink.shutdown(socket.SHUT_WR)
        except OSError:
            pass


def handle(client, host, port):
    global sessions
    try:
        upstream = socket.create_connection((host, port), timeout=20)
    except OSError as error:
        print(f"upstream {host}:{port} failed: {error}", flush=True)
        client.close()
        return
    with lock:
        sessions += 1
        stamp = f"{time.strftime('%H%M%S')}_{sessions}"
    down = f"{PREFIX}_client_{stamp}_p{port}.bin"
    up = f"{PREFIX}_server_{stamp}_p{port}.bin"
    print(f"session {stamp} port {port} -> {down}", flush=True)
    threads = [
        threading.Thread(target=pump, args=(client, upstream, down), daemon=True),
        threading.Thread(target=pump, args=(upstream, client, up), daemon=True),
    ]
    for thread in threads:
        thread.start()
    for thread in threads:
        thread.join()
    client.close()
    upstream.close()


def listen(local_port, host, port, stop):
    listener = socket.socket()
    listener.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    listener.bind(("127.0.0.1", local_port))
    listener.listen(16)
    print(f"proxy 127.0.0.1:{local_port} -> {host}:{port}", flush=True)
    listener.settimeout(0.5)
    while not stop.is_set():
        try:
            client, _ = listener.accept()
        except socket.timeout:
            continue
        except OSError:
            break
        threading.Thread(target=handle, args=(client, host, port), daemon=True).start()


stop = threading.Event()
for local_port, host, port in pairs:
    threading.Thread(target=listen, args=(local_port, host, port, stop), daemon=True).start()
while time.time() < DEADLINE:
    time.sleep(0.5)
stop.set()
print("proxy closed", flush=True)
