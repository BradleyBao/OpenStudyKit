# Collector Reference

This reference covers collector configuration, defaults, event types, output fields, and platform availability. For build instructions and Python examples, see the [native collectors guide](native-collectors.md).

## Availability and defaults

| Source            | Studio Playground                   | Research project option | Native API kind |
| ----------------- | ----------------------------------- | ----------------------- | --------------- |
| Window Activity   | Windows and macOS                   | Yes                     | 2               |
| Mouse Activity    | Windows and macOS                   | Yes                     | 1               |
| Session Activity  | Windows, macOS                      | Yes                     | 4               |
| Experiment timer  | Windows, macOS, Linux               | Yes                     | —               |
| Keyboard activity | Windows and macOS                   | Yes                     | 8               |
| OpenStudyLog      | System events, displayed by default | —                       | —               |

Studio starts with the collectors unchecked in both the project wizard and Playground. The defaults below apply when a collector is enabled and its individual options have been left at their defaults. The native API requires an explicit start after creation. The current native build targets Windows x64.

Configuration keys in the Window and Mouse tables take JSON Booleans, except for the two filter keys, which take arrays of strings. Leaving a key out uses its default. The event timestamp is part of every record and has no toggle.

## Common event format

| JSON field    | Type                 | Presence | Meaning                                                                                           |
| ------------- | -------------------- | -------- | ------------------------------------------------------------------------------------------------- |
| `collectorId` | string               | Always   | Collector or system source ID                                                                     |
| `eventType`   | string               | Always   | Event identifier listed under each source                                                         |
| `timestamp`   | UTC date-time string | Always   | Time the software published the event, or received the OS notification for lock and power markers |
| `data`        | object               | Always   | String-valued fields specific to the event. Can be empty.                                         |

Numeric and Boolean values inside `data` are strings. Treat timestamps as observation times. Polling, OS callbacks and background queues can delay observation. Optional context fields can be absent if Windows cannot resolve them. The native interface queues up to 1,024 events per handle and discards the oldest queued event when full.

Privacy risk levels below are qualitative. Session timestamps can reveal activity patterns. Coordinates can reveal interaction locations. Window titles can contain document names or personal information.

A native scroll event has this shape when the application name is available and coordinates are disabled.

```json
{
  "collectorId": "mouse-activity",
  "eventType": "scroll",
  "timestamp": "2026-12-06T03:15:42.120+00:00",
  "data": {
    "wheelDelta": "120",
    "applicationName": "notepad"
  }
}
```

## Window Activity

Source ID `window-activity`. Windows reports foreground changes and window lifecycle notifications. At least one of `focus`, `open`, `close`, `minimize`, or `restore` must be enabled.

| Configuration key            | Studio option                 | Default    | Event or field         | Privacy risk level |
| ---------------------------- | ----------------------------- | ---------- | ---------------------- | ------------------ |
| `focus`                      | Foreground window changes     | On         | `focus`                | Medium             |
| `open`                       | Window created                | Off        | `open`                 | Medium             |
| `close`                      | Window destroyed              | Off        | `close`                | Medium             |
| `minimize`                   | Window minimized              | On         | `minimize`             | Low to medium      |
| `restore`                    | Window restored               | On         | `restore`              | Low to medium      |
| `applicationName`            | Window owner application name | On         | `data.applicationName` | Medium             |
| `processId`                  | Process ID                    | Off        | `data.processId`       | Medium             |
| `windowTitle`                | Window title                  | Off        | `data.windowTitle`     | High               |
| `ignoredApplicationNames`    | Ignore application names      | Empty list | Drops matching events  | —                  |
| `ignoredWindowTitleContains` | Ignore titles containing      | Empty list | Drops matching events  | —                  |

- `focus` reports the window that became foreground.
- `open` reports creation of a top-level window. Creation can occur before the window becomes visible.
- `close` reports destruction of a top-level window whose creation was seen during this run. A window already open at startup can therefore have no corresponding destruction event.
- `minimize` and `restore` report Windows minimize start and end notifications.
- `applicationName` contains the owning process name. `processId` contains its numeric Windows process ID as a string. `windowTitle` contains the title when readable. Destruction events use the context captured at creation.

