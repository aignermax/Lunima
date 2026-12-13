"""Bounded SDK compatibility proof; unsupported 2.10.0 must reproduce Port.center."""
from pathlib import Path
import subprocess
import sys

import numpy
import pydantic
import tidy3d

ROOT = Path(__file__).resolve().parents[3]


def run(arguments, expected_failure=False):
    result = subprocess.run([sys.executable, *arguments], cwd=ROOT, timeout=180,
                            capture_output=True, text=True, errors="replace")
    output = result.stdout + result.stderr
    print(output, end="", flush=True)
    if expected_failure:
        if result.returncode == 0 or not all(text in output for text in (
                "shift_port", "ValidationError", "validation errors for Port", "center -> 0")):
            raise SystemExit("2.10.0 did not reproduce the expected SDK defect")
    elif result.returncode or "skipped=" in output:
        raise SystemExit("Required offline verification failed or skipped")


if __name__ == "__main__":
    print(f"Python {sys.version}; Tidy3D {tidy3d.__version__}; "
          f"Pydantic {pydantic.__version__}; NumPy {numpy.__version__}", flush=True)
    broken = tidy3d.__version__ == "2.10.0"
    if broken:
        run(["-m", "unittest", "scripts.tests.test_tidy3d_field_capture."
             "Tidy3dFieldCaptureTests.test_real_sdk_accepts_core_plane_and_bounded_monitor_without_web_calls"], True)
        run(["scripts/tests/tidy3d_sdk/journey.py",
             "RealSdkJourneyTests.test_sdk_floor_blocks_every_entry_before_construction_or_web"])
    else:
        run(["scripts/tests/tidy3d_sdk/journey.py"])
        for name in ("test_tidy3d_field_capture.py", "test_tidy3d_time_capture.py",
                     "test_fdtd_setup.py", "test_fdtd_port_widths.py"):
            run(["-m", "unittest", "discover", "-s", "scripts/tests", "-p", name])
