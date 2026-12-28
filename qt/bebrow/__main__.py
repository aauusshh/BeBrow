import os
import sys


def run() -> int:
    try:
        from bebrow.app import main

        return main()
    except Exception:
        # Started without a console, as on Windows, an error would leave no trace at all.
        import tempfile
        import traceback
        from pathlib import Path

        text = traceback.format_exc()
        if sys.stderr:
            print(text, file=sys.stderr)
        if os.name == "nt":
            import ctypes

            file = Path(tempfile.gettempdir()) / "bebrow-error.txt"
            file.write_text(text, encoding="utf-8")
            line = text.strip().splitlines()[-1]
            message = f"Bebrow could not start.\n\n{line}\n\nThe details are in {file}"
            ctypes.windll.user32.MessageBoxW(None, message, "Bebrow", 0x10)
        return 1


if __name__ == "__main__":
    sys.exit(run())
