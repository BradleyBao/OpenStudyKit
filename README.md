# OpenStudyKit

<img src="docs/assets/openstudykit-logo.svg" alt="OpenStudyKit logo" width="240">

A kit for researching purpose.

## Collectors

See the [Collector Reference](docs/collector-reference.md) for configuration defaults, required options, and event fields.

See the [native collectors guide](docs/native-collectors.md) for DLL builds, Python examples, and the C API.

### Functions

#### OpenStudyLog

Show OpenStudyKit events for collector starts, stops, and errors. Each entry identifies the collector and its run.

| Option            | Type    |
| ----------------- | ------- |
| Event timestamp   | Timing  |
| collector-started | Event   |
| collector-stopped | Event   |
| collector-error   | Event   |
| collector_id      | Context |
| runtime_id        | Context |

#### Window Activity

Foreground window and lifecycle events.

| Option                    | Type    | Privacy Risk Level |
| ------------------------- | ------- | ------------------ |
| Event timestamp           | Timing  | Low to medium      |
| Foreground window changes | Events  | Medium             |
| Window created            | Event   | Medium             |
| Window destroyed          | Event   | Medium             |
| Window minimized          | Event   | Low to medium      |
| Window restored           | Event   | Low to medium      |
| Application name          | Context | Medium             |
| Process ID                | Context | Medium             |
| Window title              | Context | High               |

This collector can be filtered via Window Event Filters:

- Ignore application names: ignore events from applications via matching applicationName.
- Ignore titles containing: ignore events from applications via checking keywords contained in titles.

#### Mouse Activity

Records selected clicks, double-clicks, wheel scrolling, and pointer movement, with optional coordinates and foreground window details.

| Option                   | Type                | Privacy Risk Level |
| ------------------------ | ------------------- | ------------------ |
| Mouse clicks             | Event               | Low to medium      |
| Double-clicks            | Event               | Low to medium      |
| Scroll                   | Event               | Low to medium      |
| Mouse movement           | Event               | Medium to high     |
| Mouse coordinates (X, Y) | Position            | Medium to high     |
| Application name         | Application Context | Medium             |
| Window title             | Window context      | High               |

This collector can be filtered via Mouse Event Filters:

- Ignore application names: ignore events from applications via matching applicationName.
- Ignore titles containing: ignore events from applications via checking keywords contained in titles.

#### Session Activity

Session input inactivity and state changes.

Idle threshold (seconds): threshold timeout, default 60 seconds.

| Option                   | Type      | Privacy Risk Level |
| ------------------------ | --------- | ------------------ |
| Idle threshold (seconds) | Undefined | Undefined          |
| Lock and unlock          | Event     | Undefined          |
| Sleep and resume         | Event     | Undefined          |

#### Keyboard Activity

Studio Playground and Participant can count key presses in the current desktop session on Windows and macOS. The [Collector Reference](docs/collector-reference.md#keyboard-activity) documents interval counts, selected keys, precise logging, and their privacy risk levels.

### Support Status

| Collector         | Windows | macOS | Plasma X11 | Plasma Wayland |
| ----------------- | ------- | ----- | ---------- | -------------- |
| Window Activity   | O       | O     | X          | X              |
| Mouse Activity    | O       | O     | X          | X              |
| Session Activity  | O       | O     | X          | X              |
| Keyboard Activity | O       | O     | X          | X              |

This table describes collector support in Studio and Participant. Session Activity includes active and idle detection, previously listed as **Presence**. See the [Collector Reference](docs/collector-reference.md#availability-and-defaults) for native API support; the native library currently exposes Keyboard Activity only on Windows.

- X: Either not supported or not implemented yet.
- P: Partially implemented.
- O: Implemented.

On macOS, Window Activity requires Accessibility permission. It detects focus, open, close, minimize, and restore for windows exposed through Accessibility. Changes that happen between polls may be missed.
