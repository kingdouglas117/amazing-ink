import sys
import os
import json
import math
import ctypes
import threading
import subprocess
import urllib.request

# Tell Windows to treat Screen Draw as its own standalone taskbar app
if sys.platform == "win32":
    try:
        myappid = "kingdouglas117.screendraw.app"
        ctypes.windll.shell32.SetCurrentProcessExplicitAppUserModelID(myappid)
    except Exception:
        pass

from PyQt6.QtWidgets import (
    QApplication, QWidget, QVBoxLayout, QHBoxLayout, QPushButton,
    QLabel, QFrame, QDialog, QGridLayout, QLineEdit, QMessageBox, QFileDialog
)
from PyQt6.QtCore import Qt, QPoint, QPointF, QRect, QTimer, pyqtSignal, QObject, QEvent
from PyQt6.QtGui import QPainter, QPen, QColor, QPixmap, QFont, QPolygonF, QIcon

APP_VERSION = "4.4.2"
IS_WINDOWS = (os.name == "nt")

# Optional keyboard / pynput imports for cross-platform global hotkeys (Windows + Linux X11/Wayland)
try:
    import keyboard as kb_mod
except Exception:
    kb_mod = None

try:
    from pynput import keyboard as pynput_kb
except Exception:
    pynput_kb = None

if IS_WINDOWS:
    from ctypes import wintypes
    user32 = ctypes.WinDLL("user32", use_last_error=True)
    shell32 = ctypes.WinDLL("shell32", use_last_error=True)
    GWL_EXSTYLE = -20
    WS_EX_LAYERED = 0x00080000
    WS_EX_TRANSPARENT = 0x00000020
    WS_EX_APPWINDOW = 0x00040000
    WS_EX_TOOLWINDOW = 0x00000080
    WM_SETICON = 0x0080
    ICON_SMALL = 0
    ICON_BIG = 1
    IMAGE_ICON = 1
    LR_LOADFROMFILE = 0x00000010
    LR_DEFAULTSIZE = 0x00000040
    SM_CXICON = 11
    SM_CYICON = 12
    SM_CXSMICON = 49
    SM_CYSMICON = 50
    GCLP_HICON = -14
    GCLP_HICONSM = -34

    GetWindowLongPtrW = getattr(user32, "GetWindowLongPtrW", user32.GetWindowLongW)
    GetWindowLongPtrW.argtypes = [wintypes.HWND, ctypes.c_int]
    GetWindowLongPtrW.restype = ctypes.c_ssize_t

    SetWindowLongPtrW = getattr(user32, "SetWindowLongPtrW", user32.GetWindowLongW)
    SetWindowLongPtrW.argtypes = [wintypes.HWND, ctypes.c_int, ctypes.c_ssize_t]
    SetWindowLongPtrW.restype = ctypes.c_ssize_t

    SetWindowPos = user32.SetWindowPos
    SetWindowPos.argtypes = [wintypes.HWND, wintypes.HWND, ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_uint]
    SetWindowPos.restype = wintypes.BOOL

    SetClassLongPtrW = getattr(user32, "SetClassLongPtrW", user32.SetClassLongW)
    SetClassLongPtrW.argtypes = [wintypes.HWND, ctypes.c_int, ctypes.c_ssize_t]
    SetClassLongPtrW.restype = ctypes.c_ssize_t

    SendMessageW = user32.SendMessageW
    SendMessageW.argtypes = [wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM]
    SendMessageW.restype = ctypes.c_ssize_t

    LoadImageW = user32.LoadImageW
    LoadImageW.argtypes = [wintypes.HINSTANCE, wintypes.LPCWSTR, wintypes.UINT, ctypes.c_int, ctypes.c_int, wintypes.UINT]
    LoadImageW.restype = wintypes.HANDLE

    GetSystemMetrics = user32.GetSystemMetrics
    GetSystemMetrics.argtypes = [ctypes.c_int]
    GetSystemMetrics.restype = ctypes.c_int

    ExtractIconExW = shell32.ExtractIconExW
    ExtractIconExW.argtypes = [wintypes.LPCWSTR, ctypes.c_int, ctypes.POINTER(wintypes.HICON), ctypes.POINTER(wintypes.HICON), wintypes.UINT]
    ExtractIconExW.restype = wintypes.UINT

    _CACHED_WIN_HICONS = None

CONFIG_FILE = os.path.join(os.path.expanduser("~"), ".screen_draw_config.json")
STAGED_UPDATE_PYW = os.path.join(os.path.expanduser("~"), ".screen_draw_staged_update.pyw")
STAGED_UPDATE_EXE = os.path.join(os.path.expanduser("~"), ".screen_draw_staged_update.exe")

DEFAULT_CONFIG = {
    "binds": {
        "toggle_mode": "insert",
        "clear_canvas": "delete",
        "undo_stroke": "home",
        "toggle_hide": "page up",
        "toggle_app_hide": "page down",
        "quit_app": "end"
    },
    "update_manifest_url": "https://kingdouglas117.github.io/screendraw/update_manifest.json",
    "dismissed_version": "",
    "pending_update_version": "",
    "pending_update_path": ""
}


def get_resource_path(filename: str) -> str:
    """Finds a bundled or local resource file whether running from PyInstaller or source."""
    candidates = []
    if hasattr(sys, "_MEIPASS"):
        candidates.append(os.path.join(sys._MEIPASS, filename))
    if sys.argv and sys.argv[0]:
        candidates.append(os.path.join(os.path.dirname(os.path.abspath(sys.argv[0])), filename))
    candidates.append(os.path.join(os.path.dirname(os.path.abspath(__file__)), filename))
    for path in candidates:
        if os.path.exists(path):
            return path
    return ""


def load_app_icon() -> QIcon:
    """Loads the high-resolution app icon (prefers multi-size .ico on Windows, .png fallback)."""
    names = ("app_icon.ico", "app_icon.png") if IS_WINDOWS else ("app_icon.png", "app_icon.ico")
    for name in names:
        icon_path = get_resource_path(name)
        if icon_path:
            icon = QIcon(icon_path)
            if not icon.isNull():
                return icon
    return QIcon()


def apply_windows_window_icon(hwnd: int):
    """Explicitly sets native Win32 ICON_BIG and ICON_SMALL on the HWND so unpinned taskbar and Alt+Tab icons always render."""
    if not IS_WINDOWS or not hwnd:
        return
    global _CACHED_WIN_HICONS
    try:
        if _CACHED_WIN_HICONS is None:
            hicon_big = None
            hicon_small = None
            ico_path = get_resource_path("app_icon.ico")
            if ico_path:
                cx_big = GetSystemMetrics(SM_CXICON) or 32
                cy_big = GetSystemMetrics(SM_CYICON) or 32
                cx_sm = GetSystemMetrics(SM_CXSMICON) or 16
                cy_sm = GetSystemMetrics(SM_CYSMICON) or 16
                hicon_big = LoadImageW(None, ico_path, IMAGE_ICON, cx_big, cy_big, LR_LOADFROMFILE)
                if not hicon_big:
                    hicon_big = LoadImageW(None, ico_path, IMAGE_ICON, 0, 0, LR_LOADFROMFILE | LR_DEFAULTSIZE)
                hicon_small = LoadImageW(None, ico_path, IMAGE_ICON, cx_sm, cy_sm, LR_LOADFROMFILE)
            if (not hicon_big or not hicon_small) and getattr(sys, "frozen", False):
                large_arr = (wintypes.HICON * 1)()
                small_arr = (wintypes.HICON * 1)()
                if ExtractIconExW(sys.executable, 0, large_arr, small_arr, 1) > 0:
                    if not hicon_big and large_arr[0]:
                        hicon_big = large_arr[0]
                    if not hicon_small and small_arr[0]:
                        hicon_small = small_arr[0]
            if hicon_big or hicon_small:
                _CACHED_WIN_HICONS = (hicon_big or hicon_small, hicon_small or hicon_big)

        if _CACHED_WIN_HICONS:
            h_big, h_sm = _CACHED_WIN_HICONS
            if h_big:
                SendMessageW(hwnd, WM_SETICON, ICON_BIG, h_big)
                SetClassLongPtrW(hwnd, GCLP_HICON, h_big)
            if h_sm:
                SendMessageW(hwnd, WM_SETICON, ICON_SMALL, h_sm)
                SetClassLongPtrW(hwnd, GCLP_HICONSM, h_sm)
    except Exception:
        pass


