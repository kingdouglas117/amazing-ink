[screen_draw_readme.md](https://github.com/user-attachments/files/35652984/screen_draw_readme.md)
# 🎨 Screen Draw

**Screen Draw** is a lightweight, transparent screen annotation and drawing overlay for **Windows** and **Linux**. Draw freehand, highlight key details, point with geometric arrows, type inline text, or stamp clipboard images directly over any application, desktop, or presentation in real time.

---

## 📥 Download & Installation (Windows)

Grab the latest version directly from the [**GitHub Releases**](https://github.com/kingdouglas117/screendraw/releases/latest) page:

* 📦 **[`Screen Draw Setup.exe` (Recommended)](https://github.com/kingdouglas117/screendraw/releases/latest)** — Official Windows setup wizard. Installs Screen Draw into `Program Files` and creates Start Menu and Desktop shortcuts automatically.
* 🚀 **[`Screen Draw.exe` (Portable)](https://github.com/kingdouglas117/screendraw/releases/latest)** — Standalone single-file executable. No installation required—just download and double-click to run anywhere.

---

## ✨ Key Features

* **🖱️ Instant Draw / Cursor Click-Through Mode:** Switch seamlessly between drawing on your screen and clicking through the transparent canvas to interact with your normal apps underneath.
* **🖥️ Native Taskbar & Alt+Tab Support:** Runs like a true desktop application with its own custom taskbar icon and full **Alt + Tab** window switcher integration.
* **🗕 1-Key Background Hide/Show:** Need the toolbar and ink completely out of the way? Press **`Page Down`** (or click the **`🗕`** button on the dock) to tuck the entire app into the background, and press it again to bring everything right back.
* **✏️ Complete Annotation Toolkit:**
  * **Freehand Pen & Highlighter** with adjustable stroke sizes (**S, M, L, XL**) and quick-pick colors.
  * **Geometric Shapes:** Drag to draw crisp straight lines (`╱`), arrow pointers (`↗`), rectangles (`▭`), and circles/ellipses (`◯`).
  * **Inline Text Tool (`🔤`):** Click anywhere on your screen to type high-contrast, drop-shadowed text labels.
  * **Image Stamp & Clipboard Paste (`🖼️` / `📋`):** Load any PNG/JPG/WEBP file—or paste a copied image straight from your clipboard—and click or drag on screen to stamp it.
* **⌨️ Fully Customizable Global Hotkeys:** Rebind any shortcut on the fly via the built-in Settings (`⚙️`) menu.
* **🔄 Built-In Auto-Updater:** Checks for new releases automatically and lets you update immediately or stage updates for your next launch.

---

## ⌨️ Default Hotkeys

All keybinds work globally and can be customized anytime by clicking the **`⚙️`** button on the floating dock:

| Action | Default Keybind |
| :--- | :--- |
| **Toggle Draw / Cursor Mode** | `Insert` |
| **Undo Last Stroke** | `Home` |
| **Clear Screen** | `Delete` |
| **Hide / Show Drawings Only** | `Page Up` |
| **Hide / Show Entire App (Background)** | `Page Down` |
| **Quit Screen Draw** | `End` |

---

## 🐧 Running From Source (Windows & Linux)

If you prefer to run Screen Draw directly from Python source code:

### 1. Install Dependencies
```bash
pip install PyQt6 keyboard pynput
```

### 2. Launch Screen Draw
* **Windows:** Double-click `Launch Screen Draw.bat` or run:
  ```bash
  pythonw screen_draw.pyw
  ```
* **Linux (X11 / XWayland):** Run the launch script or execute:
  ```bash
  python3 screen_draw.pyw
  ```

---

## 🛠️ Building From Source

1. Install **PyInstaller**:
   ```bash
   pip install pyinstaller
   ```
2. Run **`Build Screen Draw EXE.bat`** on Windows (or `./build_linux_binary.sh` on Linux) to compile the standalone executable inside the `dist/` folder.
3. *(Optional)* Open **`installer.iss`** in [Inno Setup](https://jrsoftware.org/isinfo.php) and press **Ctrl + F9** to compile `Installer_Output\Screen Draw Setup.exe`.
