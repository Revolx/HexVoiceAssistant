# Contributing to Hex Voice Assistant

Pull requests are welcome, and the maintainer reviews and merges them. Sign off your commits under the DCO and accept the CLA when you open the pull request. This guide explains how.

By opening a pull request you agree to follow this guide and the [CLA](CLA.md). If you are not able to agree to the CLA, please open an issue to discuss the change before contributing.

## Before you start

- For a small fix or documentation change, open a pull request directly.
- For a larger change, a new UI page, a new dependency, or a change to release behavior, open an issue first so the approach can be agreed before you write a lot of code.
- Report security vulnerabilities privately as described in [SECURITY.md](SECURITY.md), not in a public issue or pull request.

## Development setup

You need Windows 10 or 11 x64 and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). The app is a single C# WinForms project with an xUnit test project. There are no scripts to run.

```text
dotnet test tests/HexVoiceAssistant.Tests/HexVoiceAssistant.Tests.csproj -c Release
```

For a single-file build like the release:

```text
dotnet publish src/HexVoiceAssistant/HexVoiceAssistant.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -o dist
```

To run a local build without touching your normal install, use a temporary data root and portable mode:

```text
$env:HEXVOICE_DATA_ROOT = "$env:TEMP\hex-dev"
dist\HexVoiceAssistant.exe --portable
```

On a first run with no saved acceptance, the app asks you to agree to the license before it starts. The [development guide](docs/DEVELOPMENT.md#developer-testing-overrides) lists the other isolated-testing environment variables, and [Testing](docs/TESTING.md) covers the quiet UI harness workflow.

## Code and design guidelines

- Keep the release a single self-contained WinForms EXE. Do not add PowerShell or batch scripts, and do not introduce a runtime dependency without discussing it first.
- Preserve the existing architecture: the GUI and voice engine share one process, commands are matched locally, and spoken text is never executed as a shell command.
- UI changes should use the shared theme palettes and custom controls so all seven themes keep working. Add or update tests when you change theme resolution or settings behavior.
- Keep controls keyboard-accessible and preserve the sidebar navigation, the Settings → Advanced location of Uninstall, and the first-run license agreement.
- Add or update unit tests for behavior changes. For UI changes, include a short manual test description in the pull request.
- Do not weaken the source-available Hex Voice Assistant License 2.0.0, the CLA, or the DCO requirement in the same pull request.
- Keep pull requests focused. Separate unrelated refactors from behavior changes where practical.

## Sign off your commits under the DCO

Every non-merge commit in a pull request must contain a `Signed-off-by:` line that matches the commit author or committer. The sign-off certifies the [Developer Certificate of Origin (DCO) 1.1](https://developercertificate.org/).

The simplest way is to create commits with `git commit -s` (or `git commit --signoff`):

```text
git commit -s -m "Describe your change"
```

This adds a line such as:

```text
Signed-off-by: Your Name <your-email@example.com>
```

Use your real name and an email address you control, and set it in Git before committing:

```text
git config user.name "Your Name"
git config user.email "your-email@example.com"
```

If a commit is missing sign-off:

- For the most recent commit:

  ```text
  git commit --amend --signoff --no-edit
  ```

- For several commits in a branch:

  ```text
  git rebase --signoff origin/main
  ```

  Resolve any conflicts, then update the pull request branch with `git push --force-with-lease`.

Merge commits are ignored by the DCO check; sign off the commits you author. Bot-authored dependency pull requests are exempt from the PR policy check.

## Accept the CLA

Read the [Contributor License Agreement](CLA.md) before opening your pull request. It is a license that lets the maintainer use, distribute, and relicense your contributions; it is not a copyright assignment, and you keep copyright in your work. The project itself remains available to users under the [Hex Voice Assistant License 2.0.0](LICENSE) (source-available; commercial use allowed, competing use prohibited; see [Licensing & compliance](docs/LICENSING.md)), and the CLA allows the maintainer to use contributions under that license and other terms.

Acceptance happens in the pull request description. The pull request template includes this line:

```text
- [ ] I have read and agree to the Contributor License Agreement ([CLA.md](CLA.md)).
```

Check that box when you open the pull request. That is your acceptance of the CLA for the contribution. The PR policy check verifies that the box is checked; if you edit the description, the check runs again.

If you are contributing on behalf of an employer or another entity, make sure you are authorized to do so. If your employer needs a corporate CLA, contact the maintainer before submitting.

## Pull request process

1. Fork the repository and create a branch from `main`.
2. Make your change and add or update tests.
3. Run the test command above. For UI changes, also run the app with an isolated data root and check the affected pages and themes.
4. Create signed-off commits (`git commit -s`).
5. Open the pull request, fill in the template, check the CLA box, and describe what you tested.
6. The maintainer reviews the change and merges it when it is ready and the required checks pass. Address review comments with additional signed-off commits or an updated branch.

## What gets checked

- **CI** builds the app and runs the test suite for every pull request. The `Build, test and publish` check is required to merge.
- **PR policy** verifies that every non-merge commit has a matching DCO sign-off and that the CLA box is checked. The `DCO and CLA` check is required to merge.
- A maintainer reviews the code, tests, and any UI impact before merging.

Both required checks must pass before a pull request can be merged, and direct pushes to `main` are blocked (branch protection is enabled on `main`). Changes to `main` therefore go through pull requests. Bot-authored dependency pull requests, such as Dependabot updates, are exempt from the DCO and CLA requirements; the `DCO and CLA` check reports success for them, while CI still builds and tests the change. The maintainer may still ask for changes or close a pull request that does not fit the project.

## Questions

Open an issue for questions about a change, the development setup, or these contribution terms. For security reports, use the private process in [SECURITY.md](SECURITY.md).
