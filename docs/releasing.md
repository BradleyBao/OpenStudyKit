# Release a component

Once the workflow is on the default branch, open **Actions → Build release draft → Run workflow**. Select the source branch and fill in:

| Input        | Example                       |
| ------------ | ----------------------------- |
| Component    | `studio` or `collectors`      |
| Version      | `0.1.0-alpha.1`               |
| Release name | `OpenStudyKit Studio Alpha 1` |

Click **Run workflow**. After it succeeds, open **Releases**, review the draft and its Windows x64 ZIP, then publish it. Each component has its own tag, such as `studio/v0.1.0-alpha.1` or `collectors/v0.1.0-alpha.1`. Versions with a suffix such as `-alpha.1` are marked as prereleases.

Participant can be added as a third choice when its project exists.
