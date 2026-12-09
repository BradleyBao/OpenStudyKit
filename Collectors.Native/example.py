"""Load the native collector library and print events using Python’s standard library."""

import argparse
import ctypes
import json
import platform
import time
from pathlib import Path


def run_example(kind, options, description):
    parser = argparse.ArgumentParser(description=description)
    parser.add_argument("library", nargs="?", type=Path, help="Path to the native collector library")
    duration = parser.add_mutually_exclusive_group()
    duration.add_argument("--seconds", type=float, default=10)
    duration.add_argument("--forever", action="store_true", help="Run until Ctrl+C")
    args = parser.parse_args()
    if args.seconds <= 0:
        parser.error("--seconds must be positive")
    system = platform.system()
    machine = platform.machine().lower()
    architecture = {"amd64": "x64", "x86_64": "x64", "aarch64": "arm64", "arm64": "arm64"}.get(machine)
    library_path = args.library
    if library_path is None:
        target = {"Windows": ("win", "dll"), "Darwin": ("osx", "dylib"), "Linux": ("linux", "so")}.get(system)
        if target is None or architecture is None or (system == "Windows" and architecture != "x64"):
            print(f"Not supported on {system} ({machine}).")
            return
        os_id, extension = target
        root = Path(__file__).resolve().parent.parent
        library_path = root / "artifacts" / "native" / f"{os_id}-{architecture}" / f"OpenStudyKitCollectors.{extension}"

    if not library_path.is_file():
        parser.error(f"Native library not found at {library_path}. Build it for your platform or pass its path.")
    try:
        library = ctypes.CDLL(str(library_path.resolve()))
    except OSError as error:
        parser.error(f"Could not load {library_path}: {error}")

    platform_name = "macOS" if system == "Darwin" else system
    if not library.osk_supported_collectors() & kind:
        print(f"Not supported on {platform_name}: this collector is unavailable in the selected library.")
        return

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

    handle = handle_type()
    config = json.dumps(options).encode("utf-8")
    check(library.osk_create(kind, config, len(config), ctypes.byref(handle)))
    buffer = ctypes.create_string_buffer(4096)
    try:
        status = library.osk_start(handle)
        if status == -3 and system == "Darwin" and kind == 2:
            accessibility = ctypes.CDLL(
                "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices"
            )
            is_trusted = accessibility.AXIsProcessTrusted
            is_trusted.argtypes = []
            is_trusted.restype = ctypes.c_bool
            if not is_trusted():
                parser.exit(
                    1,
                    "Window Activity requires Accessibility permission on macOS.\n"
                    "Open System Settings → Privacy & Security → Accessibility and enable "
                    "the app that launched Python (usually Terminal, iTerm, or your IDE). "
                    "Quit and reopen that app, then retry.\n",
                )
        check(status)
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
