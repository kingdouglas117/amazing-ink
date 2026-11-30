# Screen Draw (v4.2)

**Live Website & Sandbox:** [https://kingdouglas117.github.io/screendraw/](https://kingdouglas117.github.io/screendraw/)

A lightweight, always-on-top Windows screen annotation and drawing overlay built with Python and PyQt6. Draw, highlight, point, and stamp text over any application or game, then toggle seamlessly into Click-Through Cursor Mode without losing your annotations.

## Key Features
* **True Click-Through Cursor Mode:** Switch instantly between Draw Mode and Cursor Mode using Win32 layered window transparency (`WS_EX_TRANSPARENT`) so you can interact with apps behind your drawings.
* **Freehand & Shape Tools:** Includes Pen, Highlighter, Eraser, Line, Arrow, Rectangle/Box, and Circle/Ellipse tools with live drag previews.
* **Crash-Free Inline Text Stamping:** Click anywhere on your screen to pop open a floating text bar and stamp shadowed, high-contrast callouts.
* **Stroke & Font Size Controls:** Quickly switch between `S`, `M`, `L`, and `XL` sizes and 6 high-visibility colors.
* **Live Custom Keybinds:** Rebind every global hotkey directly inside the `⚙️` Settings menu (saved automatically to `.screen_draw_config.json`).
* **In-App Auto-Updater:** Built-in update notifications featuring **Update Now**, **Update on Next Launch**, and **Dismiss**.

## Default Global Hotkeys
* **`Insert (Ins)`**: Toggle Draw Mode / Cursor Mode (Click-Through)
* **`Home`**: Undo last stroke
* **`Delete (Del)`**: Clear all screen drawings
* **`Page Up (PgUp)`**: Hide / Show all ink
* **`End`**: Quit Screen Draw

## Live Auto-Update Feed URL
Paste this URL into **⚙️ Settings → Update Feed URL** inside Screen Draw to receive live updates over the internet:
```text
https://kingdouglas117.github.io/screendraw/update_manifest.json
```
