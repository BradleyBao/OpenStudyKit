# OpenStudyKit native collectors

Build with the .NET 10 SDK and the Visual Studio **Desktop development with C++**
workload, including the Windows SDK. Run from the repository root.

```powershell
.\scripts\build-native.ps1
python Collectors.Native/example_mouse.py
python Collectors.Native/example_window.py
python Collectors.Native/example_session.py
```

Run one example at a time. Each script prints JSON events for ten seconds.
Click or scroll for Mouse Activity. Switch windows for Window Activity.
For Session Activity, wait three seconds without input, then move the mouse.
Edit the options dictionary in each script to change what it collects.
Use `--seconds 30` to extend a run or pass a DLL path to load a different build.

Distribute the DLL from the publish directory. Python must match its architecture
and can load it with `ctypes.CDLL` using the standard library. The compiled library
includes its runtime and does not require an installed .NET runtime.

## C ABI

| Export                                 | Arguments and result                                                                                                                                                                                                                             |
| -------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `osk_supported_collectors`             | Takes no arguments. Returns a bitmask with Mouse = 1, Window = 2, Session Activity = 4.                                                                                                                                                          |
| `osk_create`                           | Takes a 32-bit kind, UTF-8 JSON pointer, 32-bit byte length, and pointer to a signed 64-bit output handle. Pass null and length zero for defaults.                                                                                               |
| `osk_start`, `osk_stop`, `osk_destroy` | Each takes a signed 64-bit handle. Stop leaves queued events available for reading. Destroy releases the handle.                                                                                                                                 |
| `osk_read`                             | Takes a handle, writable byte pointer, and 32-bit capacity. Returns zero if empty or the number of bytes in the next UTF-8 JSON event, without a terminator. If the size exceeds capacity, retry with a larger buffer to consume the same event. |

Status codes are signed 32-bit integers. Zero means success for lifecycle
operations. Negative values indicate invalid arguments or handle (-1),
unsupported platform (-2), or collector failure (-3). Use one reader per handle.
Each handle queues up to 1,024 events and drops the oldest queued event when full.

Mouse and Window accept their collector options as camel-case JSON. Session
Activity accepts `thresholdSeconds`, `recordLock`, and `recordSleep`.
The API currently exposes Windows collectors. Future macOS and Linux builds
require their own native binaries and platform collector implementations.