def load_config():
    cfg = json.loads(json.dumps(DEFAULT_CONFIG))
    if os.path.exists(CONFIG_FILE):
        try:
            with open(CONFIG_FILE, "r", encoding="utf-8") as f:
                data = json.load(f)
                if "toggle_mode" in data and "binds" not in data:
                    cfg["binds"].update(data)
                else:
                    if "binds" in data:
                        cfg["binds"].update(data["binds"])
                    for k in ["update_manifest_url", "dismissed_version", "pending_update_version", "pending_update_path"]:
                        if k in data and data[k]:
                            cfg[k] = data[k]
        except Exception:
            pass
    return cfg


def save_config(cfg):
    try:
        with open(CONFIG_FILE, "w", encoding="utf-8") as f:
            json.dump(cfg, f, indent=2)
    except Exception:
        pass


def version_tuple(v_str: str):
    try:
        return tuple(int(x) for x in v_str.strip().lstrip("vV").split("."))
    except Exception:
        return (0, 0, 0)


def normalize_pynput_key(key) -> str:
    """Maps pynput Key/KeyCode objects on Linux/macOS to standard keybind names."""
    try:
        if hasattr(key, "name") and key.name:
            name = key.name.lower()
            mapping = {
                "page_up": "page up",
                "page_down": "page down",
                "esc": "esc",
                "insert": "insert",
                "delete": "delete",
                "home": "home",
                "end": "end",
                "space": "space",
                "backspace": "backspace",
                "enter": "enter",
                "tab": "tab",
            }
            return mapping.get(name, name.replace("_", " "))
        elif hasattr(key, "char") and key.char:
            return key.char.lower()
    except Exception:
        pass
    return ""


def apply_pending_update_on_startup():
    """Checks if an update was queued for 'Update on Next Launch' and applies it before UI loads."""
    cfg = load_config()
    staged_path = cfg.get("pending_update_path", "")
    if staged_path and os.path.exists(staged_path):
        current_script = os.path.abspath(sys.argv[0])
        try:
            cfg["pending_update_path"] = ""
            cfg["pending_update_version"] = ""
            save_config(cfg)

            if current_script.lower().endswith((".py", ".pyw")):
                with open(staged_path, "rb") as src, open(current_script, "wb") as dst:
                    dst.write(src.read())
                try:
                    os.remove(staged_path)
                except Exception:
                    pass
                subprocess.Popen([sys.executable, current_script])
                sys.exit(0)
            elif getattr(sys, "frozen", False) and IS_WINDOWS:
                if staged_path.lower().endswith(".exe"):
                    bat_helper = os.path.join(os.path.expanduser("~"), "_sd_updater.bat")
                    with open(bat_helper, "w", encoding="utf-8") as bf:
                        bf.write(f'@echo off\ntimeout /t 1 /nobreak >nul\nmove /Y "{staged_path}" "{current_script}" >nul\nstart "" "{current_script}"\ndel "%~f0"\n')
                    subprocess.Popen(["cmd.exe", "/c", bat_helper], creationflags=subprocess.CREATE_NO_WINDOW)
                    sys.exit(0)
        except Exception:
            pass


class HotkeyBridge(QObject):
    toggle_mode = pyqtSignal()
    clear_canvas = pyqtSignal()
    undo_stroke = pyqtSignal()
    toggle_hide = pyqtSignal()
    toggle_app_hide = pyqtSignal()
    quit_app = pyqtSignal()
    captured_hotkey = pyqtSignal(str, str)
    update_found = pyqtSignal(dict)


class UpdateDialog(QDialog):
    """Non-modal, crash-free update notification dialog with 'Update Now', 'Update on Next Launch', and 'Dismiss'."""
    def __init__(self, parent_dock, update_info: dict):
        super().__init__(parent_dock)
        self.parent_dock = parent_dock
        self.update_info = update_info
        self.new_ver = str(update_info.get("version", "4.5.0"))
        self.notes = str(update_info.get("notes", "Bug fixes, smoother drawing performance, and new tools."))

        self.setWindowTitle("Screen Draw - Update Available")
        self.setWindowFlags(
            Qt.WindowType.Dialog |
            Qt.WindowType.WindowStaysOnTopHint |
            Qt.WindowType.WindowCloseButtonHint
        )
        self.setFixedSize(390, 240)
        self.setStyleSheet("""
            QDialog {
                background-color: #161822;
                color: #F1F5F9;
                font-family: 'Segoe UI', 'Ubuntu', sans-serif;
            }
            QLabel {
                color: #E2E8F0;
                font-size: 13px;
            }
            QPushButton {
                background-color: #262938;
                color: #F8FAFC;
                border: 1px solid rgba(255, 255, 255, 30);
                border-radius: 6px;
                padding: 8px 12px;
                font-size: 12px;
                font-weight: bold;
            }
            QPushButton:hover {
                background-color: #363B52;
            }
        """)

        layout = QVBoxLayout(self)
        layout.setContentsMargins(18, 18, 18, 18)
        layout.setSpacing(10)

        header = QLabel(f"🚀 Screen Draw v{self.new_ver} is Available!")
        header.setStyleSheet("font-size: 15px; font-weight: bold; color: #38BDF8;")
        layout.addWidget(header)

        sub = QLabel(f"You are currently on v{APP_VERSION}. What's new:")
        sub.setStyleSheet("color: #94A3B8; font-size: 11px;")
        layout.addWidget(sub)

        notes_box = QLabel(self.notes)
        notes_box.setWordWrap(True)
        notes_box.setStyleSheet("""
            background-color: #1E2230;
            border: 1px solid rgba(255, 255, 255, 20);
            border-radius: 6px;
            padding: 8px;
            color: #CBD5E1;
            font-size: 12px;
        """)
        layout.addWidget(notes_box)
        layout.addStretch()

        self.status_lbl = QLabel("")
        self.status_lbl.setStyleSheet("color: #FBBF24; font-size: 11px;")
        layout.addWidget(self.status_lbl)

        btn_row = QHBoxLayout()
        btn_row.setSpacing(8)

        self.update_now_btn = QPushButton("⬇️ Update Now")
        self.update_now_btn.setStyleSheet("background-color: #2563EB; color: white;")
        self.update_now_btn.clicked.connect(self.on_update_now)

        self.next_launch_btn = QPushButton("🕒 Update on Next Launch")
        self.next_launch_btn.setStyleSheet("background-color: #059669; color: white;")
        self.next_launch_btn.clicked.connect(self.on_update_next_launch)

        self.dismiss_btn = QPushButton("Dismiss")
        self.dismiss_btn.clicked.connect(self.on_dismiss)

        btn_row.addWidget(self.update_now_btn)
        btn_row.addWidget(self.next_launch_btn)
        btn_row.addWidget(self.dismiss_btn)
        layout.addLayout(btn_row)

    def on_update_now(self):
        self.status_lbl.setText("Downloading and installing update...")
        self.update_now_btn.setEnabled(False)
        self.next_launch_btn.setEnabled(False)
        QTimer.singleShot(50, lambda: self.parent_dock.perform_update(self.update_info, apply_immediately=True, dialog=self))

    def on_update_next_launch(self):
        self.status_lbl.setText("Staging update for next launch...")
        self.update_now_btn.setEnabled(False)
        self.next_launch_btn.setEnabled(False)
        QTimer.singleShot(50, lambda: self.parent_dock.perform_update(self.update_info, apply_immediately=False, dialog=self))

    def on_dismiss(self):
        self.parent_dock.dismiss_update(self.new_ver)
        self.hide()