Playground displays `open` and `close` as `created` and `destroyed`. Raw events retain the IDs in the table.

## Mouse Activity

Source ID `mouse-activity`. At least one of `clicks`, `doubleClicks`, `scroll`, or `movement` must be enabled.

| Configuration key            | Studio option                       | Default    | Event or field         | Privacy risk level |
| ---------------------------- | ----------------------------------- | ---------- | ---------------------- | ------------------ |
| `clicks`                     | Mouse clicks                        | On         | `click`                | Low to medium      |
| `doubleClicks`               | Double-click                        | On         | `double-click`         | Low to medium      |
| `scroll`                     | Wheel scroll                        | On         | `scroll`               | Low to medium      |
| `movement`                   | Pointer movement                    | Off        | `move`                 | Medium to high     |
| `coordinates`                | Pointer coordinates (X, Y)          | Off        | `data.x`, `data.y`     | Medium to high     |
| `applicationName`            | Foreground application name         | On         | `data.applicationName` | Medium             |
| `windowTitle`                | Window title                        | Off        | `data.windowTitle`     | High               |
| `ignoredApplicationNames`    | Ignore foreground application names | Empty list | Drops matching events  | —                  |
| `ignoredWindowTitleContains` | Ignore foreground titles containing | Empty list | Drops matching events  | —                  |

- Click detection uses left, right, and middle button presses. A qualifying second press of the same button produces `double-click` when enabled. Qualification uses Windows timing and distance limits. The first press can already have produced `click`.
- Vertical and horizontal wheel input both produce `scroll`. Every scroll event includes a signed integer `data.wheelDelta` as a string. The output has no separate wheel axis or button field.
- `x` and `y` are integer screen coordinates in pixels. Pointer movement can be enabled without coordinate output.
- Application name and title refer to the foreground window associated with the input. Its handle is captured when the input arrives and the context is resolved during processing.
- On macOS, allow Input Monitoring for the host application. Foreground context uses Accessibility and is resolved when the event is processed. Double-clicks use the system click count. Coordinates are Quartz display points. The mouse hook uses a bounded queue of 1,024 input records and can discard older records under load.

### Filter matching

Both Window and Mouse accept one entry per line in Studio, or string arrays in native JSON. Application names match exactly after trimming whitespace and removing an optional `.exe` suffix. Title rules match substrings. Both matching modes ignore case. Any matching rule suppresses the entire event. Filtering can inspect application names or titles with the corresponding output field disabled. Missing context cannot match a rule.

## Session Activity

Studio displays **Session Activity** and uses `session-activity` in Playground activity lines. The raw collector ID is `idle-activity`. The collector uses the operating system’s session idle time. On macOS, lock state is sampled and sleep and wake are reported through IOKit.

| Studio option            | Native JSON key    | Default | Accepted values              | Effect                                                                  |
| ------------------------ | ------------------ | ------- | ---------------------------- | ----------------------------------------------------------------------- |
| Idle threshold (seconds) | `thresholdSeconds` | 60      | Whole number from 1 to 3,600 | Idle begins once observed time since last input reaches the threshold   |
| Lock and unlock          | `recordLock`       | Off     | Boolean                      | Reports lock notifications and suspends state sampling while locked     |
| Sleep and resume         | `recordSleep`      | Off     | Boolean                      | Reports power notifications and suspends state sampling while suspended |

| Event type             | Condition                                         | Data fields             |
| ---------------------- | ------------------------------------------------- | ----------------------- |
| `active`               | Observed inactivity is below the threshold        | `secondsSinceLastInput` |
| `idle`                 | Observed inactivity is at or above the threshold  | `secondsSinceLastInput` |
| `locked`, `unlocked`   | Screen lock or unlock with lock recording enabled | Empty                   |
| `suspended`, `resumed` | System sleep or wake with sleep recording enabled | Empty                   |

