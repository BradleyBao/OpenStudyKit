# OpenStudyKit — Project Overview & Development Context

## 1. Project Introduction

**Project Name:** OpenStudyKit

**Project Type:** Cross-platform Desktop Research Experiment Management & Execution Platform

**Project Description:**

OpenStudyKit is an extensible, cross-platform desktop research toolkit designed to help researchers create, configure, distribute, control, and manage human-computer interaction (HCI) experiments.

The primary goal is NOT simply to collect desktop activity data. Instead, OpenStudyKit aims to provide an integrated infrastructure for the entire research experiment workflow, from experiment configuration and participant consent to experiment execution, behavioral data collection, and data export.

The platform should be reusable across different HCI and behavioral research projects, rather than being limited to one particular experiment, such as Cyberoception.

## 2. Core Concept: Two Independent Applications

OpenStudyKit will consist of two primary desktop applications.

### A. OpenStudyKit Studio — Researcher Edition

Used by researchers to design and manage experiments.

Planned functionality:

- Create and manage research experiments.
- Configure experiment parameters and conditions.
- Select and configure data collection modules (Collectors).
- Configure questionnaires and surveys.
- Configure task duration, deadlines, and experiment flow.
- Manage participants and experiment sessions.
- Generate participant information sheets and informed consent documents.
- Package and distribute experiment configurations.
- Start, pause, resume, and terminate experiments.
- Monitor participant experiment status.
- Receive and manage collected research data.
- Export experimental data.

### B. OpenStudyKit Participant — Participant Edition

Used by research participants to receive and execute experiments.

Planned functionality:

- Import experiment packages.
- Verify experiment package authenticity and integrity.
- Display experiment introduction and researcher information.
- Present informed consent documents.
- Explain individual data collection modules.
- Ask participants to explicitly agree to applicable data collection.
- Check required operating system permissions.
- Execute experimental tasks.
- Display experiment progress and remaining time.
- Support pause, resume, and termination according to the experiment configuration.
- Store collected data locally and securely.
- Synchronize or export data according to the experiment's distribution mode.

The two applications should share common libraries but have separate user interfaces and responsibilities.

## 3. Experiment Configuration and Distribution

Researchers should be able to configure experiments through Studio and distribute them to participants.

An experiment configuration may contain:

- Experiment ID and version.
- Research title and description.
- Researcher/contact information.
- Experiment conditions.
- Task definitions.
- Time limits and deadlines.
- Randomization rules.
- Enabled Collectors.
- Data collection schemas.
- Questionnaires and survey schedules.
- Consent documents.
- Data retention and handling information.
- Experiment execution rules.

### Experiment Package

Proposed file extension: `.osk`

An experiment package could contain:

- `manifest.json`
- `experiment.json`
- `consent/`
- `surveys/`
- `assets/`
- `signature.sig`

The package should support cryptographic integrity and authenticity verification.

Important security distinction:

- Hashing: detects changes to package contents.
- Digital signatures: verify package authenticity and integrity.
- Encryption: protects confidentiality when necessary.

Potential signature algorithm: Ed25519.

The Participant application should reject invalid or modified signed packages.

Signing keys must not be embedded in distributed experiment packages.

The exact package format and cryptographic implementation remain to be designed.

## 4. Consent and Permission Management

One of the important features is an integrated Consent and Permission Management system.

Participant first shows its [software agreement](../Participant/Agreement/software-agreement.txt). On Windows and macOS, accepting background operation and launch at sign-in is required to use Participant. Sign-in uses the current user's Windows startup registry entry or macOS LaunchAgent. An updated agreement requires renewed acceptance. Withdrawing the agreement in **Software settings** removes the entry and quits Participant.

Two concepts must be distinguished:

### Research Consent

Participants should understand and agree to the research participation and applicable data processing.

### Operating System Permissions

Some Collectors may require operating system permissions, such as macOS Accessibility permissions.

Research consent does not automatically grant operating system permissions.

The Participant application should present data collection information in a clear and granular way.

Example:

| Collector       | Data Collected                                |
| --------------- | --------------------------------------------- |
| Window Activity | Foreground application changes and timestamps |
| Mouse Activity  | Click and scroll events                       |
| Editor Activity | Editing operation events                      |
| Global Keyboard | Optional keyboard event metadata              |
| Webcam          | Optional camera data                          |

The application should:

- Explain what each Collector collects.
- Explain what it does NOT collect.
- Explain why the data is needed.
- Require explicit participant agreement where applicable.
- Request operating system permissions only when necessary.
- Support optional Collectors where the research design allows.
- Prevent unauthorized data collection.
- Record the consent document version and consent history.

