"""Compatibility entry point for the revised HTTPS smoke checks."""
from pathlib import Path
import runpy
runpy.run_path(str(Path(__file__).with_name('spec-smoke.py')),run_name='__main__')