class SettingsDialog(QDialog):
    """Non-modal Settings window that works across Windows and Linux."""
    def __init__(self, parent_dock, bridge: HotkeyBridge, current_config: dict):
        super().__init__(parent_dock)
        self.parent_dock = parent_dock
        self.bridge = bridge
        self.cfg = json.loads(json.dumps(current_config))
        self.binds = self.cfg["binds"]
        self.listening_action = None
        self.buttons = {}

        os_tag = "Windows" if IS_WINDOWS else "Linux"
        self.setWindowTitle(f"Screen Draw v{APP_VERSION} ({os_tag}) - Settings")
        self.setWindowFlags(
            Qt.WindowType.Dialog |
            Qt.WindowType.WindowStaysOnTopHint |
            Qt.WindowType.WindowCloseButtonHint
        )
        self.setFixedSize(400, 445)
        self.setStyleSheet("""
            QDialog {
                background-color: #161822;
                color: #F1F5F9;
                font-family: 'Segoe UI', 'Ubuntu', sans-serif;
            }
            QLabel {
                color: #E2E8F0;
                font-size: 13px;
                font-weight: 600;
            }
            QLineEdit {
                background-color: #1E2230;
                color: #F8FAFC;
                border: 1px solid rgba(255, 255, 255, 30);
                border-radius: 6px;
                padding: 5px 8px;
                font-size: 11px;
            }
            QPushButton {
                background-color: #262938;
                color: #F8FAFC;
                border: 1px solid rgba(255, 255, 255, 30);
                border-radius: 6px;
                padding: 6px 10px;
                font-size: 12px;
                font-weight: bold;
            }
            QPushButton:hover {
                background-color: #363B52;
            }
        """)

        layout = QVBoxLayout(self)
        layout.setContentsMargins(16, 16, 16, 16)
        layout.setSpacing(10)

        title = QLabel("Keybinds (Click a button, then press your new key):")
        title.setStyleSheet("color: #94A3B8; font-size: 11px; font-weight: bold;")
        layout.addWidget(title)

        grid = QGridLayout()
        grid.setSpacing(7)

        actions = [
            ("toggle_mode", "Draw / Cursor Mode:"),
            ("undo_stroke", "Undo Last Stroke:"),
            ("clear_canvas", "Clear Screen:"),
            ("toggle_hide", "Hide / Show Ink Only:"),
            ("toggle_app_hide", "Hide / Show App (Background):"),
            ("quit_app", "Quit Screen Draw:")
        ]

        for row, (key, label_text) in enumerate(actions):
            lbl = QLabel(label_text)
            btn = QPushButton(self.binds.get(key, "").upper())
            btn.setFixedWidth(145)
            btn.clicked.connect(lambda _, k=key: self.start_listening(k))
            self.buttons[key] = btn
            grid.addWidget(lbl, row, 0)
            grid.addWidget(btn, row, 1)

        layout.addLayout(grid)

        upd_title = QLabel(f"App Updates (Current: v{APP_VERSION}):")
        upd_title.setStyleSheet("color: #94A3B8; font-size: 11px; font-weight: bold; margin-top: 6px;")
        layout.addWidget(upd_title)

        self.url_input = QLineEdit(self.cfg.get("update_manifest_url", ""))
        self.url_input.setPlaceholderText("Update Feed URL or local folder (leave blank for built-in test)")
        layout.addWidget(self.url_input)

        upd_btn_row = QHBoxLayout()
        check_upd_btn = QPushButton("🔄 Check / Test Update Banner")
        check_upd_btn.setStyleSheet("background-color: #0284C7; color: white;")
        check_upd_btn.clicked.connect(self.trigger_update_check)
        upd_btn_row.addWidget(check_upd_btn)
        layout.addLayout(upd_btn_row)

        layout.addStretch()

        bottom_row = QHBoxLayout()
        reset_btn = QPushButton("Reset Defaults")
        reset_btn.clicked.connect(self.reset_defaults)

        save_btn = QPushButton("Save & Apply")
        save_btn.setStyleSheet("background-color: #2563EB; color: white;")
        save_btn.clicked.connect(self.save_and_close)

        bottom_row.addWidget(reset_btn)
        bottom_row.addWidget(save_btn)
        layout.addLayout(bottom_row)

    def sync_from_config(self, current_config: dict):
        self.cfg = json.loads(json.dumps(current_config))
        self.binds = self.cfg["binds"]
        self.listening_action = None
        for k, btn in self.buttons.items():
            btn.setStyleSheet("")
            btn.setText(self.binds.get(k, "").upper())
        self.url_input.setText(self.cfg.get("update_manifest_url", ""))

    def trigger_update_check(self):
        if self.listening_action:
            return
        self.parent_dock.hotkeys_paused = False
        self.cfg["binds"] = self.binds.copy()
        self.cfg["update_manifest_url"] = self.url_input.text().strip()
        self.cfg["dismissed_version"] = ""
        self.parent_dock.apply_new_config(self.cfg)
        self.hide()
        QTimer.singleShot(50, lambda: self.parent_dock.check_for_updates(manual_test=True))

    def start_listening(self, action_key: str):
        if self.listening_action:
            return
        self.listening_action = action_key
        self.parent_dock.hotkeys_paused = True

        btn = self.buttons[action_key]
        btn.setText("Press any key...")
        btn.setStyleSheet("background-color: #D97706; color: white; border: 1px solid #FBBF24;")

        def capture_worker():
            if kb_mod is not None and (IS_WINDOWS or getattr(os, "geteuid", lambda: 1)() == 0):
                try:
                    hk = kb_mod.read_hotkey(suppress=False)
                    self.bridge.captured_hotkey.emit(action_key, hk)
                    return
                except Exception:
                    pass
            if pynput_kb is not None:
                try:
                    captured = []
                    def on_press(key):
                        k_name = normalize_pynput_key(key)
                        if k_name:
                            captured.append(k_name)
                            return False
                    with pynput_kb.Listener(on_press=on_press) as l:
                        l.join()
                    self.bridge.captured_hotkey.emit(action_key, captured[0] if captured else "")
                    return
                except Exception:
                    pass
            self.bridge.captured_hotkey.emit(action_key, "")

        threading.Thread(target=capture_worker, daemon=True).start()

    def keyPressEvent(self, event):
        if self.listening_action:
            key_enum = event.key()
            if key_enum in (Qt.Key.Key_Control, Qt.Key.Key_Shift, Qt.Key.Key_Alt, Qt.Key.Key_Meta):
                return
            qt_map = {
                Qt.Key.Key_Insert: "insert",
                Qt.Key.Key_Delete: "delete",
                Qt.Key.Key_Home: "home",
                Qt.Key.Key_End: "end",
                Qt.Key.Key_PageUp: "page up",
                Qt.Key.Key_PageDown: "page down",
                Qt.Key.Key_Escape: "esc",
                Qt.Key.Key_Space: "space",
            }
            k_str = qt_map.get(key_enum, event.text().lower())
            if k_str:
                self.on_hotkey_captured(self.listening_action, k_str)
                return
        super().keyPressEvent(event)

    def on_hotkey_captured(self, action_key: str, hotkey_str: str):
        if action_key not in self.buttons:
            return
        btn = self.buttons[action_key]
        btn.setStyleSheet("")
        if hotkey_str and hotkey_str.lower() != "esc":
            self.binds[action_key] = hotkey_str.lower()
        btn.setText(self.binds[action_key].upper())
        self.listening_action = None
        self.parent_dock.hotkeys_paused = False

    def reset_defaults(self):
        if self.listening_action:
            return
        self.binds = DEFAULT_CONFIG["binds"].copy()
        for k, btn in self.buttons.items():
            btn.setText(self.binds[k].upper())

    def save_and_close(self):
        if self.listening_action:
            return
        self.parent_dock.hotkeys_paused = False
        self.cfg["binds"] = self.binds.copy()
        self.cfg["update_manifest_url"] = self.url_input.text().strip()
        self.parent_dock.apply_new_config(self.cfg)
        self.hide()

    def closeEvent(self, event):
        self.listening_action = None
        self.parent_dock.hotkeys_paused = False
        super().closeEvent(event)