Participant bundles four collector agreement templates under [`Participant/Consent`](../Participant/Consent). To update one, edit its `.txt` file (title on the first line, agreement below), then rebuild and republish Participant. The app uses the signed study settings to render only the agreements for enabled collectors. A line starting with `{{?DoubleClicks}}` appears when that option is on; `{{!DoubleClicks}}` appears when it is off. A value token such as `{{IdleThresholdSeconds}}` inserts the configured value. The experiment timer is disclosed in the study summary when enabled. The local receipt records the template hash, rendered agreement hash, and acceptance time once the participant accepts the separate research agreement.

After final research consent is saved, Participant starts the enabled collectors for the signed duration or waits for the next weekly session in local time. It saves a copy of the active signed package and restores it when reopened if the package still matches the saved consent. **Pause study** and collector errors leave the study paused across restarts. **Continue study** retries collector startup in the current or next eligible collection window, within the original deadline or schedule. **Quit Participant** suspends collection while the app is closed; **Stop study** ends the enrollment.

Each signed `.osk` configured for CSV storage has one `events.csv` under `studies/<study-id>/packages/<package-fingerprint>` in Participant's local application data. Reopening the same package appends to that file, and each row's `sessionId` links to its consent receipt. SQLite files remain grouped by consent receipt session. Both formats use `collectorId`, `eventType`, `timestamp`, and JSON `data` fields. Earlier CSV files stay in their original locations. Studies that require remote storage cannot start because no upload protocol is implemented.

### Questionnaires

Select **Use an external questionnaire link** to send participants to an HTTPS survey in their browser. Set the skip and confirmation countdown to 1–30 seconds (default 5). **Skip** is delayed when the prompt or form opens. **Already answered** becomes available after the participant opens the link and waits again. This saves a self-reported completion record, while the survey provider receives the answers. The window can still be closed immediately. To try this flow, paste a link into the optional link field in the Studio Playground questionnaire simulator.

Choose how Participant presents a due questionnaire. **Participant notification** shows a small reminder with an **Answer now** button and is the default for existing studies. **System notification** uses a Windows notification-area message or macOS Notification Center. On Windows, selecting the notification opens the form. On macOS, open Participant and select **Open pending questionnaire**. That button also provides access when the OS suppresses the notification. **Open questionnaire window** and **Open questionnaire full screen** show the form immediately. Both can interrupt other work, so use them only when the study requires immediate presentation. Participants can skip or close the form in any mode. Participant discloses the selected mode before study consent.

In Studio, open **Data collection → Include a questionnaire** when creating or editing a project. Leave the choices blank for a text question, or enter one choice per line. For an attention check, write the instruction in the prompt (for example, “For this question, select option 3”), mark it required, and enter the option number. Participant saves whether the response passed without telling the participant which choice was expected. Randomization changes question order, while option numbers stay fixed. Saving questionnaire edits requires a new signed `.osk`.

Use the repeat interval, a foreground application trigger, or both. Times are in minutes (60 minutes = one hour). The app trigger accepts a process name or a macOS bundle ID, and counts continuous foreground time while there has been input in the last 60 seconds. The trigger does not save a history of visited apps. Reminder clocks run during an active study window, reset after a study pause or restart, and do not queue additional reminders while one is open or snoozed. Participant keeps one pending questionnaire at a time. In-app reminders offer **Answer now**, **Skip**, and optional **Snooze**. It saves submissions as JSON in the study data directory's `questionnaires` subfolder, linked to the consent receipt by session ID.

### Consent Snapshot

For each participant session, record:

- Consent document version.
- Enabled Collectors.
- Consent decisions.
- Consent timestamps.
- Relevant experiment configuration version.

Consent documents can be generated automatically from the experiment configuration and Collector data schemas.

However, generated documents are drafts. Researchers must review them and follow their institution's ethics review procedures.

OpenStudyKit must not claim that an experiment is ethically approved simply because its consent workflow has been completed.

## 5. Data Collection Architecture — Collector System

Data collection should be modular and extensible.

Each Collector is responsible for one specific category of behavioral data.

Potential Collectors:

| Collector                      | Function                                  |
| ------------------------------ | ----------------------------------------- |
| Window Collector               | Foreground window/application changes     |
| Mouse Collector                | Mouse clicks and scrolling                |
| Keyboard Collector             | Optional global keyboard event metadata   |
| Editor Collector               | Editing operations without recording text |
| Application Activity Collector | Application usage duration                |
| Idle Collector                 | Inactivity detection                      |
| Survey Collector               | Questionnaire responses                   |
| Timer Collector                | Experiment timing                         |
| Webcam Collector               | Optional camera-based data collection     |

