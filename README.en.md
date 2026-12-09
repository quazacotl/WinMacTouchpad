# WinMacTouchpad

[Русский](README.md)

A system tray utility for Windows 11 24H2 and later. Swipe left or right with four fingers to switch between maximized windows on the monitor under the pointer. Each monitor has its own list of spaces.

## Getting started

Download the [ready-to-run ZIP for Windows x64](https://github.com/quazacotl/WinMacTouchpad/releases/download/v0.1.0/WinMacTouchpad-v0.1.0-win-x64-compressed.zip), extract it, and run `WinMacTouchpad.exe`. The archive includes the .NET runtime. [Release v0.1.0](https://github.com/quazacotl/WinMacTouchpad/releases/tag/v0.1.0)

### Running from source

Install the .NET 10 SDK and run the following command from the repository root.

```powershell
dotnet run --project src/WinMacTouchpad/WinMacTouchpad.csproj
```

`dotnet run` builds and launches the app using the .NET 10 SDK. The `--project` option points to the app's project file relative to the repository root.

## Touchpad setup

On a PC with a Precision Touchpad, open **Settings → Bluetooth & devices → Touchpad**. Under **Advanced gestures**, set all four swipe directions (**Left**, **Right**, **Up**, and **Down**) to **Nothing**. If individual directions are unavailable, set **Swipes** to **Nothing** under **Four-finger gestures**. This frees up those swipes for WinMacTouchpad.

The **Windows gesture settings** item (shown as **«Настройки жестов Windows»**) opens the Touchpad settings page. Each time you open the tray menu, the app checks three- and four-finger swipe assignments. It flags enabled Windows presets as conflicts. If a direction has an assignment or its value is missing from the profile, the menu prompts you to check that direction in Windows Settings.

Left-click or right-click the tray icon to open the menu. **«Открыть инструкцию»** (Open guide) shows the gestures and explains how to configure manual window sets.

## Spaces for maximized windows

1. Maximize a browser using the **□** button in the title bar or **Win+↑**. WinMacTouchpad adds the window to the list of spaces automatically. An **F11** fullscreen window is also added.
2. Keep the pointer on that monitor and swipe left or right with four fingers to switch to the next maximized window in that direction. **Ctrl+Alt+Shift+←** and **Ctrl+Alt+Shift+→** do the same.
3. Maximize more windows or repeat on a second monitor. At either end of the list, the current space stays in place. Restoring a window to its normal size removes it from the list.

When a regular window is in front, a left swipe opens the first maximized window in the list and temporarily minimizes the regular windows on that monitor. Those windows are restored automatically when you close the selected window or return it to its normal size. You can also restore them from the taskbar or via **«Восстановить окна»** (Restore windows) in the tray.

WinMacTouchpad detects standard Windows maximization. It also checks window style and size to identify fullscreen windows. A DWM thumbnail can show the adjacent maximized window during the first swipe. Cards shrink to 80% of their original size during the transition. When neither a thumbnail nor a cached image is available, the window appears after you lift your fingers. A short swipe keeps you in the current space. Keyboard shortcuts switch spaces immediately.

## Window overview

Swipe up with four fingers to open Windows **Task View**, just like **Win+Tab**. Swipe down with four fingers to close it.

When Task View is closed, swipe down with four fingers or press **Ctrl+Alt+Shift+↓** to open **App Exposé**. If the active app has at least two windows, the overview shows its windows on the current Windows desktop, including minimized ones. Browser tabs belong to their browser window. Swipe left or right with two fingers or use the arrow keys to select a card, then press **Enter**. You can also click a card. Press **Esc** or swipe down again to close the overview.

## Three-finger drag

Under **Settings → Bluetooth & devices → Touchpad → Three-finger gestures**, set **Swipes** to **Nothing** so Windows leaves the gesture available to WinMacTouchpad.

Place the pointer at the start of some text or over a window title bar. Rest three fingers on the touchpad and move them without pressing down. This selects text or drags the window by its title bar. Lift your fingers to finish. The gesture is inactive while the window overview is open.

## Manual window sets

Enable **«Ручные наборы»** (Manual window sets) in the tray to switch between two sets of regular windows. Focus a window and press **Ctrl+Alt+Shift+1** or **Ctrl+Alt+Shift+2** to assign it to a set. Swipe right for the first set and left for the second. Assignments last until the app exits.

Choose **«Восстановить окна»** (Restore windows) to restore windows minimized by the app. A normal exit also restores them. If you force the app to quit, restore them from the taskbar.

Switching gestures and keyboard shortcuts work while Windows reports that the touchpad is active. If Windows disables it when a mouse is connected, switching pauses. The tray menu shows the current touchpad state. If a shortcut is marked unavailable, free it in the other app and restart WinMacTouchpad.