class InlineTextBar(QWidget):
    """Non-modal, crash-free inline text input widget that floats on the canvas without blocking mousePressEvent."""
    text_committed = pyqtSignal(QPoint, str)
    text_cancelled = pyqtSignal()

    def __init__(self, parent_canvas):
        super().__init__(parent_canvas)
        self.target_canvas_pt = QPoint(100, 100)
        self.setWindowFlags(
            Qt.WindowType.FramelessWindowHint |
            Qt.WindowType.WindowStaysOnTopHint |
            Qt.WindowType.Tool
        )
        self.setAttribute(Qt.WidgetAttribute.WA_TranslucentBackground)

        layout = QHBoxLayout(self)
        layout.setContentsMargins(0, 0, 0, 0)

        self.frame = QFrame()
        f_layout = QHBoxLayout(self.frame)
        f_layout.setContentsMargins(6, 4, 6, 4)
        f_layout.setSpacing(6)

        self.edit = QLineEdit()
        self.edit.setPlaceholderText("Type text & press Enter...")
        self.edit.returnPressed.connect(self.on_commit)
        f_layout.addWidget(self.edit)

        ok_btn = QPushButton("Stamp")
        ok_btn.clicked.connect(self.on_commit)
        f_layout.addWidget(ok_btn)

        cancel_btn = QPushButton("✖")
        cancel_btn.setStyleSheet("background-color: #475569; color: white;")
        cancel_btn.clicked.connect(self.on_cancel)
        f_layout.addWidget(cancel_btn)

        layout.addWidget(self.frame)
        self.hide()

    def popup_at(self, canvas_pt: QPoint, global_pt: QPoint, pen_color: QColor):
        self.target_canvas_pt = QPoint(canvas_pt.x(), canvas_pt.y())
        hex_c = pen_color.name()
        self.frame.setStyleSheet(f"""
            QFrame {{
                background-color: rgba(15, 23, 42, 240);
                border: 2px solid {hex_c};
                border-radius: 8px;
            }}
            QLineEdit {{
                background: transparent;
                color: {hex_c};
                border: none;
                font-family: 'Segoe UI', 'Ubuntu', sans-serif;
                font-size: 16px;
                font-weight: bold;
                padding: 4px 8px;
                min-width: 220px;
            }}
            QPushButton {{
                background-color: #2563EB;
                color: white;
                border: none;
                border-radius: 5px;
                padding: 4px 10px;
                font-family: 'Segoe UI', 'Ubuntu', sans-serif;
                font-size: 12px;
                font-weight: bold;
            }}
            QPushButton:hover {{
                background-color: #1D4ED8;
            }}
        """)
        self.edit.clear()
        self.move(global_pt)
        self.show()
        self.raise_()
        self.activateWindow()
        self.edit.setFocus()

    def keyPressEvent(self, event):
        if event.key() == Qt.Key.Key_Escape:
            self.on_cancel()
        else:
            super().keyPressEvent(event)

    def on_commit(self):
        txt = self.edit.text().strip()
        self.hide()
        if txt:
            self.text_committed.emit(self.target_canvas_pt, txt)
        else:
            self.text_cancelled.emit()

    def on_cancel(self):
        self.hide()
        self.text_cancelled.emit()