### Important Privacy Principles

- Global keyboard monitoring must NOT be enabled by default.
- Sensitive Collectors should be isolated from the core application.
- Prefer independent optional packages for sensitive Collectors.
- Never record actual typed text by default.
- Never collect clipboard contents by default.
- Avoid collecting unnecessary window titles, file paths, screenshots, or coordinates.
- Collectors must declare their data schemas, platform support, permissions, and collection behavior.
- Collectors should be started and stopped explicitly.
- The actual running configuration must match the participant's consent and applicable permissions.

Cross-platform UI support does not guarantee identical system-level data collection capabilities.

Platform-specific implementations may be necessary:

- Windows: Win32 APIs and WinEventHook.
- macOS: NSWorkspace and Accessibility APIs.
- Linux: X11 support and investigation of Wayland limitations.

## 6. Experiment Control and Communication

OpenStudyKit should eventually support researcher-controlled experiments.

Potential commands:

- Start
- Pause
- Resume
- Stop
- Abort
- Assign Condition
- Send Survey
- Request Status

Researchers should be able to monitor participant sessions.

However, remote control must be limited to predefined experiment commands.

The system must NOT provide arbitrary remote shell execution or unrestricted access to participants' computers.

### Potential Operating Modes

Two modes are under consideration:

1. Remote Real-Time Control:\
   Researchers control experiments through Studio, and Participant receives commands.
2. Autonomous Execution:\
   Researchers distribute a configuration package, and participants execute experiments independently.

A hybrid system supporting both modes may be desirable.

### Distribution Methods

Two methods are under consideration:

- Offline package distribution (`.osk`), such as email, cloud storage, or USB.
- Server-based distribution, where participants join experiments using an invitation code.

The exact communication and distribution architecture has not yet been finalized.

Potential technologies:

- ASP.NET Core.
- WebSocket.
- TLS.
- Session-specific authentication.
- Reliable event synchronization.
- Local buffering and recovery after network disconnection.

## 7. Proposed Technical Stack

### Desktop Framework

**Avalonia UI**

Target platforms:

- Windows
- macOS
- Linux

The initial development focus is desktop applications.

Mobile and browser support are not currently required.

### Programming Language

C# / .NET

### Framework Version

.NET 10 LTS.

### UI Architecture

MVVM.

### MVVM Toolkit

CommunityToolkit.Mvvm.

### Researcher and Participant Applications

Both applications will use Avalonia .NET MVVM App templates.

### Server

ASP.NET Core Web API, to be implemented when remote experiment management is developed.

### Potential Storage Technologies

- SQLite for local structured storage.
- JSON for configuration and event interchange.
- CSV for research data export.
- Additional formats can be considered later.

### Security

- Cryptographic hashing.
- Digital signatures.
- Encryption at rest where appropriate.
- TLS for remote communication.
- Participant/session authentication.
- Secure key management.

## 8. Proposed Solution and Project Structure

Use one Visual Studio Solution containing multiple independent Projects.

Proposed structure:

```arduino
OpenStudyKit/
│
├── OpenStudyKit.sln
│
├── apps/
│   ├── OpenStudyKit.Studio/
│   │   └── OpenStudyKit.Studio.csproj
│   │
│   └── OpenStudyKit.Participant/
│       └── OpenStudyKit.Participant.csproj
│
├── server/
│   └── OpenStudyKit.Server/
│       └── OpenStudyKit.Server.csproj
│
├── src/
│   ├── OpenStudyKit.Core/
│   │
│   ├── OpenStudyKit.Experiments/
│   │
│   ├── OpenStudyKit.Protocol/
│   │
│   ├── OpenStudyKit.Security/
│   │
│   ├── OpenStudyKit.Consent/
│   │
│   ├── OpenStudyKit.Permissions/
│   │
│   ├── OpenStudyKit.Storage/
│   │
│   └── Collectors/
│       ├── OpenStudyKit.Collectors.Abstractions/
│       ├── OpenStudyKit.Collectors.Windows/
│       ├── OpenStudyKit.Collectors.Linux/
│       └── OpenStudyKit.Collectors.MacOS/
│
├── tests/
│
├── templates/
│   ├── experiments/
│   ├── consent/
│   └── surveys/
│
├── docs/
│
└── README.md
```

Project responsibilities:

