# Compze.Tessaging

[Compze](https://github.com/mlidbom/Compze)'s tessaging: endpoints that send each other tevents, tommands and tueries, routed by
their .NET types, on one machine or across several, with exactly-once delivery in order where an application asks for it. The
documentation is on [compze.net](https://compze.net/docs/tessaging/introduction.html).

| Package | What it is |
|---|---|
| Compze.Tessaging | Endpoints and the engine that delivers tessages: the tessage bus, typermedia, discovery, the transports over named pipes and TCP, and the pure client. |
| Compze.Tessaging.Abstractions | The types an application's tessages derive from, with the analyzer that checks how they are declared. What a subsystem's published API needs, without the engine. |
| Compze.Tessaging.MicrosoftSql, .MySql and .PostgreSql | Where an exactly-once endpoint stores its inbox and outbox: SQL Server, MySQL or PostgreSQL. |
| Compze.Hosting | Hosts endpoints in a process, and lets them discover each other on one machine or across several. |
| Compze.Tessaging.Hosting.Testing | Hosts an application's endpoints in its tests. |
| Compze.Hosting.Testing | Pooled test databases for a container that an application's tests compose. |

Each package's own README.md, in `src/<package>`, says how to use it, and its CHANGELOG.md what changed in each version. Every
release publishes all of them, at the one version in `CompzeVersion.props`, and each requires the others at exactly that version.
Their releases up to 0.116.0-alpha, in December 2026, were made from Compze.

Nothing here depends on Compze.Teventive or Compze.DocumentDb, which build on these packages.

## Building and testing

The development commands, the C-* commands, build, test and release the repository. In PowerShell 7, at the root of a checkout:

```powershell
. ./load-development-commands.ps1   # imports this checkout's C-* commands
C-Build                             # builds, and counts the warnings in every project
C-Test                              # builds, runs every specification, and names each that failed
C-Get-Commands                      # lists the commands; Get-Help <command> -Full says all of each
```

They are in `DevScripts/`. The .NET SDK that `global.json` names is required.

The specifications marked `[PCT]` run once for each combination of database, DI container and transport that
`src/TestUsingPluggableComponentCombinations` lists, which the first build makes from the example beside it. `C-Test` can run them on
others, and only some of the specifications:

```powershell
C-Test -Combinations 'PgSql:Microsoft:NamedPipes', 'MsSql:Autofac:Tcp' -Filter 'FullyQualifiedName~ExactlyOnce'
```

Their databases are SQL Server, MySQL and PostgreSQL databases that a [DbPool](https://github.com/mlidbom/Compze.DbPool) service
lends, at 127.0.0.1:7531 unless the build sets `CompzeDbPoolService`.

[CI](.github/workflows/ci.yml) runs every specification on every pair of database, container and transport, on Linux and Windows. It runs on each push
to main. On another branch, start it by hand: `gh workflow run ci.yml --ref <branch>`.

`C-Compare-PublicApi` lists what a branch changes in the packages' public API.

## Releasing

1. Describe each change that a package's users notice under `## Unreleased` at the top of the package's CHANGELOG.md, as part of the
   change.
2. On a branch that has all of main, `C-Prepare-Release` raises the version and gives the changelogs' notes its heading.
   `C-SimulateRelease` then packs everything, checks it as publishing will, and shows the release notes. `C-Build-Website` checks
   the links in the pages, which nothing else does before the packages are out. Commit and push.
3. `C-Verify-ReleaseCommit` waits for a CI run of the pushed commit to pass. Fast-forward main to that commit. If main has changed
   meanwhile, merge it first. The merge needs no CI run of its own if it changes only `.aigents`.
4. `C-Release -Commit <full SHA>` starts the workflow [Publish](.github/workflows/publish.yml), and waits until the shared feed,
   nuget.compze.net, serves the packages and each has its GitHub release and tag.

`C-Pack` packs a trial version, for a consumer to try a change before its release.

## The pages on compze.net

The project Compze.Tessaging.Website, in `website`, is this repository's part of compze.net: the pages on Tessaging and Typermedia, each with its
sample C# beside it, which the project compiles. It is laid out as the site is, and `compze.net-pages.json` says which of its folders the site gets.
The rest of the site, such as Concepts and the navigation, is in [Compze.Website](https://github.com/mlidbom/Compze.Website), which assembles it.

- **To check a change,** `C-Build-Website` builds the site with this checkout's pages, and fails on a broken link in them.
  `C-Build-Website -Serve` also shows it.
- **A release publishes its pages.** So change a page in the commit that changes what it describes.
- **To publish a correction between releases,** make it on a branch from the last release's tag, push the branch, and run
  `gh workflow run publish-pages.yml --ref <branch>`. Merge it into main too, or the next release takes the correction back.

## Testing across machines

The specifications run on one machine. [The across-machines lab](dev_docs/across-machines-lab.md) tries endpoints between a virtual
machine and its host.

## License

Apache-2.0: see LICENSE.txt.
