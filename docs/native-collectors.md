# OpenStudyKit native collectors

Build with the .NET 10 SDK and the Visual Studio **Desktop development with C++**
workload, including the Windows SDK. Run from the repository root.

```powershell
.\scripts\build-native.ps1
python Collectors.Native/example_mouse.py
python Collectors.Native/example_window.py
python Collectors.Native/example_session.py
python Collectors.Native/example_keyboard.py
```

Run one example at a time. Each script prints JSON events for ten seconds.
Click or scroll for Mouse Activity. Switch windows for Window Activity.
For Session Activity, wait three seconds without input, then move the mouse.
Edit the options dictionary in each script to change what it collects.
Use `--seconds 30` to extend a run or `--forever` to run until Ctrl+C.
Pass a DLL path to load a different build.

Distribute the DLL from the publish directory. Python must match its architecture
and can load it with `ctypes.CDLL` using the standard library. The compiled library
includes its runtime and does not require an installed .NET runtime.

## Command-line parameters

`scripts/build-native.ps1` takes no project-specific arguments. It checks for
.NET SDK 10 or later, the MSVC x64 linker and libraries, and a Windows SDK. It
publishes a Release build for `win-x64` to `artifacts/native/win-x64`.

All four Python examples accept the following arguments. The scripts choose
their collector and configuration internally. Edit the options dictionary in
the script to change the collector configuration.

| Argument            | Type                                        | Default                                                                               | Behavior                                                                                              |
| ------------------- | ------------------------------------------- | ------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------- |
| `library`           | Optional positional path                    | `artifacts/native/win-x64/OpenStudyKitCollectors.dll` relative to the repository root | Loads the specified DLL. An explicitly supplied relative path is resolved from the current directory. |
| `--seconds SECONDS` | Positive number, fractional values accepted | 10                                                                                    | Sets total collection time, including periods with no events.                                         |
| `--forever`         | Flag                                        | Off                                                                                   | Runs until Ctrl+C. Mutually exclusive with `--seconds`.                                               |
| `-h`, `--help`      | Flag                                        | Off                                                                                   | Prints usage and exits.                                                                               |

## C ABI

All exports return a signed 32-bit integer. Use `ctypes.CDLL` from Python and
match the process architecture to the DLL.

```c
#include <stdint.h>

int32_t osk_supported_collectors(void);
int32_t osk_create(int32_t kind, const uint8_t *options, int32_t length, int64_t *handle);
int32_t osk_start(int64_t handle);
int32_t osk_read(int64_t handle, uint8_t *buffer, int32_t capacity);
int32_t osk_stop(int64_t handle);
int32_t osk_destroy(int64_t handle);
```

| Export                                 | Arguments and result                                                                                                                                                                                                                             |
| -------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `osk_supported_collectors`             | Takes no arguments. Returns a bitmask with Mouse = 1, Window = 2, Session Activity = 4, Keyboard Activity = 8.                                                                                                                                   |
| `osk_create`                           | Takes a 32-bit kind, UTF-8 JSON pointer, 32-bit byte length, and pointer to a signed 64-bit output handle. Pass null and length zero for defaults.                                                                                               |
| `osk_start`, `osk_stop`, `osk_destroy` | Each takes a signed 64-bit handle. Stop leaves queued events available for reading. Destroy releases the handle.                                                                                                                                 |
| `osk_read`                             | Takes a handle, writable byte pointer, and 32-bit capacity. Returns zero if empty or the number of bytes in the next UTF-8 JSON event, without a terminator. If the size exceeds capacity, retry with a larger buffer to consume the same event. |

For `osk_create`, pass a single collector kind. Use the bitmask only when
querying availability. `length` is the UTF-8 byte count from 0 through 65,536,
excluding any terminator. `handle` must point to writable storage. Use the
returned handle for subsequent calls in the same process.

For `osk_read`, pass the buffer size in bytes. A null buffer with capacity zero
queries the next event size without consuming it. A positive result consumes
the event only if it fits. Decode exactly the returned bytes as UTF-8 JSON.
An empty queue returns immediately. Use one reader per handle. Each handle
queues up to 1,024 events and drops the oldest queued event when full.

| Status | Meaning                                                                                                    |
| ------ | ---------------------------------------------------------------------------------------------------------- |
| `0`    | Lifecycle operation succeeded, read queue is empty, or no collectors are supported, depending on the call. |
| `-1`   | Invalid argument, collector kind, JSON configuration, or handle.                                           |
| `-2`   | The platform does not support the requested collector.                                                     |
| `-3`   | The collector or native operation failed.                                                                  |

## JSON configuration

Pass a UTF-8 JSON object with camel-case property names. Omitted keys use
collector defaults. Unknown keys are rejected. The defaults below are for
the DLL. The Python examples supply their own configurations.

| Collector        | Type             | Keys and defaults                                                                                                                         |
| ---------------- | ---------------- | ----------------------------------------------------------------------------------------------------------------------------------------- |
| Mouse            | Boolean          | `clicks`, `doubleClicks`, `scroll`, and `applicationName` default to true. `movement`, `coordinates`, and `windowTitle` default to false. |
| Window           | Boolean          | `focus`, `minimize`, `restore`, and `applicationName` default to true. `open`, `close`, `processId`, and `windowTitle` default to false.  |
| Mouse and Window | Array of strings | `ignoredApplicationNames` and `ignoredWindowTitleContains` both default to empty arrays.                                                  |
| Session Activity | Integer          | `thresholdSeconds` defaults to 60. Accepted range is 1 through 3,600.                                                                     |
| Session Activity | Boolean          | `recordLock` and `recordSleep` both default to false.                                                                                     |

Enable at least one Mouse event type (`clicks`, `doubleClicks`, `scroll`,
`movement`) or Window event type (`focus`, `open`, `close`, `minimize`,
`restore`) when configuring the corresponding collector. See the
[Collector Reference](collector-reference.md) for event payloads, filter
matching rules, and field availability.

Keyboard Activity uses kind `8`, also the availability bit for this collector.
The Windows and macOS availability mask is `15`. Its JSON options are:

| Key                     | Type             | Default | Behavior                                                        |
| ----------------------- | ---------------- | ------- | --------------------------------------------------------------- |
| `intervalSeconds`       | Integer          | 5       | Counting interval from 1 to 60 seconds.                         |
| `includeEmptyIntervals` | Boolean          | false   | Emit counts of zero for empty intervals.                        |
| `selectedKeys`          | Array of strings | Empty   | Adds separate counts for supported key names.                   |
| `preciseLogging`        | Boolean          | false   | Emit an event per press. Only selected keys include a key name. |

The collector observes the current interactive desktop on Windows and macOS after start.
On macOS, grant Input Monitoring to the application hosting the collector.
See the [supported key names](collector-reference.md#keyboard-activity).

Use the native library that matches the host process's platform and architecture. Linux is not currently supported.

On macOS, Mouse Activity is available as kind 1. Allow Input Monitoring for the host application and Accessibility if you use foreground application or title fields or filters.
