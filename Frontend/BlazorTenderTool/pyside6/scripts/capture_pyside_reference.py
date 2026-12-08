import argparse
import os
import sys
from pathlib import Path
from tempfile import TemporaryDirectory

os.environ["QT_QPA_PLATFORM"] = "offscreen"
os.environ["QT_SCALE_FACTOR"] = "1"
os.environ["QT_AUTO_SCREEN_SCALE_FACTOR"] = "0"
os.environ["QT_ENABLE_HIGHDPI_SCALING"] = "0"

python_app_root = str(Path(__file__).resolve().parents[1])
if python_app_root not in sys.path:
    sys.path.insert(0, python_app_root)

from PySide6.QtGui import QFont, QFontDatabase
from PySide6.QtWidgets import QApplication

from ui.main_window import MainWindow
from ui.style import build_stylesheet


def main() -> int:
    parser = argparse.ArgumentParser(description="Capture a deterministic PySide reference image.")
    parser.add_argument("output", type=Path, help="PNG path for the screenshot")
    parser.add_argument("--width", type=int, default=1200)
    parser.add_argument("--height", type=int, default=800)
    parser.add_argument("--page", choices=("summary", "scheme", "setup", "members"), default="summary")
    parser.add_argument("--scenario", choices=("empty", "populated", "validation"), default="empty")
    args = parser.parse_args()
    if args.width < 1 or args.height < 1:
        parser.error("capture dimensions must be positive")
    if args.page != "members" and args.scenario != "empty":
        parser.error("--scenario applies only to the Members page")

    fonts = Path(os.environ.get("WINDIR", r"C:\Windows")) / "Fonts"
    font_path = fonts / "segoeui.ttf"
    if not font_path.is_file():
        raise FileNotFoundError(f"Segoe UI is required for a faithful reference capture: {font_path}")

    MainWindow._offer_crash_recovery_if_any = lambda self: None
    app = QApplication([])
    font_id = QFontDatabase.addApplicationFont(str(font_path))
    if font_id < 0:
        raise RuntimeError(f"Qt could not load the reference font: {font_path}")
    app.setFont(QFont("Segoe UI", 10))

    with TemporaryDirectory(prefix="tender-tool-qt-") as assets:
        app.setStyleSheet(build_stylesheet(assets))
        window = MainWindow()
        if args.page == "members" and args.scenario != "empty":
            from rules.member_data import MASTER_SHEET, MemberRow

            rows = [
                MemberRow(
                    name="Alex Example", gender="F", dob="15/05/1985",
                    salary=75000, status="A", marital_status="Married",
                ),
                MemberRow(
                    name="Taylor Sample", gender="M", dob="02/11/1991",
                    salary=64000, status="A", marital_status="Single",
                ),
            ]
            if args.scenario == "validation":
                rows[0].gender = "X"
                rows[0].dob = "not-a-date"
                rows[0].salary = -100
            window.state.active_quote().members[MASTER_SHEET] = rows
            window.members_page.reload()
            if args.scenario == "validation":
                window.members_page.check()
        window._select_stack(window.stack_index[args.page])
        window.setMinimumSize(1, 1)
        window.resize(args.width, args.height)
        window.show()
        app.processEvents()

        image = window.grab()
        if (image.width(), image.height()) != (args.width, args.height):
            raise RuntimeError(
                f"Qt captured {image.width()}x{image.height()}, "
                f"expected {args.width}x{args.height}."
            )

        args.output.parent.mkdir(parents=True, exist_ok=True)
        if not image.save(str(args.output), "PNG"):
            raise OSError(f"Qt could not write the screenshot: {args.output}")
        print(f"Captured {image.width()}x{image.height()} at {args.output}")
        window.close()

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
