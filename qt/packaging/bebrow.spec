# Builds a folder with the program (an .app on macOS). Run from the project folder:
#   python -m PyInstaller --noconfirm packaging/bebrow.spec
import atexit
import re
import shutil
import sys
import tempfile
from pathlib import Path

root = Path(SPECPATH).parent
version = re.search(r'__version__ = "(.+?)"', (root / "bebrow/__init__.py").read_text(encoding="utf-8")).group(1)

if sys.platform == "darwin":
    # PySide6 6.12 has a stray folder "Resources" beside version "A" of this framework. PyInstaller may take it for the
    # newest version, and then the finished program does not find the process that shows pages. So it steps aside for the build.
    import PySide6

    stray = Path(PySide6.__file__).parent / "Qt/lib/QtWebEngineCore.framework/Versions/Resources"
    if stray.exists():
        aside = Path(tempfile.mkdtemp()) / "Resources"
        shutil.move(stray, aside)
        atexit.register(shutil.move, aside, stray)

a = Analysis(
    [str(root / "packaging/start.py")],
    pathex=[str(root)],
    datas=[
        (str(root / "bebrow/scripts"), "bebrow/scripts"),
        (str(root / "bebrow/data"), "bebrow/data"),
        (str(root / "LICENSE"), "."),
        (str(root / "THIRD_PARTY_LICENSES.md"), "."),
        (str(root / "licenses"), "licenses"),
    ],
    excludes=["tkinter", "PIL", "numpy", "pytest", "PySide6.QtQuick3D", "PySide6.QtCharts", "PySide6.QtMultimedia"],
)
pyz = PYZ(a.pure)
icon = {"win32": "bebrow.ico", "darwin": "bebrow.icns"}.get(sys.platform)
exe = EXE(
    pyz,
    a.scripts,
    exclude_binaries=True,
    name="Bebrow",
    console=False,
    icon=str(root / "packaging" / icon) if icon else None,
)
# Qt and PySide6 stay separate, replaceable files in this folder, as their licence asks.
folder = COLLECT(exe, a.binaries, a.datas, name="Bebrow")
if sys.platform == "darwin":
    app = BUNDLE(
        folder,
        name="Bebrow.app",
        icon=str(root / "packaging" / icon),
        bundle_identifier="org.bebrow.Bebrow",
        info_plist={
            "CFBundleShortVersionString": version,
            "NSHighResolutionCapable": True,
            "LSApplicationCategoryType": "public.app-category.productivity",
            # So that macOS offers Bebrow for links and web pages, and as the default browser.
            "CFBundleURLTypes": [{"CFBundleURLName": "Web site", "CFBundleTypeRole": "Viewer", "CFBundleURLSchemes": ["http", "https"]}],
            "CFBundleDocumentTypes": [
                {"CFBundleTypeName": "Web page", "CFBundleTypeRole": "Viewer", "LSHandlerRank": "Alternate", "LSItemContentTypes": ["public.html", "public.xhtml"]}
            ],
            "NSCameraUsageDescription": "A web page you allowed wants to use the camera.",
            "NSMicrophoneUsageDescription": "A web page you allowed wants to use the microphone.",
            "NSLocationUsageDescription": "A web page you allowed wants to know the location.",
        },
    )
