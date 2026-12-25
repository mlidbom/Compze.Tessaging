# Building, testing and releasing

`README.md`, at the repository's root, says how to build, test and release, all through the C-* commands in
`DevScripts/`. Read it before you do any of these. It doesn't mention two things:

- **The full suite runs in CI, not on this machine.** Here, run filtered tests: `C-Test -Filter <filter>`. To run the
  full suite on your branch, push it and start CI: `gh workflow run ci.yml --ref <branch>`.
- **A merge needs no CI run of its own if it differs only in `.aigents/**` from a commit that passed CI.** Nothing there
  is built, tested or packed. Check this before you push the merge: `git diff --stat <passed commit> <merge>`.
