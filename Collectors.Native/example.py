"""Read Session Activity events using only Python's standard library."""

import argparse
import ctypes
import json
import time
from pathlib import Path


def run_example(kind, options, description):
    parser = argparse.ArgumentParser(description=description)
    default_library = Path(__file__).resolve().parent.parent / "artifacts/native/win-x64/OpenStudyKitCollectors.dll"
    parser.add_argument("library", nargs="?", type=Path, default=default_library)
    duration = parser.add_mutually_exclusive_group()
    duration.add_argument("--seconds", type=float, default=10)
    duration.add_argument("--forever", action="store_true", help="Run until Ctrl+C")
    args = parser.parse_args()
    if args.seconds <= 0:
        parser.error("--seconds must be positive")
    if not args.library.is_file():
        parser.error(f"DLL not found at {args.library}. Run scripts/build-native.ps1 first.")
    library = ctypes.CDLL(str(args.library.resolve()))
    handle_type = ctypes.c_int64
    signatures = {
        "osk_supported_collectors": [],
        "osk_create": [ctypes.c_int, ctypes.c_char_p, ctypes.c_int, ctypes.POINTER(handle_type)],
        "osk_start": [handle_type],
        "osk_read": [handle_type, ctypes.c_void_p, ctypes.c_int],
        "osk_stop": [handle_type],
        "osk_destroy": [handle_type],
    }
    for name, parameters in signatures.items():
        function = getattr(library, name)
        function.argtypes = parameters
        function.restype = ctypes.c_int

    def check(status):
        if status < 0:
            raise RuntimeError(f"OpenStudyKit error {status}")
        return status

    if not library.osk_supported_collectors() & kind:
        parser.error("This collector is unavailable in the selected library")

    handle = handle_type()
    config = json.dumps(options).encode("utf-8")
    check(library.osk_create(kind, config, len(config), ctypes.byref(handle)))
    buffer = ctypes.create_string_buffer(4096)
    try:
        check(library.osk_start(handle))
        try:
            print(description, flush=True)
            deadline = None if args.forever else time.monotonic() + args.seconds
            if args.forever:
                print("Running until Ctrl+C.", flush=True)
            while deadline is None or time.monotonic() < deadline:
                size = check(library.osk_read(handle, buffer, len(buffer)))
                if size > len(buffer):
                    buffer = ctypes.create_string_buffer(size)
                elif size:
                    print(json.dumps(json.loads(buffer.raw[:size])), flush=True)
                else:
                    time.sleep(0.02)
        except KeyboardInterrupt:
            print("\nStopping collection.", flush=True)
        finally:
            check(library.osk_stop(handle))
    finally:
        check(library.osk_destroy(handle))


if __name__ == "__main__":
    run_example(4, {"thresholdSeconds": 3}, "Wait three seconds, then move the mouse.")
