# OpenStudyKit

<img src="docs/assets/openstudykit-logo.svg" alt="OpenStudyKit logo" width="240">

A kit for researching purpose.

## How to install

Check your Operating System.

- [For Windows](#windows-x64)
- [For MacOS](#macos-x64--arm64)

### Windows x64

#### Participant

1. Go to [releases](https://github.com/BradleyBao/OpenStudyKit/releases)
2. Choose the latest windows version installer (such as OpenStudyKit-participant-0.2.3-beta.1-win-x64-setup.exe) and download
3. Double click the setup.exe to install
4. If User Account Control (UAC) is displayed, please click "Yes"
5. If Microsoft Defender SmartScreen is displayed, please choose "Run anyway"
6. Please follow the instruction from the installer and continue
7. After installation, open the app
8. Please read the aggreements carefully and continue
9. Receive the `osk` file and four digit number from researchers and continue with the research

### MacOS x64 / arm64

1. Go to [releases](https://github.com/BradleyBao/OpenStudyKit/releases)
2. Choose the latest MacOS version (such as OpenStudyKit-participant-0.2.0-beta.2-osx-x64.zip (Mac Intel) or OpenStudyKit-participant-0.2.0-beta.2-osx-arm64.zip (Mac Silicon)) and download
3. Double click to unzip the compressed file
4. Remove Quarantine flag from Mac using command `xattr -cr Participant.app` in the target folder (or `xattr -cr <Target_Path_To_App>`)
5. Move the Participant.app from current folder to Applications folder to install
6. Double click Participant.app to run
7. Please read the agreements carefully and continue
8. Receive the `.osk` file and four digit number from researchers and continue with the research

Two relevant permissions need to be granted under System Settings -> Privacy & Security

- Input Monitoring: lets the collector observe keyboard and mouse events while other apps are active.
- Accessibility: lets the collector use macOS accessibility APIs or intercept and modify input events.

Please click `+` to add Participant.app to the whitelist

## How to upgrade

Check your Operating System.

- [For Windows](#windows-x64)
- [For MacOS](#macos-x64--arm64)

### Windows x64

#### Participant

1. Go to [releases](https://github.com/BradleyBao/OpenStudyKit/releases)
2. Choose the latest windows version installer (such as OpenStudyKit-participant-0.2.3-beta.1-win-x64-setup.exe) and download
3. Double click the setup.exe to upgrade
4. If User Account Control (UAC) is displayed, please click "Yes"
5. If Microsoft Defender SmartScreen is displayed, please choose "Run anyway"
6. Please follow the instruction from the installer and continue
7. After installation, open the app
8. Please read the new aggreements carefully and continue if the aggreements have been updated

## Update the research plan

### Participant

This only applies to version larger than 0.2.2. Please upgrade Participant before update the research plan. 

1. Open the Participant
2. Click "Review study update"
3. Choose the latest `.sok` file sent from researcher
4. Please read carefully for what is updated in the research plan
5. (Optional) If the research plan was created before Studio v0.2.2, a signature needs to be provided by the researcher
6. Enter the new four-digit code from the researcher and continue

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

This table describes collector support in Studio and Participant. Session Activity includes active and idle detection, previously listed as **Presence**. The native library also exposes Keyboard Activity on Windows and macOS. See the [Collector Reference](docs/collector-reference.md#availability-and-defaults) for details.

- X: Either not supported or not implemented yet.
- P: Partially implemented.
- O: Implemented.

On macOS, Window Activity requires Accessibility permission. It detects focus, open, close, minimize, and restore for windows exposed through Accessibility. Changes that happen between polls may be missed.
