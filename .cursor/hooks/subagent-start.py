#!/usr/bin/env python3
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from hooklib import main_subagent_start

if __name__ == "__main__":
    main_subagent_start()
