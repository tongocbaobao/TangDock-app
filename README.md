# TangDock

A free dock for Windows with **several tiers of icons** stacked in one window.

[Tiếng Việt](README.vi.md)

![TangDock](docs/screenshot.png)

## Features

- Multiple tiers, drag and drop files, folders and shortcuts
- Sub-docks, and several independent docks
- Widgets: Start, CPU, RAM, disk, clock, weather, network speed, Recycle Bin, volume, battery, hidden tray icons
- Running-app indicators, window switching, optional tier for running apps
- Magnification, bounce, water ripple, click sounds, 7 themes
- Auto-hide, screen-edge activation, hot key, start with Windows
- Automatic backup of your icons
- English and Vietnamese interface

## Install

Requires Windows 10 or 11 (developed and used on Windows 11). Nothing else to install: it runs on the .NET Framework that ships with Windows.

1. Download `TangDock.exe` from the [Releases](../../releases) page.
2. Put it in its own folder that you can write to (not `Program Files`). Settings are saved next to the exe.
3. Run it. The file is not code-signed, so Windows SmartScreen may warn you: choose **More info > Run anyway** if you trust it, or build it yourself.

## Use

- **Right-click** the dock to add files, folders, widgets, sub-docks, tiers or new docks.
- Drag icons to rearrange them. Drag onto the middle of a sub-dock to put an icon inside.
- Open **Settings** from the same menu. The language is under **General**.
- To uninstall, turn off **Start with Windows**, quit, and delete the folder.

The hidden-tray widget opens Windows' own flyout; Windows does not let another program host the taskbar's tray icons.

## Privacy

The only network access is the weather widget: after you choose a city, its name and coordinates are sent to [open-meteo.com](https://open-meteo.com).

## Build

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

Uses the C# compiler included with Windows (C# 5 syntax only).

## License

[MIT](LICENSE)
