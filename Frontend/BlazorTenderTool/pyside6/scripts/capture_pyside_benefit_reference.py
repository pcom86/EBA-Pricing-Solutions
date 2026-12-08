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

import products
from core.constants import MAX_CATEGORIES
from ui.main_window import MainWindow
from ui.style import build_stylesheet


def main() -> int:
    product_codes = tuple(product.code for product in products.PRODUCTS)
    parser = argparse.ArgumentParser(
        description="Capture a deterministic PySide benefit-editor reference image."
    )
    parser.add_argument("output", type=Path, help="PNG path for the screenshot")
    parser.add_argument("--product", choices=product_codes, default=product_codes[0])
    parser.add_argument("--categories", type=int, default=2)
    parser.add_argument("--width", type=int, default=1200)
    parser.add_argument("--height", type=int, default=800)
    args = parser.parse_args()
    if not 1 <= args.categories <= MAX_CATEGORIES:
        parser.error(f"--categories must be between 1 and {MAX_CATEGORIES}")
    if args.width < 1 or args.height < 1:
        parser.error("capture dimensions must be positive")

    fonts = Path(os.environ.get("WINDIR", r"C:\Windows")) / "Fonts"
    font_path = fonts / "segoeui.ttf"
    if not font_path.is_file():
        raise FileNotFoundError(
            f"Segoe UI is required for a faithful reference capture: {font_path}"
        )

    MainWindow._offer_crash_recovery_if_any = lambda self: None
    app = QApplication([])
    font_id = QFontDatabase.addApplicationFont(str(font_path))
    if font_id < 0:
        raise RuntimeError(f"Qt could not load the reference font: {font_path}")
    app.setFont(QFont("Segoe UI", 10))

    with TemporaryDirectory(prefix="tender-tool-qt-") as assets:
        app.setStyleSheet(build_stylesheet(assets))
        window = MainWindow()
        quote = window.state.active_quote()
        product = next(item for item in products.PRODUCTS if item.code == args.product)
        for index in range(args.categories):
            category = window.state.add_category(f"Category {index + 1}")
            if category is None:
                raise RuntimeError("The reference categories could not be created.")
            quote.set_allocated(product.code, category.code, True)

        window._rebuild_nav()
        window.benefit_pages[product.code].refresh()
        window._select_stack(window.benefit_index[product.code])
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
        print(
            f"Captured {product.code} at {image.width()}x{image.height()} "
            f"to {args.output}"
        )
        window.close()

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