The collector emits an initial state, then samples approximately every 500 ms and emits state changes. After a tracked interruption it emits a fresh state once sampling can resume. `secondsSinceLastInput` is expressed in seconds with three decimal places. The threshold is a classification rule. Its event timestamp is the observation time, so exact transition times and interval totals require care in analysis.

Session state, lock and power markers carry low to medium privacy risk because they describe patterns of device use. The threshold itself is a configuration value.

## Experiment timer

Source ID `timer`. When enabled, the timer emits an `elapsed` event on each tick. `data.elapsedSeconds` measures elapsed time since that timer instance started using a monotonic clock. It is formatted with three decimal places. The managed API accepts a positive interval and defaults to one second. Studio exposes the timer as a single on/off option.

## OpenStudyLog

Source ID `OpenStudyLog`. This system source reports lifecycle diagnostics when the host runs a collector through `CollectorRun`. Playground displays the source by default. Its checkbox controls the display of subsequent system events. The native DLL directly calls collector methods and its event stream has no OpenStudyLog entries.

| Event type          | When emitted                                                | Additional data fields            |
| ------------------- | ----------------------------------------------------------- | --------------------------------- |
| `collector-started` | Start returns successfully                                  | —                                 |
| `collector-stopped` | Stop returns successfully                                   | `reason`                          |
| `collector-error`   | Start or stop throws, or an observed background task faults | `phase`, `errorCode`, `isRunning` |

Every entry includes `data.collector_id` for the target collector and `data.runtime_id` for the GUID assigned to that run attempt. A configuration restart uses a new GUID. Playground stop reasons include `manual`, `configuration-changed`, and `playground-closed`. Error phases are `start`, `stop`, and `runtime`. `errorCode` holds the exception type or a `win32-<number>` code. `isRunning` is the current value reported by the collector as a string. Background fault reporting currently observes the Timer, Mouse and Session Activity tasks exposed through the collector interface.

## Keyboard activity

Source ID `keyboard-metadata`. Studio Playground and Participant can count key-down notifications across the current desktop session on Windows and macOS, including repeats delivered by the OS. macOS requires Input Monitoring when the operating system blocks access; protected input may be unavailable. Each completed interval can emit a `keyboard-activity` event with `data.pressCount` as an integer string. Partial intervals are discarded on stop.

| Option                  | Default   | Privacy risk  | Behavior                                                                                                                                                                        |
| ----------------------- | --------- | ------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Counting interval       | 5 seconds | Low to medium | Whole number from 1 through 60 seconds. Shorter intervals reveal more timing detail.                                                                                            |
| Include empty intervals | Off       | Low to medium | Emits zero counts for intervals without input.                                                                                                                                  |
| Selected keys           | Empty     | Medium        | Adds an interval count in `data["pressCount.<key>"]` for each selected key.                                                                                                     |
| Precise logging         | Off       | High          | Emits an additional timestamped `key-pressed` event for each key-down notification. Its `data.key` field appears only when the key was selected. Other presses have empty data. |

Enter names separated by commas or newlines. Matching ignores case. Output uses the spelling below.

- Modifiers: `LeftAlt`, `RightAlt`, `LeftCtrl`, `RightCtrl`, `LeftShift`, `RightShift`. The alias `Alt` selects both Alt keys.
- Control keys: `Enter`, `Escape`, `Tab`, `Insert`, `Delete`, `Back` (Backspace).
- Navigation: `Up`, `Down`, `Left`, `Right`, `Home`, `End`, `PageUp`, `PageDown`.
- Function keys: `F1`, `F2`, `F3`, `F4`, `F5`, `F6`, `F7`, `F8`, `F9`, `F10`, `F11`, `F12`.

The supported names are limited to the list above and depend on the physical keys and events the operating system exposes. On macOS, Option corresponds to `Alt` and Return to `Enter`. Printable keys contribute to the total count and produce anonymous events with precise logging enabled. Project configurations save these options. The native DLL exposes Windows keyboard input.