class CanvasOverlay(QWidget):
    def __init__(self):
        super().__init__()
        self.base_flags = (
            Qt.WindowType.FramelessWindowHint |
            Qt.WindowType.WindowStaysOnTopHint |
            Qt.WindowType.Tool
        )
        self.setWindowFlags(self.base_flags)
        self.setAttribute(Qt.WidgetAttribute.WA_TranslucentBackground)
        self.setMouseTracking(True)
        self.setGeometry(QApplication.primaryScreen().virtualGeometry())

        self.pixmap = QPixmap(self.size())
        self.pixmap.fill(Qt.GlobalColor.transparent)
        self.history = []
        self.drawing_enabled = True
        self.ink_visible = True
        self.tool = "pen"
        self.pen_color = QColor("#FF3B30")
        self.pen_width = 5
        self.last_point = None
        self.shape_start = None
        self.shape_current = None
        self.loaded_image = None
        self.hover_pos = None
        self.dock_ref = None

        self.text_bar = InlineTextBar(self)
        self.text_bar.text_committed.connect(self.stamp_text_on_canvas)
        self.text_bar.text_cancelled.connect(self.on_text_cancelled)

        self.show()

    def set_click_through(self, click_through: bool):
        self.drawing_enabled = not click_through
        self.last_point = None
        self.shape_start = None
        self.shape_current = None
        if click_through and self.text_bar.isVisible():
            self.text_bar.on_cancel()

        if IS_WINDOWS:
            hwnd = int(self.winId())
            style = GetWindowLongPtrW(hwnd, GWL_EXSTYLE)
            if click_through:
                new_style = style | WS_EX_LAYERED | WS_EX_TRANSPARENT
            else:
                new_style = (style | WS_EX_LAYERED) & ~WS_EX_TRANSPARENT
            SetWindowLongPtrW(hwnd, GWL_EXSTYLE, new_style)
            SetWindowPos(hwnd, -1, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0020)
            self.update()
        else:
            self.setAttribute(Qt.WidgetAttribute.WA_TransparentForMouseEvents, click_through)
            if click_through:
                self.setWindowFlags(self.base_flags | Qt.WindowType.WindowTransparentForInput)
            else:
                self.setWindowFlags(self.base_flags & ~Qt.WindowType.WindowTransparentForInput)
            if not (self.dock_ref and self.dock_ref.app_hidden_to_bg):
                self.show()
            self.update()

    def save_undo_state(self):
        if len(self.history) >= 20:
            self.history.pop(0)
        self.history.append(self.pixmap.copy())

    def undo(self):
        if self.history:
            self.pixmap = self.history.pop()
            self.update()

    def clear(self):
        self.save_undo_state()
        self.pixmap.fill(Qt.GlobalColor.transparent)
        self.update()

    def scaled_stamp_pixmap(self) -> QPixmap:
        if not self.loaded_image or self.loaded_image.isNull():
            return None
        size_map = {3: 140, 5: 240, 8: 360, 12: 520}
        target_max = size_map.get(self.pen_width, 240)
        return self.loaded_image.scaled(
            target_max, target_max,
            Qt.AspectRatioMode.KeepAspectRatio,
            Qt.TransformationMode.SmoothTransformation
        )

    def paintEvent(self, event):
        painter = QPainter(self)
        bg_alpha = 1 if (IS_WINDOWS or self.drawing_enabled) else 0
        painter.fillRect(self.rect(), QColor(0, 0, 0, bg_alpha))
        if self.ink_visible:
            painter.drawPixmap(0, 0, self.pixmap)
            if self.shape_start and self.shape_current and self.tool in ("line", "arrow", "rect", "ellipse"):
                self.render_shape(painter, self.tool, self.shape_start, self.shape_current)
            elif self.tool == "image" and self.loaded_image and not self.loaded_image.isNull():
                if self.shape_start and self.shape_current:
                    rect = QRect(self.shape_start, self.shape_current).normalized()
                    if rect.width() > 15 and rect.height() > 15:
                        painter.setOpacity(0.85)
                        painter.drawPixmap(rect, self.loaded_image)
                        painter.setOpacity(1.0)
                        painter.setPen(QPen(QColor("#38BDF8"), 2, Qt.PenStyle.DashLine))
                        painter.drawRect(rect)
                elif self.hover_pos and self.drawing_enabled:
                    scaled = self.scaled_stamp_pixmap()
                    if scaled:
                        top_left = QPoint(
                            self.hover_pos.x() - scaled.width() // 2,
                            self.hover_pos.y() - scaled.height() // 2
                        )
                        painter.setOpacity(0.65)
                        painter.drawPixmap(top_left, scaled)
                        painter.setOpacity(1.0)
                        painter.setPen(QPen(QColor("#38BDF8"), 1, Qt.PenStyle.DashLine))
                        painter.drawRect(QRect(top_left, scaled.size()))

    def mousePressEvent(self, event):
        if not self.drawing_enabled or event.button() != Qt.MouseButton.LeftButton:
            return

        pt = event.position().toPoint()
        if self.tool == "text":
            global_pt = event.globalPosition().toPoint()
            if self.text_bar.isVisible() and self.text_bar.edit.text().strip():
                self.text_bar.on_commit()
            if self.dock_ref:
                self.dock_ref.hotkeys_paused = True
            QTimer.singleShot(0, lambda p=pt, gp=global_pt: self.text_bar.popup_at(p, gp, self.pen_color))
        elif self.tool == "image":
            if self.text_bar.isVisible():
                self.text_bar.on_cancel()
            if not self.loaded_image or self.loaded_image.isNull():
                if self.dock_ref:
                    QTimer.singleShot(0, self.dock_ref.choose_or_paste_image)
                return
            self.save_undo_state()
            self.shape_start = pt
            self.shape_current = pt
            self.update()
        elif self.tool in ("line", "arrow", "rect", "ellipse"):
            if self.text_bar.isVisible():
                self.text_bar.on_cancel()
            self.save_undo_state()
            self.shape_start = pt
            self.shape_current = pt
            self.update()
        else:
            if self.text_bar.isVisible():
                self.text_bar.on_cancel()
            self.save_undo_state()
            self.last_point = pt
            self.draw_segment(self.last_point, self.last_point)

    def mouseMoveEvent(self, event):
        current_point = event.position().toPoint()
        self.hover_pos = current_point

        if not self.drawing_enabled:
            return

        if not (event.buttons() & Qt.MouseButton.LeftButton):
            if self.tool == "image" and self.loaded_image:
                self.update()
            return

        if self.tool in ("line", "arrow", "rect", "ellipse", "image") and self.shape_start:
            self.shape_current = current_point
            self.update()
        elif self.tool in ("pen", "highlighter", "eraser") and self.last_point:
            self.draw_segment(self.last_point, current_point)
            self.last_point = current_point

    def mouseReleaseEvent(self, event):
        if event.button() == Qt.MouseButton.LeftButton:
            if self.tool in ("line", "arrow", "rect", "ellipse") and self.shape_start and self.shape_current:
                painter = QPainter(self.pixmap)
                self.render_shape(painter, self.tool, self.shape_start, self.shape_current)
                painter.end()
                self.shape_start = None
                self.shape_current = None
                self.update()
            elif self.tool == "image" and self.shape_start and self.shape_current and self.loaded_image:
                painter = QPainter(self.pixmap)
                painter.setRenderHint(QPainter.RenderHint.SmoothPixmapTransform)
                rect = QRect(self.shape_start, self.shape_current).normalized()
                if rect.width() > 15 and rect.height() > 15:
                    painter.drawPixmap(rect, self.loaded_image)
                else:
                    scaled = self.scaled_stamp_pixmap()
                    if scaled:
                        top_left = QPoint(
                            self.shape_start.x() - scaled.width() // 2,
                            self.shape_start.y() - scaled.height() // 2
                        )
                        painter.drawPixmap(top_left, scaled)
                painter.end()
                self.shape_start = None
                self.shape_current = None
                self.update()
            self.last_point = None

    def render_shape(self, painter: QPainter, shape_type: str, p1: QPoint, p2: QPoint):
        painter.setRenderHint(QPainter.RenderHint.Antialiasing)
        pen = QPen(self.pen_color, self.pen_width, Qt.PenStyle.SolidLine, Qt.PenCapStyle.RoundCap, Qt.PenJoinStyle.RoundJoin)
        painter.setPen(pen)
        painter.setBrush(Qt.BrushStyle.NoBrush)

        if shape_type == "line":
            painter.drawLine(p1, p2)
        elif shape_type == "rect":
            rect = QRect(p1, p2).normalized()
            painter.drawRect(rect)
        elif shape_type == "ellipse":
            rect = QRect(p1, p2).normalized()
            painter.drawEllipse(rect)
        elif shape_type == "arrow":
            painter.drawLine(p1, p2)
            angle = math.atan2(p2.y() - p1.y(), p2.x() - p1.x())
            head_len = max(14, self.pen_width * 4)
            head_ang = math.pi / 6.0

            ax1 = p2.x() - head_len * math.cos(angle - head_ang)
            ay1 = p2.y() - head_len * math.sin(angle - head_ang)
            ax2 = p2.x() - head_len * math.cos(angle + head_ang)
            ay2 = p2.y() - head_len * math.sin(angle + head_ang)

            painter.setBrush(self.pen_color)
            poly = QPolygonF([QPointF(p2.x(), p2.y()), QPointF(ax1, ay1), QPointF(ax2, ay2)])
            painter.drawPolygon(poly)

    def stamp_text_on_canvas(self, canvas_pt: QPoint, text_str: str):
        if self.dock_ref:
            self.dock_ref.hotkeys_paused = False
            self.dock_ref.raise_()

        if not text_str:
            return

        self.save_undo_state()
        painter = QPainter(self.pixmap)
        painter.setRenderHint(QPainter.RenderHint.Antialiasing)
        painter.setRenderHint(QPainter.RenderHint.TextAntialiasing)
        font_size = int(max(16, self.pen_width * 4 + 4))
        font = QFont("Segoe UI" if IS_WINDOWS else "Sans Serif", font_size)
        font.setBold(True)
        painter.setFont(font)

        tx = int(canvas_pt.x())
        ty = int(canvas_pt.y())
        painter.setPen(QColor(0, 0, 0, 210))
        painter.drawText(tx + 2, ty + 2, text_str)

        painter.setPen(self.pen_color)
        painter.drawText(tx, ty, text_str)
        painter.end()
        self.update()

    def on_text_cancelled(self):
        if self.dock_ref:
            self.dock_ref.hotkeys_paused = False
            self.dock_ref.raise_()

    def draw_segment(self, p1: QPoint, p2: QPoint):
        painter = QPainter(self.pixmap)
        painter.setRenderHint(QPainter.RenderHint.Antialiasing)
        if self.tool == "eraser":
            painter.setCompositionMode(QPainter.CompositionMode.CompositionMode_Clear)
            pen = QPen(Qt.GlobalColor.transparent, 32, Qt.PenStyle.SolidLine, Qt.PenCapStyle.RoundCap, Qt.PenJoinStyle.RoundJoin)
        elif self.tool == "highlighter":
            c = QColor(self.pen_color)
            c.setAlpha(18)
            pen = QPen(c, 22, Qt.PenStyle.SolidLine, Qt.PenCapStyle.RoundCap, Qt.PenJoinStyle.RoundJoin)
        else:
            pen = QPen(self.pen_color, self.pen_width, Qt.PenStyle.SolidLine, Qt.PenCapStyle.RoundCap, Qt.PenJoinStyle.RoundJoin)
        painter.setPen(pen)
        painter.drawLine(p1, p2)
        painter.end()
        self.update()


