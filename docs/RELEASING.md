# New versions

## Every update, however small

The front page has a download button, and it must always lead to the newest version. So each update ends with these steps:

1. Raise `<Version>` in `windows/Directory.Build.props`, `__version__` in `qt/bebrow/__init__.py` and the version under the buttons in `README.md`. Write what changed into `CHANGELOG.md`, and what people need to know into `docs/notes/<version>.md`.
2. Run the tests. The installer has tests of its own, `windows/Tests/install.ps1`. Give it the last version with `-Before`, so that it is installed over that one.
3. Push `main`. The workflow **Windows** builds the installer, runs all Windows tests, installs the new version over a lower one and a higher one over it, and then puts the installer and the package for Linux on the branch `download`, where the buttons point. When a test fails, or the version was not raised, the old files stay.
4. Press the button on the front page and compare the checksum of the file.

By hand it goes like this: build `BebrowSetup.exe` with `windows/tools/build.ps1` on Windows and `Bebrow-linux.tar.gz` with `qt/packaging/linux/pack.sh Bebrow-linux.tar.gz`, then run `tools/publish.sh BebrowSetup.exe Bebrow-linux.tar.gz`.

The links are `https://github.com/aauusshh/BeBrow/raw/download/<file>`. The branch has one commit that each version replaces, so the project does not grow by every old installer.

The Mac packages are about 200 MB each, and GitHub takes 100 MB for one file in a branch. They need a release.

## The top of the repository page

Only the owner can set these, on GitHub itself:

- **The box "About"**, with the gear beside it. Description: `A web browser that shows what each tab costs, and puts the ones you do not use to sleep. For Windows, Mac and Linux.` Topics: `browser web-browser windows webview2 csharp dotnet native-aot tab-manager memory-usage ad-blocker privacy qt pyside6`
- **The picture that links show**, under **Settings > General > Social preview**: [docs/images/social-preview.png](images/social-preview.png)

## A release

A release adds three things to the download button: the Mac packages, all versions side by side, and updates that Bebrow finds by itself. Nothing of it happens on its own. Every step is started by the owner of the repository.

### Once

1. Make the key for updates, on your own computer: `dotnet run --project windows/tools/Sign -- key bebrow-update.pem windows/update-key.txt`
   The first file is the secret half. Keep a copy somewhere safe and never commit it. Whoever has it can send an update to everybody. The second file is the public half and belongs into the repository.
2. Store the text of `bebrow-update.pem` on GitHub under **Settings > Secrets and variables > Actions** as `UPDATE_KEY`.

Without these steps the installer still works. It is built without an address for updates then, and Bebrow asks nobody.

### Each time

1. Do the steps for every update above.
2. To have the release under your own name and not that of GitHub's robot, make the draft yourself first, under **Releases > Draft a new release**, with a new tag such as `v0.2.2`. The text comes from `docs/notes/0.2.2.md`.
3. Tag it: `git tag v0.2.2 && git push origin v0.2.2`
4. The workflow **Release** tests everything, builds the installers and puts all files into the draft. Look at it and press **Publish**. People get the update from then on.

## Test runs on GitHub's machines

Standard machines are [free for public repositories](https://docs.github.com/en/billing/concepts/product-billing/github-actions), and everybody can read what a run prints. So nothing private belongs into a test, and `UPDATE_KEY` is the only secret. If test runs leave branches called `ci/…`, **Actions > Remove test branches > Run workflow** deletes them.

## Signing the installer

Windows shows a warning for programs that are not signed by a publisher it knows. Bebrow's installer is not signed.

- **Free:** [SignPath Foundation](https://signpath.org/terms) signs open-source programs. The conditions, read on 27 December 2026: an open-source licence for all parts, a public repository with an active owner, a release that exists already, two-step sign-in at GitHub and SignPath, a page called "Code signing policy" on the project's home page, and a yes by hand for each release. The publisher that Windows shows is then "SignPath Foundation". They decide case by case and want a project that some people know already.
- **Paid:** a certificate in your own name. Not needed to start with.
- **Never** ask people to switch off a protection of Windows. The warning has a way on under **More info**, and the page of the release should say which file and which checksum are the right ones.
