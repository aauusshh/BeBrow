# Helping with BeBrow

**Something does not work?** [Open an issue](https://github.com/aauusshh/BeBrow/issues/new/choose). The form asks for what is needed to find the fault. A page that costs more than you expect has a form of its own.

**A hole in the security?** Please do not write about it in public. [SECURITY.md](SECURITY.md) says where to report it.

**Do you want to change something?** Open an issue first when it is more than a small fix, so that nobody works for nothing. BeBrow stays small on purpose: it shows what tabs cost and keeps that cost low. [docs/DECISIONS.md](docs/DECISIONS.md) says what was decided and why.

## Build and test

| Part | You need | Build | Test |
|---|---|---|---|
| Windows | Windows, the [.NET 10 SDK](https://dotnet.microsoft.com/download) | `windows\tools\build.ps1` makes `BeBrowSetup.exe` | `dotnet test windows\Tests\Core`, and `windows\Tests\App` for the window. It takes over mouse and keyboard while it runs |
| Mac and Linux | [Python](https://www.python.org/downloads/) 3.10 to 3.15 | `python3 qt/run.py` starts it | `.venv/bin/python -m pytest` in `qt/`, see [qt/README.md](qt/README.md#for-developers) |

- `shared/rules` holds cases for sleeping and blocking that both versions must answer alike. A change to a rule goes there first.
- A fault that was fixed gets a test that fails without the fix.
- `windows/Tests/install.ps1` installs, updates and removes the real program. It deletes BeBrow and its data, so run it only on a computer that can be thrown away.
- No claim without a measurement: figures in the README come from [docs/RESULTS.md](docs/RESULTS.md), which says how to repeat them.
