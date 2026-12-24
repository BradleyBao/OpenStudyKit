# Release a component

Once the workflow is on the default branch, open **Actions → Build release draft → Run workflow**. Select the source branch and fill in:

| Input        | Example                                  |
| ------------ | ---------------------------------------- |
| Component    | `studio`, `participant`, or `collectors` |
| Version      | `0.1.0-alpha.1`                          |
| Release name | `OpenStudyKit Studio Alpha 1`            |

Click **Run workflow**. After it succeeds, open **Releases**, review the draft and its three ZIPs for Windows x64, Intel Mac, and Apple silicon Mac, then publish it. Participant also includes a Windows x64 `-setup.exe`. Each component has its own tag, such as `participant/v0.1.0-alpha.1`. Versions with a suffix such as `-alpha.1` are marked as prereleases.

Studio and Participant ship with the .NET runtime. On macOS, extract the ZIP, move `Studio.app` or `Participant.app` to **Applications**, and open it from Finder. The current macOS releases are not notarized, so Gatekeeper may still warn on first launch. Participant's enabled collectors may require Input Monitoring or Accessibility in macOS System Settings. The collectors ZIP contains a `.dll` on Windows or a `.dylib` on macOS.

## Install or upgrade Participant on Windows

Run `OpenStudyKit-participant-<version>-win-x64-setup.exe` to install for the current user without administrator rights. The installer is unsigned. It adds a Start menu shortcut and an entry in **Settings → Apps → Installed apps**.

To migrate from the ZIP or upgrade an installation, choose **Quit Participant** from the system tray before running the new installer. Then open Participant from Setup or the Start menu to resume an eligible study and refresh its sign-in entry. Installation and uninstallation leave existing study data and consent under `%LOCALAPPDATA%\OpenStudyKit\Participant`. New versions are downloaded and installed manually.

To build the installer locally on Windows, install Inno Setup 6.3 or newer and run from the repository root:

```powershell
$version = '0.1.0-alpha.1'
dotnet publish Participant/Participant.csproj -c Release -r win-x64 --self-contained -o artifacts/participant-win-x64 "-p:Version=$version"
./scripts/build-participant-installer.ps1 -Version $version -PublishDirectory artifacts/participant-win-x64
```

## Publish a revision of an active offline study

Edit the existing project in Studio, enter revision notes, and export a new signed `.osk`. Studio keeps the study ID and signs the revision number and its predecessors with the project’s persistent signing key. Back up Studio’s project data, `study-signing-keys` and `package-exports` together; distribute the `.osk`, never the private key.

In Participant, open the active study and choose **Review study update**. Keep the original duration, weekly schedule and data destination. Participant displays a comparison and requests consent for new or changed collection and research terms. The study and its original start time are retained; an already paused study remains paused. During an active recording, accepting the update ends the current recording segment before starting another. Declining leaves the current revision running under its existing consent.

Packages exported before numbered revisions used a different signing key for each export. For the first update from one of these packages, send the complete signing fingerprint shown in Studio to the participant through an established contact channel separately from the package, along with its four-digit code if required. After this transition, Participant verifies the signing key and signed revision history against its current package.

Existing data remains in its old location. CSV data is grouped by package fingerprint, and SQLite recordings from revised packages are grouped by revision number under the session’s `revisions` directory. Participant preserves each previous signed enrollment in `study-revision-history` and keeps the consent receipts with the revision number, activation timestamp and prior receipt ID.
