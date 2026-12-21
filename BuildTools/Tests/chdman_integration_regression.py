#!/usr/bin/env python3
"""Legacy compatibility entrypoint for the P0.4.2 integration script.

The permanent versioned suite is BuildTools/Tests/run_suite.py (consolidating
all prior 107 tests and P0.5 additions). Arguments are forwarded unchanged where
supported by the new runner.
"""
from __future__ import annotations

import subprocess
import sys
from pathlib import Path

if __name__ == "__main__":
    runner = Path(__file__).with_name("run_suite.py")
    raise SystemExit(subprocess.call([sys.executable, "-B", str(runner), *sys.argv[1:]]))
