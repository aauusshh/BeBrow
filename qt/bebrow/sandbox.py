"""Linux only: can the engine build its sandbox here?

Chromium locks web pages in with a kernel feature called user namespaces. Some systems, such as
Ubuntu since 23.10, refuse it to programs they do not know. The engine then stops with a cryptic
message. Bebrow checks first and says what to do. It never offers to run without the sandbox."""

from __future__ import annotations

import ctypes
import os
import sys
from pathlib import Path

NEW_USER, NEW_NET = 0x10000000, 0x40000000
APPARMOR_SWITCH = Path("/proc/sys/kernel/apparmor_restrict_unprivileged_userns")


def available() -> bool:
    """Try it in a short-lived child process, so nothing here changes for the browser itself."""
    if not sys.platform.startswith("linux"):
        return True
    pid = os.fork()
    if pid == 0:
        code = 1
        try:
            libc = ctypes.CDLL(None, use_errno=True)
            # Ubuntu lets the first call through and then grants no rights inside, hence the second.
            if libc.unshare(NEW_USER) == 0 and libc.unshare(NEW_NET) == 0:
                code = 0
        finally:
            os._exit(code)
    return os.waitstatus_to_exitcode(os.waitpid(pid, 0)[1]) == 0


def profile_text(program: str) -> str:
    """An AppArmor profile that gives this one program the right, and changes nothing else."""
    return (
        "abi <abi/4.0>,\ninclude <tunables/global>\n\n"
        f'profile bebrow "{program}" flags=(unconfined) {{\n  userns,\n  include if exists <local/bebrow>\n}}\n'
    )


def advice(folder: Path) -> str:
    """What to tell the person when the check fails."""
    start = (
        "Bebrow cannot start safely on this system.\n\n"
        "It locks web pages in a sandbox, and this system does not let it build one. "
        "Bebrow does not run without the sandbox.\n\n"
    )
    if APPARMOR_SWITCH.exists():
        program = os.path.realpath(sys.executable)
        file = folder / "apparmor-profile"
        file.write_text(profile_text(program), encoding="utf-8")
        return start + (
            "Ubuntu and some related systems ask you to allow this per program. These two commands do it for:\n"
            f"{program}\n\n"
            f"sudo cp '{file}' /etc/apparmor.d/bebrow\n"
            "sudo apparmor_parser -r /etc/apparmor.d/bebrow\n\n"
            "Then start Bebrow again. To undo it, delete /etc/apparmor.d/bebrow and restart the computer."
        )
    return start + (
        "The kernel setting user.max_user_namespaces may be 0, or you may be inside a container that forbids user "
        "namespaces. Whoever looks after this system can allow them."
    )