class FloatingDock(QWidget):
    def __init__(self, canvas: CanvasOverlay, bridge: HotkeyBridge):
        super().__init__()
        self.canvas = canvas
        self.canvas.dock_ref = self
        self.bridge = bridge
        self.cfg = load_config()
        self.binds = self.cfg["binds"]
        self.hotkeys_paused = False
        self.app_hidden_to_bg = False
        self.latest_update_info = None
        self.drag_offset = None
        self.tool_buttons = {}
        self.size_buttons = {}
        self.settings_dlg = None
        self.update_dlg = None
        self.pynput_listener = None

        self.setWindowTitle("Screen Draw")
        self.setWindowFlags(
            Qt.WindowType.FramelessWindowHint |
            Qt.WindowType.WindowStaysOnTopHint |
            Qt.WindowType.Window |
            Qt.WindowType.WindowMinimizeButtonHint |
            Qt.WindowType.WindowSystemMenuHint
        )
        self.setWindowIcon(load_app_icon())
        self.setAttribute(Qt.WidgetAttribute.WA_TranslucentBackground)
        self.build_ui()
        self.update_button_labels()
        self.highlight_active_tool()
        self.highlight_active_size()
        self.start_global_hotkey_listener()
        self.move(60, 120)
        self.show()
        self.enforce_windows_taskbar_presence()
        QTimer.singleShot(150, self.enforce_windows_taskbar_presence)

        bridge.toggle_mode.connect(self.toggle_mode)
        bridge.clear_canvas.connect(self.canvas.clear)
        bridge.undo_stroke.connect(self.canvas.undo)
        bridge.toggle_hide.connect(self.toggle_ink_visibility)
        bridge.toggle_app_hide.connect(self.toggle_app_background)
        bridge.quit_app.connect(QApplication.instance().quit)
        bridge.update_found.connect(self.on_update_found)

        self.settings_dlg = SettingsDialog(self, self.bridge, self.cfg)
        self.bridge.captured_hotkey.connect(self.settings_dlg.on_hotkey_captured)

        QTimer.singleShot(250, lambda: self.check_for_updates(manual_test=False))

    def enforce_windows_taskbar_presence(self):
        """Forces Windows to display this frameless window in the Taskbar and Alt+Tab menu with its proper icon."""
        if IS_WINDOWS:
            try:
                hwnd = int(self.winId())
                style = GetWindowLongPtrW(hwnd, GWL_EXSTYLE)
                new_style = (style | WS_EX_APPWINDOW) & ~WS_EX_TOOLWINDOW
                SetWindowLongPtrW(hwnd, GWL_EXSTYLE, new_style)
                apply_windows_window_icon(hwnd)
                SetWindowPos(hwnd, -1, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0020)
            except Exception:
                pass

    def toggle_app_background(self):
        """Hides both the dock and overlay to the background, or brings them back to the foreground."""
        if not self.app_hidden_to_bg and not self.isMinimized():
            self.app_hidden_to_bg = True
            if self.canvas.text_bar.isVisible():
                self.canvas.text_bar.on_cancel()
            if self.settings_dlg and self.settings_dlg.isVisible():
                self.settings_dlg.hide()
            self.canvas.hide()
            self.showMinimized()
        else:
            self.app_hidden_to_bg = False
            self.canvas.show()
            self.showNormal()
            self.enforce_windows_taskbar_presence()
            self.raise_()
            self.activateWindow()

    def changeEvent(self, event):
        """Syncs the drawing canvas whenever the user clicks the taskbar icon or Alt+Tabs back in."""
        if event.type() == QEvent.Type.WindowStateChange:
            if self.isMinimized():
                self.app_hidden_to_bg = True
                self.canvas.hide()
            else:
                self.app_hidden_to_bg = False
                self.canvas.show()
                self.raise_()
        super().changeEvent(event)

    def build_ui(self):
        root = QVBoxLayout(self)
        root.setContentsMargins(0, 0, 0, 0)
        card = QFrame()
        card.setStyleSheet("""
            QFrame { background-color: rgba(20, 22, 30, 242); border: 1px solid rgba(255, 255, 255, 35); border-radius: 12px; }
            QPushButton { background-color: #262938; color: #F1F5F9; border: 1px solid rgba(255, 255, 255, 20); border-radius: 6px; padding: 6px 8px; font-family: 'Segoe UI', 'Ubuntu', sans-serif; font-size: 12px; font-weight: 600; }
            QPushButton:hover { background-color: #363B52; }
            QLabel { color: #94A3B8; font-family: 'Segoe UI', 'Ubuntu', sans-serif; font-size: 10px; font-weight: bold; border: none; }
        """)
        self.card_layout = QVBoxLayout(card)
        self.card_layout.setSpacing(6)
        self.card_layout.setContentsMargins(10, 10, 10, 10)

        os_badge = "WIN" if IS_WINDOWS else "LINUX"
        handle = QLabel(f"⠿ SCREEN DRAW v{APP_VERSION} ({os_badge})")
        handle.setAlignment(Qt.AlignmentFlag.AlignCenter)
        self.card_layout.addWidget(handle)

        # Collapsible Update Notification Pill
        self.update_banner = QFrame()
        self.update_banner.setStyleSheet("""
            QFrame {
                background-color: rgba(14, 116, 144, 220);
                border: 1px solid #38BDF8;
                border-radius: 8px;
            }
        """)
        ub_layout = QVBoxLayout(self.update_banner)
        ub_layout.setContentsMargins(8, 6, 8, 6)
        ub_layout.setSpacing(4)

        self.update_banner_lbl = QLabel("🚀 Update Available!")
        self.update_banner_lbl.setStyleSheet("color: #FFFFFF; font-size: 11px; font-weight: bold; border: none;")
        self.update_banner_lbl.setAlignment(Qt.AlignmentFlag.AlignCenter)
        ub_layout.addWidget(self.update_banner_lbl)

        ub_btns = QHBoxLayout()
        ub_btns.setSpacing(4)

        open_upd_btn = QPushButton("Update...")
        open_upd_btn.setStyleSheet("background-color: #0284C7; color: white; padding: 4px 6px; font-size: 11px;")
        open_upd_btn.clicked.connect(self.open_update_dialog)

        dismiss_pill_btn = QPushButton("Dismiss")
        dismiss_pill_btn.setStyleSheet("background-color: rgba(15, 23, 42, 160); color: #CBD5E1; padding: 4px 6px; font-size: 11px;")
        dismiss_pill_btn.clicked.connect(self.dismiss_banner_clicked)

        ub_btns.addWidget(open_upd_btn)
        ub_btns.addWidget(dismiss_pill_btn)
        ub_layout.addLayout(ub_btns)

        self.update_banner.hide()
        self.card_layout.addWidget(self.update_banner)

        self.mode_btn = QPushButton()
        self.mode_btn.setStyleSheet("background-color: #2563EB; color: white;")
        self.mode_btn.clicked.connect(self.toggle_mode)
        self.card_layout.addWidget(self.mode_btn)

        # Row 1: Freehand & Text Tools
        tools_row1 = QHBoxLayout()
        for label, t_name, tip in [
            ("✏️ Pen", "pen", "Freehand Pen"),
            ("🖍️ High", "highlighter", "Highlighter"),
            ("🔤 Text", "text", "Click anywhere on screen to type text"),
            ("🧽 Erase", "eraser", "Eraser")
        ]:
            btn = QPushButton(label)
            btn.setToolTip(tip)
            btn.clicked.connect(lambda _, t=t_name: self.select_tool(t))
            self.tool_buttons[t_name] = btn
            tools_row1.addWidget(btn)
        self.card_layout.addLayout(tools_row1)

        # Row 2: Geometric Shape Tools
        shapes_row = QHBoxLayout()
        for label, t_name, tip in [
            ("╱ Line", "line", "Straight Line (Drag on screen)"),
            ("↗ Arrow", "arrow", "Arrow Pointer (Drag on screen)"),
            ("▭ Box", "rect", "Rectangle / Box (Drag on screen)"),
            ("◯ Circle", "ellipse", "Circle / Ellipse (Drag on screen)")
        ]:
            btn = QPushButton(label)
            btn.setToolTip(tip)
            btn.clicked.connect(lambda _, t=t_name: self.select_tool(t))
            self.tool_buttons[t_name] = btn
            shapes_row.addWidget(btn)
        self.card_layout.addLayout(shapes_row)

        # Row 3: Image Stamp & Clipboard Paste Tools
        img_row = QHBoxLayout()
        img_btn = QPushButton("🖼️ Image Stamp")
        img_btn.setToolTip("Choose a PNG/JPG/WEBP image, then click or drag on screen to stamp it!")
        img_btn.clicked.connect(self.activate_image_tool)
        self.tool_buttons["image"] = img_btn

        clip_btn = QPushButton("📋 From Clipboard")
        clip_btn.setToolTip("Load a copied image or screenshot from your clipboard to stamp on screen")
        clip_btn.clicked.connect(self.load_clipboard_image)

        img_row.addWidget(img_btn)
        img_row.addWidget(clip_btn)
        self.card_layout.addLayout(img_row)

        # Stroke, Text & Image Stamp Size Row
        size_row = QHBoxLayout()
        size_lbl = QLabel("SIZE:")
        size_lbl.setFixedWidth(32)
        size_row.addWidget(size_lbl)
        for s_label, s_val in [("S", 3), ("M", 5), ("L", 8), ("XL", 12)]:
            s_btn = QPushButton(s_label)
            s_btn.clicked.connect(lambda _, w=s_val: self.select_size(w))
            self.size_buttons[s_val] = s_btn
            size_row.addWidget(s_btn)
        self.card_layout.addLayout(size_row)

        # Colors Row
        colors_row = QHBoxLayout()
        for hex_code in ["#FF3B30", "#FFCC00", "#34C759", "#007AFF", "#AF52DE", "#FFFFFF"]:
            c_btn = QPushButton()
            c_btn.setFixedSize(22, 22)
            c_btn.setStyleSheet(f"background-color: {hex_code}; border-radius: 11px; border: 1px solid white;")
            c_btn.clicked.connect(lambda _, c=hex_code: self.select_color(c))
            colors_row.addWidget(c_btn)
        self.card_layout.addLayout(colors_row)

        # Undo / Clear Row
        actions_row = QHBoxLayout()
        self.undo_btn = QPushButton()
        self.undo_btn.clicked.connect(self.canvas.undo)
        self.clear_btn = QPushButton()
        self.clear_btn.clicked.connect(self.canvas.clear)
        actions_row.addWidget(self.undo_btn)
        actions_row.addWidget(self.clear_btn)
        self.card_layout.addLayout(actions_row)

        # Hide Ink / Minimize App to Background / Settings / Exit Row
        bottom_row = QHBoxLayout()
        self.hide_btn = QPushButton()
        self.hide_btn.setToolTip("Hide or show your drawings on screen")
        self.hide_btn.clicked.connect(self.toggle_ink_visibility)

        self.bg_hide_btn = QPushButton("🗕")
        self.bg_hide_btn.setFixedWidth(32)
        self.bg_hide_btn.clicked.connect(self.toggle_app_background)

        settings_btn = QPushButton("⚙️")
        settings_btn.setFixedWidth(32)
        settings_btn.setToolTip("Keybinds & Update Settings")
        settings_btn.clicked.connect(self.open_settings)

        exit_btn = QPushButton("✖")
        exit_btn.setFixedWidth(32)
        exit_btn.setStyleSheet("background-color: #991B1B; color: white;")
        exit_btn.clicked.connect(QApplication.instance().quit)

        bottom_row.addWidget(self.hide_btn)
        bottom_row.addWidget(self.bg_hide_btn)
        bottom_row.addWidget(settings_btn)
        bottom_row.addWidget(exit_btn)
        self.card_layout.addLayout(bottom_row)
        root.addWidget(card)

    def activate_image_tool(self):
        self.choose_or_paste_image()

    def choose_or_paste_image(self):
        if self.canvas.text_bar.isVisible():
            self.canvas.text_bar.on_cancel()
        self.hotkeys_paused = True
        file_path, _ = QFileDialog.getOpenFileName(
            self,
            "Select Image to Stamp on Screen",
            os.path.expanduser("~"),
            "Images (*.png *.jpg *.jpeg *.bmp *.gif *.webp)"
        )
        self.hotkeys_paused = False
        if file_path:
            pix = QPixmap(file_path)
            if not pix.isNull():
                self.canvas.loaded_image = pix
                self.select_tool("image")
        elif self.canvas.loaded_image and not self.canvas.loaded_image.isNull():
            self.select_tool("image")

    def load_clipboard_image(self):
        if self.canvas.text_bar.isVisible():
            self.canvas.text_bar.on_cancel()
        cb = QApplication.clipboard()
        pix = cb.pixmap()
        if pix and not pix.isNull():
            self.canvas.loaded_image = pix
            self.select_tool("image")
        else:
            self.choose_or_paste_image()

    def highlight_active_tool(self):
        for t_name, btn in self.tool_buttons.items():
            if t_name == self.canvas.tool:
                btn.setStyleSheet("background-color: #0284C7; color: white; border: 1px solid #38BDF8;")
            else:
                btn.setStyleSheet("")

    def highlight_active_size(self):
        for s_val, btn in self.size_buttons.items():
            if s_val == self.canvas.pen_width:
                btn.setStyleSheet("background-color: #4F46E5; color: white; border: 1px solid #818CF8;")
            else:
                btn.setStyleSheet("")

    def select_size(self, width_val: int):
        self.canvas.pen_width = width_val
        self.highlight_active_size()
        self.canvas.update()

    def check_for_updates(self, manual_test: bool = False):
        url = self.cfg.get("update_manifest_url", "").strip()
        local_manifest = os.path.join(os.path.dirname(os.path.abspath(sys.argv[0])), "update_manifest.json")

        if not url.startswith(("http://", "https://")):
            info = None
            try:
                if url and os.path.exists(url):
                    with open(url, "r", encoding="utf-8") as f:
                        info = json.load(f)
                elif os.path.exists(local_manifest):
                    with open(local_manifest, "r", encoding="utf-8") as f:
                        info = json.load(f)
            except Exception:
                info = None

            if not info and manual_test:
                info = {
                    "version": "4.5.0",
                    "notes": "• Full Windows + Linux Cross-Platform Overlay Engine\n• Image Stamp & Clipboard Paste + S/M/L/XL scaling.",
                    "download_url": ""
                }

            if info and "version" in info:
                remote_ver = str(info["version"])
                dismissed = self.cfg.get("dismissed_version", "")
                if manual_test:
                    if version_tuple(remote_ver) <= version_tuple(APP_VERSION):
                        info = dict(info)
                        info["version"] = "4.5.0"
                    self.on_update_found(info)
                    self.open_update_dialog()
                elif version_tuple(remote_ver) > version_tuple(APP_VERSION) and remote_ver != dismissed:
                    self.on_update_found(info)
            return

        def worker():
            info = None
            try:
                req = urllib.request.Request(url, headers={"User-Agent": "ScreenDrawUpdater/4.4"})
                with urllib.request.urlopen(req, timeout=5) as resp:
                    info = json.loads(resp.read().decode("utf-8"))
            except Exception:
                if manual_test:
                    info = {
                        "version": "4.5.0",
                        "notes": "• Full Windows + Linux Cross-Platform Overlay Engine\n• Image Stamp & Clipboard Paste + S/M/L/XL scaling.",
                        "download_url": ""
                    }

            if info and "version" in info:
                remote_ver = str(info["version"])
                dismissed = self.cfg.get("dismissed_version", "")
                if manual_test or (version_tuple(remote_ver) > version_tuple(APP_VERSION) and remote_ver != dismissed):
                    self.bridge.update_found.emit(info)

        threading.Thread(target=worker, daemon=True).start()

    def on_update_found(self, info: dict):
        self.latest_update_info = info
        ver = info.get("version", "New")
        self.update_banner_lbl.setText(f"🚀 Update v{ver} Available!")
        self.update_banner.show()
        self.adjustSize()

    def open_update_dialog(self):
        if not self.latest_update_info:
            return
        if self.update_dlg is not None:
            try:
                self.update_dlg.close()
            except Exception:
                pass
        self.update_dlg = UpdateDialog(self, self.latest_update_info)
        self.update_dlg.show()
        self.update_dlg.raise_()
        self.update_dlg.activateWindow()

    def dismiss_banner_clicked(self):
        if self.latest_update_info:
            self.dismiss_update(str(self.latest_update_info.get("version", "")))
        else:
            self.update_banner.hide()
            self.adjustSize()

    def dismiss_update(self, version_str: str):
        self.cfg["dismissed_version"] = version_str
        save_config(self.cfg)
        self.update_banner.hide()
        self.adjustSize()

    def perform_update(self, update_info: dict, apply_immediately: bool, dialog: UpdateDialog):
        new_ver = str(update_info.get("version", "4.5.0"))
        download_url = str(update_info.get("download_url", "")).strip()
        current_script = os.path.abspath(sys.argv[0])
        base_dir = os.path.dirname(current_script)
        local_download_candidate = os.path.join(base_dir, download_url) if download_url else ""

        try:
            if download_url.startswith(("http://", "https://")):
                req = urllib.request.Request(download_url, headers={"User-Agent": "ScreenDrawUpdater/4.4"})
                with urllib.request.urlopen(req, timeout=15) as resp:
                    payload = resp.read()
                with open(STAGED_UPDATE_PYW, "wb") as f:
                    f.write(payload)
            elif download_url and os.path.exists(local_download_candidate):
                with open(local_download_candidate, "rb") as src, open(STAGED_UPDATE_PYW, "wb") as dst:
                    dst.write(src.read())
            elif download_url and os.path.exists(download_url):
                with open(download_url, "rb") as src, open(STAGED_UPDATE_PYW, "wb") as dst:
                    dst.write(src.read())
            else:
                if current_script.lower().endswith((".py", ".pyw")) and os.path.exists(current_script):
                    with open(current_script, "r", encoding="utf-8") as f:
                        src_text = f.read()
                    updated_text = src_text.replace(f'APP_VERSION = "{APP_VERSION}"', f'APP_VERSION = "{new_ver}"', 1)
                    with open(STAGED_UPDATE_PYW, "w", encoding="utf-8") as f:
                        f.write(updated_text)

            if apply_immediately:
                self.cfg["pending_update_version"] = ""
                self.cfg["pending_update_path"] = ""
                save_config(self.cfg)
                if current_script.lower().endswith((".py", ".pyw")) and os.path.exists(STAGED_UPDATE_PYW):
                    with open(STAGED_UPDATE_PYW, "rb") as src, open(current_script, "wb") as dst:
                        dst.write(src.read())
                    try:
                        os.remove(STAGED_UPDATE_PYW)
                    except Exception:
                        pass
                    dialog.hide()
                    subprocess.Popen([sys.executable, current_script])
                    QApplication.instance().quit()
                    return
                else:
                    self.cfg["pending_update_version"] = new_ver
                    self.cfg["pending_update_path"] = STAGED_UPDATE_PYW
                    save_config(self.cfg)
                    dialog.hide()
                    subprocess.Popen([current_script])
                    QApplication.instance().quit()
                    return
            else:
                self.cfg["pending_update_version"] = new_ver
                self.cfg["pending_update_path"] = STAGED_UPDATE_PYW
                self.cfg["dismissed_version"] = new_ver
                save_config(self.cfg)
                self.update_banner_lbl.setText(f"✅ v{new_ver} Queued (Next Launch)")
                dialog.hide()
        except Exception as e:
            dialog.status_lbl.setText(f"Update failed: {e}")
            dialog.update_now_btn.setEnabled(True)
            dialog.next_launch_btn.setEnabled(True)

    def short_key_label(self, key_str: str) -> str:
        mapping = {
            "insert": "INS",
            "delete": "DEL",
            "page up": "PGUP",
            "page down": "PGDN",
        }
        return mapping.get(key_str.lower(), key_str.upper())

    def update_button_labels(self):
        m_key = self.short_key_label(self.binds.get("toggle_mode", "insert"))
        u_key = self.short_key_label(self.binds.get("undo_stroke", "home"))
        c_key = self.short_key_label(self.binds.get("clear_canvas", "delete"))
        h_key = self.short_key_label(self.binds.get("toggle_hide", "page up"))
        bg_key = self.short_key_label(self.binds.get("toggle_app_hide", "page down"))

        if self.canvas.drawing_enabled:
            self.mode_btn.setText(f"✏️ Draw Mode ({m_key})")
            self.mode_btn.setStyleSheet("background-color: #2563EB; color: white;")
        else:
            self.mode_btn.setText(f"🖱️ Cursor Mode ({m_key})")
            self.mode_btn.setStyleSheet("background-color: #059669; color: white;")

        self.undo_btn.setText(f"↩ Undo ({u_key})")
        self.clear_btn.setText(f"🗑️ Clear ({c_key})")
        state_word = "Hide Ink" if self.canvas.ink_visible else "Show Ink"
        self.hide_btn.setText(f"👁️ {state_word} ({h_key})")
        self.bg_hide_btn.setToolTip(f"Hide/Show entire app to background ({bg_key})")

    def start_global_hotkey_listener(self):
        self._active_combo_fired = False
        actions_map = [
            ("toggle_mode", self.bridge.toggle_mode),
            ("clear_canvas", self.bridge.clear_canvas),
            ("undo_stroke", self.bridge.undo_stroke),
            ("toggle_hide", self.bridge.toggle_hide),
            ("toggle_app_hide", self.bridge.toggle_app_hide),
            ("quit_app", self.bridge.quit_app),
        ]

        if kb_mod is not None and (IS_WINDOWS or getattr(os, "geteuid", lambda: 1)() == 0):
            def on_key_event(event):
                if self.hotkeys_paused:
                    return
                if event.event_type != kb_mod.KEY_DOWN:
                    self._active_combo_fired = False
                    return
                event_name = (event.name or "").lower()
                for action, sig in actions_map:
                    hk = self.binds.get(action, "").strip().lower()
                    if not hk:
                        continue
                    if "+" in hk:
                        try:
                            if not self._active_combo_fired and kb_mod.is_pressed(hk):
                                self._active_combo_fired = True
                                sig.emit()
                                return
                        except Exception:
                            pass
                    else:
                        if event_name == hk:
                            sig.emit()
                            return
            try:
                kb_mod.hook(on_key_event)
                return
            except Exception:
                pass

        if pynput_kb is not None:
            def on_pynput_press(key):
                if self.hotkeys_paused:
                    return
                k_name = normalize_pynput_key(key)
                if not k_name:
                    return
                for action, sig in actions_map:
                    hk = self.binds.get(action, "").strip().lower()
                    if hk and hk == k_name:
                        sig.emit()
                        return
            try:
                self.pynput_listener = pynput_kb.Listener(on_press=on_pynput_press)
                self.pynput_listener.daemon = True
                self.pynput_listener.start()
            except Exception:
                pass

    def apply_new_config(self, new_cfg: dict):
        self.cfg = json.loads(json.dumps(new_cfg))
        self.binds = self.cfg["binds"]
        save_config(self.cfg)
        self.update_button_labels()

    def open_settings(self):
        if self.settings_dlg is None:
            self.settings_dlg = SettingsDialog(self, self.bridge, self.cfg)
            self.bridge.captured_hotkey.connect(self.settings_dlg.on_hotkey_captured)
        self.settings_dlg.sync_from_config(self.cfg)
        self.settings_dlg.show()
        self.settings_dlg.raise_()
        self.settings_dlg.activateWindow()

    def toggle_mode(self):
        currently_drawing = self.canvas.drawing_enabled
        self.canvas.set_click_through(currently_drawing)
        self.raise_()
        self.update_button_labels()

    def select_tool(self, tool_name: str):
        if self.canvas.text_bar.isVisible():
            self.canvas.text_bar.on_cancel()
        self.canvas.tool = tool_name
        self.highlight_active_tool()
        if not self.canvas.drawing_enabled:
            self.toggle_mode()
        self.canvas.update()

    def select_color(self, hex_code: str):
        self.canvas.pen_color = QColor(hex_code)
        if self.canvas.tool in ("eraser", "image"):
            self.canvas.tool = "pen"
            self.highlight_active_tool()
        if not self.canvas.drawing_enabled:
            self.toggle_mode()

    def toggle_ink_visibility(self):
        self.canvas.ink_visible = not self.canvas.ink_visible
        self.update_button_labels()
        self.canvas.update()

    def mousePressEvent(self, event):
        if event.button() == Qt.MouseButton.LeftButton:
            self.drag_offset = event.globalPosition().toPoint() - self.frameGeometry().topLeft()

    def mouseMoveEvent(self, event):
        if self.drag_offset and (event.buttons() & Qt.MouseButton.LeftButton):
            self.move(event.globalPosition().toPoint() - self.drag_offset)

    def mouseReleaseEvent(self, event):
        self.drag_offset = None


def main():
    if not IS_WINDOWS and "QT_QPA_PLATFORM" not in os.environ:
        os.environ["QT_QPA_PLATFORM"] = "xcb"

    apply_pending_update_on_startup()
    app = QApplication(sys.argv)
    app.setApplicationName("Screen Draw")
    app.setApplicationDisplayName("Screen Draw")
    app.setWindowIcon(load_app_icon())
    app.setQuitOnLastWindowClosed(False)
    bridge = HotkeyBridge()
    canvas = CanvasOverlay()
    dock = FloatingDock(canvas, bridge)
    sys.exit(app.exec())


if __name__ == "__main__":
    main()
