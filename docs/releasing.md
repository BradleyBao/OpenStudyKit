# Release a component

Once the workflow is on the default branch, open **Actions → Build release draft → Run workflow**. Select the source branch and fill in:

| Input        | Example                       |
| ------------ | ----------------------------- |
| Component    | `studio` or `collectors`      |
| Version      | `0.1.0-alpha.1`               |
| Release name | `OpenStudyKit Studio Alpha 1` |

Click **Run workflow**. After it succeeds, open **Releases**, review the draft and its three ZIPs for Windows x64, Intel Mac, and Apple silicon Mac, then publish it. Each component has its own tag, such as `studio/v0.1.0-alpha.1` or `collectors/v0.1.0-alpha.1`. Versions with a suffix such as `-alpha.1` are marked as prereleases.

Studio ships as a self-contained executable on each platform. On macOS, extract the ZIP and run `./Studio` from the extracted directory. The collectors ZIP contains a `.dll` on Windows or a `.dylib` on macOS.

Participant can be added as a third choice when its project exists.
