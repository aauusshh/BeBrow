"""The window of "Remove BeBrow completely" on Mac and Linux. The work itself is in bebrow/remove.py."""

from __future__ import annotations

import sys
from pathlib import Path

from PySide6.QtCore import Qt, QThread, Signal
from PySide6.QtWidgets import (
    QApplication,
    QDialog,
    QFileDialog,
    QHBoxLayout,
    QPushButton,
    QTreeWidget,
    QTreeWidgetItem,
    QVBoxLayout,
    QWidget,
)

from bebrow import APP_NAME, bookmarks_file
from bebrow.remove import NOT_TOUCHED, Item, Removal, Report, program_folder, readable
from bebrow.storage import Library
from bebrow.ui import theme
from bebrow.ui.parts import label


class Work(QThread):
    done = Signal(object)

    def __init__(self, removal: Removal, items: list[Item], parent: QWidget) -> None:
        super().__init__(parent)
        self._r, self._items = removal, items

    def run(self) -> None:
        closed = not self._r.open() or self._r.close()
        self.done.emit(self._r.run(self._items) if closed else None)


class RemoveDialog(QDialog):
    def __init__(self, removal: Removal) -> None:
        super().__init__()
        self.setWindowTitle("Remove BeBrow completely")
        self.removal = removal
        self.items = removal.find()
        self.report: Report | None = None
        self._box = QVBoxLayout(self)
        self._box.setContentsMargins(24, 20, 24, 20)
        self._box.setSpacing(10)
        self.resize(640, 560)
        self._list() if self.items else self._nothing()

    def _fresh(self) -> None:
        while (i := self._box.takeAt(0)) is not None:
            if w := i.widget():
                w.hide()
                w.deleteLater()

    def _buttons(self, *buttons: tuple[str, object, bool], left: tuple[str, object] | None = None) -> None:
        holder = QWidget()
        row = QHBoxLayout(holder)
        row.setContentsMargins(0, 6, 0, 0)
        if left:
            b = QPushButton(left[0])
            b.clicked.connect(left[1])
            row.addWidget(b)
        row.addStretch()
        for text, act, first in buttons:
            b = QPushButton(text)
            b.setProperty("primary", first)
            b.setAutoDefault(first)
            b.clicked.connect(act)
            row.addWidget(b)
        self._box.addWidget(holder)

    # -- 1: what is there -----------------------------------------------------------------------------------------------

    def _nothing(self) -> None:
        self._box.addWidget(label("Nothing of BeBrow was found on this computer", "big", True))
        self._box.addStretch()
        self._buttons(("Close", self.accept, True))

    def _list(self) -> None:
        self._box.addWidget(label("BeBrow will be removed completely", "big"))
        self._box.addWidget(
            label("This cannot be undone. Nothing is deleted until you press the button below.", wrap=True)
        )
        tree = QTreeWidget()
        tree.setHeaderLabels(["Item", "Size"])
        tree.setHeaderHidden(True)
        tree.setRootIsDecorated(False)
        bold = tree.font()
        bold.setWeight(bold.Weight.DemiBold)
        tree.setAccessibleName("What will be removed")
        for name in dict.fromkeys(i.group for i in self.items):
            mine = [i for i in self.items if i.group == name]
            top = QTreeWidgetItem([name, readable(sum(i.size for i in mine))])
            top.setFont(0, bold)
            top.setFont(1, bold)
            for i in mine:
                kid = QTreeWidgetItem([str(i.path), readable(i.size)])
                kid.setTextAlignment(1, Qt.AlignmentFlag.AlignRight)
                kid.setToolTip(0, str(i.path))
                top.addChild(kid)
            top.setTextAlignment(1, Qt.AlignmentFlag.AlignRight)
            tree.addTopLevelItem(top)
        tree.expandAll()
        tree.header().setStretchLastSection(False)
        tree.header().setSectionResizeMode(0, tree.header().ResizeMode.Stretch)
        tree.setTextElideMode(Qt.TextElideMode.ElideMiddle)
        self._box.addWidget(tree, 1)
        for text in self.removal.notes:
            self._box.addWidget(label(text, "soft", True))
        if self.removal.foreign:
            self._box.addWidget(
                label(
                    "Not BeBrow's files, so they stay: " + ", ".join(p.name for p in self.removal.foreign[:6]),
                    "soft",
                    True,
                )
            )
        self._box.addWidget(label(NOT_TOUCHED, "soft", True))
        self._buttons(
            ("Cancel", self.reject, True),
            ("Remove everything", self._ask_to_close, False),
            left=("Export bookmarks…", self._export),
        )

    def _export(self) -> None:
        file, _ = QFileDialog.getSaveFileName(
            self, "Export bookmarks", str(Path.home() / "bookmarks.html"), "Web page (*.html)"
        )
        db = self.removal.data / "library.db"
        if not file or not db.exists():
            return
        library = Library(db)
        try:
            Path(file).write_text(bookmarks_file.write(library.bookmarks()), encoding="utf-8")
        finally:
            library.close()

    # -- 2: closing BeBrow and removing ---------------------------------------------------------------------------------------

    def _ask_to_close(self) -> None:
        if not self.removal.open():
            self._work()
            return
        self._fresh()
        self._box.addWidget(label("BeBrow is open", "big"))
        self._box.addWidget(
            label(
                "It has to be closed before it can be removed. Text you typed on a page and did not send is lost.",
                wrap=True,
            )
        )
        self._box.addStretch()
        self._buttons(("Cancel", self.reject, False), ("Close BeBrow and go on", self._work, True))

    def _work(self) -> None:
        self._fresh()
        self._box.addWidget(label("Removing BeBrow…", "big"))
        self._box.addStretch()
        self._thread = Work(self.removal, self.items, self)
        self._thread.done.connect(self._finished)
        self._thread.start()

    def _finished(self, r: Report | None) -> None:
        self._thread.wait()
        self._fresh()
        self.report = r
        if r is None:
            self._box.addWidget(label("BeBrow does not close", "big"))
            self._box.addWidget(
                label("It does not answer. Nothing was removed. Close it yourself and start this again.", wrap=True)
            )
        else:
            self._box.addWidget(
                label(
                    "BeBrow has been removed" if not r.left else "BeBrow has been removed, apart from some files",
                    "big",
                    True,
                )
            )
            self._box.addWidget(label(f"{len(r.gone)} things were deleted, {readable(r.size)} in all."))
            text = "\n".join([*(f"Still there: {p} ({why})" for p, why in r.left), *r.notes])
            if text:
                said = label(text, wrap=True)
                said.setTextInteractionFlags(Qt.TextInteractionFlag.TextSelectableByMouse)
                self._box.addWidget(said)
        self._box.addStretch()
        self._buttons(("Close", self.accept, True))


def run(data: Path | None = None) -> int:
    qt = QApplication.instance() or QApplication([APP_NAME])
    qt.setApplicationName("Bebrow")
    qt.setStyle("Fusion")
    p = theme.current("system")
    qt.setPalette(theme.qt_palette(p))
    qt.setStyleSheet(theme.style_sheet(p))
    RemoveDialog(Removal(program=program_folder(), data=data)).exec()
    return 0


if __name__ == "__main__":
    sys.exit(run())
