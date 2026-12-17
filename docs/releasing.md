# Release a component

Once the workflow is on the default branch, open **Actions → Build release draft → Run workflow**. Select the source branch and fill in:

| Input        | Example                                  |
| ------------ | ---------------------------------------- |
| Component    | `studio`, `participant`, or `collectors` |
| Version      | `0.1.0-alpha.1`                          |
| Release name | `OpenStudyKit Studio Alpha 1`            |

Click **Run workflow**. After it succeeds, open **Releases**, review the draft and its three ZIPs for Windows x64, Intel Mac, and Apple silicon Mac, then publish it. Each component has its own tag, such as `participant/v0.1.0-alpha.1`. Versions with a suffix such as `-alpha.1` are marked as prereleases.

Studio and Participant ship with the .NET runtime. On macOS, extract the ZIP, move `Studio.app` or `Participant.app` to **Applications**, and open it from Finder. The current macOS releases are not notarized, so Gatekeeper may still warn on first launch. Participant's enabled collectors may require Input Monitoring or Accessibility in macOS System Settings. The collectors ZIP contains a `.dll` on Windows or a `.dylib` on macOS.