- Studio: Researcher desktop application.
- Participant: Participant desktop application.
- Server: Remote communication and session coordination.
- Core: Shared foundational models and abstractions.
- Experiments: Experiment configuration and execution logic.
- Protocol: Shared communication contracts.
- Security: Signing, verification, encryption, and security utilities.
- Consent: Consent models and document generation.
- Permissions: Platform permission abstractions and checks.
- Storage: Local data persistence and export.
- Collectors.Abstractions: Collector interfaces and metadata.
- Collectors.Windows/Linux/MacOS: Platform-specific implementations.

Not every library needs to be created immediately. Projects should only be separated when there is a meaningful responsibility or dependency boundary.

## 9. Development Roadmap

### Phase 1 — Foundation

- Create the Visual Studio Solution.
- Create Studio and Participant applications.
- Establish shared Core libraries.
- Implement basic experiment configuration.
- Implement experiment package creation and import.
- Implement package signing and verification.
- Implement Participant consent flow.
- Implement participant and session IDs.
- Implement experiment execution and timer.
- Implement local event storage.
- Implement JSON/CSV export.

### Phase 2 — Experiment Management

- Participant management.
- Experiment conditions.
- Random assignment.
- Experiment state management.
- Survey engine.
- Remote experiment control.
- Server communication.
- Network interruption recovery.

### Phase 3 — Behavioral Data Collection

- Window Collector.
- Mouse Collector.
- Editor Collector.
- Application Activity Collector.
- Optional Global Keyboard Collector.
- Platform permission management.
- Data quality validation.

### Phase 4 — Research Workflow

- Consent document generator.
- Multilingual templates.
- Consent Snapshot.
- Research project management.
- Data quality reports.
- Encryption and secure data management.
- More advanced export and analysis support.

Privacy and security boundaries must be established from Phase 1, even if advanced features are developed later.

## 10. Design Principles

OpenStudyKit should follow these principles:

1. **Privacy by Default** — Data collection must be minimized and explicitly configured.
2. **Modularity** — Collectors should be independent and extensible.
3. **Cross-Platform** — Support Windows, macOS, and Linux, while acknowledging platform-specific limitations.
4. **Researcher-Centric** — Make experiment configuration and management easier.
5. **Participant Transparency** — Participants must understand what is collected and why.
6. **Reproducibility** — Experiment configurations and versions should be identifiable and verifiable.
7. **Security** — Protect experiment packages, participant data, and communication.
8. **Extensibility** — Support different HCI research scenarios without hardcoding one particular experiment.
9. **Separation of Concerns** — Studio, Participant, Server, Core, and Collectors should have clear responsibilities.

Project philosophy:

"OpenStudyKit should provide researchers with a complete, modular, privacy-preserving infrastructure for designing, distributing, executing, and managing desktop-based HCI experiments."

## 11. Current Decisions and Open Questions

### Decisions Already Made

- Project name: OpenStudyKit (working name).
- Project category: Cross-platform desktop HCI research platform.
- Two separate desktop applications: Studio and Participant.
- One Visual Studio Solution with multiple Projects.
- Avalonia UI.
- .NET 10.
- MVVM architecture.
- CommunityToolkit.Mvvm.
- Desktop targets: Windows, macOS, Linux.
- Global keyboard monitoring is optional and must never be enabled by default.
- Experiment packages should support cryptographic signature verification.
- Consent and system permissions must be treated separately.

### Questions Still Requiring Design Discussion

1. Should remote real-time control or autonomous execution be the primary MVP mode?
2. Should `.osk` packages be ZIP-based archives or use another container format?
3. How should researcher signing keys be generated, stored, and distributed?
4. How should participant authentication work?
5. Should the Server be mandatory or optional?
6. What should the experiment configuration schema look like?
7. How should Collectors be loaded: compile-time dependencies, NuGet packages, or a runtime plugin system?
8. How should experiment conditions and randomization be represented?
9. How should participant withdrawal and data deletion work?
10. How should the platform handle differences in system-level permissions across Windows, macOS, and Linux?
11. What is the smallest useful MVP that can be completed and tested reliably?

## 12. Development Guidance for the Next Discussion

Please continue the discussion based on this project context.

Do not assume every proposed feature must be implemented in the MVP.

Prioritize architecture, security, modularity, and a realistic implementation sequence.

Challenge design decisions when necessary rather than simply agreeing with every idea.

Avoid overengineering the initial implementation.

The immediate objective is to establish a clean, maintainable .NET Solution architecture and then progressively implement the Studio and Participant applications.
