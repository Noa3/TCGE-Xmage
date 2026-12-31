#!/usr/bin/env python3
# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Audit manifests through the same catalogue parser and admission gate as the engine."""
import argparse
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
DEFAULT_MANIFESTS = ROOT / 'src' / 'TCGEngine.Games.Magic' / 'Data' / 'CardManifests'

class Invalid(ValueError):
    pass

def require(ok, message):
    if not ok:
        raise Invalid(message)

def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--manifests', type=Path, default=DEFAULT_MANIFESTS)
    parser.add_argument('--catalog', type=Path, required=True)
    parser.add_argument('--report', type=Path)
    args = parser.parse_args(argv)
    try:
        command = ['dotnet', 'run', '--project', str(ROOT / 'tools' / 'CardManifestTool' / 'CardManifestTool.csproj'),
                   '--', 'audit', '--catalog', str(args.catalog), '--manifests', str(args.manifests)]
        if args.report is not None:
            command.extend(['--report', str(args.report)])
        result = subprocess.run(command, check=False)
        require(result.returncode == 0, f'engine audit failed (exit {result.returncode})')
        print('Engine admission audit passed; not gameplay certification.')
        return 0
    except (Invalid, ValueError, TypeError, OSError, RecursionError) as exc:
        print(f'validation failed: {exc}', file=sys.stderr)
        return 1


if __name__ == '__main__':
    sys.exit(main())
