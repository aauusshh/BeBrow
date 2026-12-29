# New versions

## Every update, however small

The front page has a download button, and it must always lead to the newest version. So each update ends with these steps:

1. Raise `<Version>` in `windows/Directory.Build.props` and `__version__` in `qt/bebrow/__init__.py`. Write what changed into `CHANGELOG.md`, and what people need to know into `docs/notes/<version>.md`.
2. Run the tests. The installer has tests of its own, `windows/Tests/install.ps1`. Give it the last version with `-Before`, so that it is installed over that one.
3. Push `main`. The workflow **Windows** builds the installer, runs all Windows tests, installs the new version over a lower one and a higher one over it, and then puts the installer, the extension for the Claude app and the package for Linux on the branch `download`, where the buttons point. When a test fails, or the version was not raised, the old files stay.
4. The same run then signs the version and [offers it](#updates-that-bebrow-installs-by-itself) to everybody who has Bebrow for Windows. If you chose to approve each one, it waits for you: GitHub sends you a mail, or open **Actions**, the newest run of **Windows**, **Review deployments**, tick **updates**, **Approve and deploy**.
5. Press the button on the front page and compare the checksum of the file.

By hand it goes like this: build `BebrowSetup.exe` with `windows/tools/build.ps1` on Windows, `Bebrow.mcpb` with `dotnet run --project windows/tools/Bundle -- connect <version> Bebrow.mcpb` and `Bebrow-linux.tar.gz` with `qt/packaging/linux/pack.sh Bebrow-linux.tar.gz`, then run `tools/publish.sh BebrowSetup.exe Bebrow.mcpb Bebrow-linux.tar.gz`.

The name people see is Bebrow, without a number. The number stands in **Settings > About**, in the changelog and in the signed description of an update, because Bebrow needs it to tell which version is newer.

The links are `https://github.com/aauusshh/BeBrow/raw/download/<file>`. The branch has one commit that each version replaces, so the project does not grow by every old installer.

The Mac packages are about 200 MB each, and GitHub takes 100 MB for one file in a branch. They need a release.

## Updates that Bebrow installs by itself

Bebrow for Windows looks at the branch `update` once a day. There lies `update.json`: the number of the newest version, its address, its size and its checksum, with a signature. Bebrow has the public half of the key and takes only what the secret half has signed. It fetches the installer, compares size and checksum, and says that a new version is ready. Nothing is installed until the person presses **Update and restart**. An older version, a changed file or another key is refused.

No release is needed for that. The branch has two commits, which each version replaces.

### Set it up once

This is done. The steps stay here for a new key.

The secret half of the key is made on the owner's own computer and goes to GitHub, and nowhere else. Nothing has to be installed for it.

1. On GitHub, open **Settings > Environments > New environment**. Name it `updates` and press **Configure environment**.
2. To approve each version yourself, tick **Required reviewers**, choose your own account and press **Save protection rules**. Leave **Prevent self-review** off. Without this step, every version that passes the tests goes out by itself. You can change it whenever you like.
3. Under **Deployment branches and tags**, choose **Selected branches and tags**, press **Add deployment branch or tag rule**, type `main` and press **Add rule**. Then a run on another branch never gets the key.
4. Under **Environment secrets**, press **Add environment secret** and type the name `UPDATE_KEY`.
5. Open the file [tools/update-key.html](../tools/update-key.html) on your computer with a double-click. It works in Edge, without internet. Press **Make the key and copy the secret**. Click into the box **Value** on GitHub, press `Ctrl+V`, then **Add secret**.
6. Back on the page, press **GitHub has it, copy the public half**. That line belongs into `windows/update-key.txt`, without the words before it. Commit it together with the next version.

Without `windows/update-key.txt` the installer still works. Bebrow then asks nobody, and **Settings > About** says how to get a new version by hand. Versions up to 0.4.0 do not have the key, so whoever has one of them downloads one more version by hand.

### What it protects from, and what not

| Somebody who… | With your yes for each version | Without |
|---|---|---|
| changes files on the way to a computer | is refused | is refused |
| may write to this repository, but is not signed in as you | cannot send an update and cannot read the key. They could still replace the file behind the download button | can send an update to everybody, by changing `main` |
| is signed in to GitHub as you | can send an update, because they can say yes for you | can send an update |
| has the secret half of the key only | also needs to write to this repository | the same |

So the account is what matters most: [two-step sign-in](https://docs.github.com/en/authentication/securing-your-account-with-two-factor-authentication-2fa) belongs on it. A key that stays on your own computer would stop even somebody who is signed in as you, but then you would sign and upload every version by hand. `tools/publish-update.sh` works there too.

If the key was seen by somebody, or you want a new one: make it the same way, put the new public half into `windows/update-key.txt`, and publish one version that is still signed with the old one. It brings the new half to everybody. Then replace the secret on GitHub. No copy of the secret is needed. If the repository is gone, its address is gone too, and people have to download by hand anyway.

## The top of the repository page

Only the owner can set these, on GitHub itself:

- **The box "About"**, with the gear beside it. Description: `A web browser that shows what each tab costs, and puts the ones you do not use to sleep. For Windows, Mac and Linux.` Topics: `browser web-browser windows webview2 csharp dotnet native-aot tab-manager memory-usage ad-blocker privacy qt pyside6`
- **The picture that links show**, under **Settings > General > Social preview**: [docs/images/social-preview.png](images/social-preview.png)

## A release

A release adds two things to the download button: the Mac packages, and all versions side by side. Nothing of it happens on its own. Every step is started by the owner of the repository.

1. Do the steps for every update above.
2. To have the release under your own name and not that of GitHub's robot, make the draft yourself first, under **Releases > Draft a new release**, with a new tag such as `v0.2.2`. The text comes from `docs/notes/0.2.2.md`.
3. Tag it: `git tag v0.2.2 && git push origin v0.2.2`
4. The workflow **Release** tests everything, builds the installers and puts all files into the draft. Look at it and press **Publish**.

## Test runs on GitHub's machines

Standard machines are [free for public repositories](https://docs.github.com/en/billing/concepts/product-billing/github-actions), and everybody can read what a run prints. So nothing private belongs into a test, and `UPDATE_KEY` is the only secret. Only the last step of a run on `main` gets it. If test runs leave branches called `ci/…`, **Actions > Remove test branches > Run workflow** deletes them.

## Signing the installer

Windows shows a warning for programs that are not signed by a publisher it knows. Bebrow's installer is not signed.

- **Free:** [SignPath Foundation](https://signpath.org/terms) signs open-source programs. The conditions, read on 27 December 2026: an open-source licence for all parts, a public repository with an active owner, a release that exists already, two-step sign-in at GitHub and SignPath, a page called "Code signing policy" on the project's home page, and a yes by hand for each release. The publisher that Windows shows is then "SignPath Foundation". They decide case by case and want a project that some people know already.
- **Paid:** a certificate in your own name. Not needed to start with.
- **Never** ask people to switch off a protection of Windows. The warning has a way on under **More info**, and the page of the release should say which file and which checksum are the right ones.
