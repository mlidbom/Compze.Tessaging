# Building, testing and releasing

`README.md`, at the repository's root, says how to build, test and release, all through the C-* commands in `DevScripts/`.
Read it before you do any of it. Two things it doesn't say:

- **The full suite runs in CI, not on this machine.** Here, run filtered tests: `C-Test -Filter <filter>`. To have the full
  suite run on your branch, push it and start CI: `gh workflow run ci.yml --ref <branch>`.
- **A merge that differs from a commit that passed CI only in `.aigents/**` needs no CI run of its own.** Nothing there is
  built, tested or packed. Check it before you push the merge: `git diff --stat <passed commit> <merge>`.
