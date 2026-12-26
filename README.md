# Mouse Battery

Your wireless mouse's battery level, on the Windows taskbar. One small exe, no installer, and no Synapse, G Hub or other brand software needed.

![Icon states in dark and light mode](assets/icons.png)

Left to right: full, 58%, low, charging at 12%, 58% and 100%, asleep, and the percentage beside the mouse. The two larger ones are from the panel.

## Use it

Download `MouseBattery.exe` from [Releases](https://github.com/evisceratedd/MouseBattery/releases/latest) and run it. Windows may warn that it doesn't recognise the app, because the exe isn't signed. The mouse icon fills up like a battery.

- **Hover** for the percentage.
- **Click** for a panel with the level, status and estimated time left.
- **Right-click** for settings: icon style, low battery alert level, fully charged alert, start with Windows, always show on taskbar.

The panel and menu only open from the icon, right next to it.

The icon follows your light or dark taskbar. If the mouse is asleep, the last known level stays, dimmed.

While charging, a bolt appears beside the mouse and the green level rises as the mouse really charges. The panel shows the exact number and an estimate of when it will be full.

## Icon styles

**Match my mouse** picks the shape from the connected mouse's name, or uses Classic if there isn't one for it. You can also choose any shape.

**Percentage beside mouse** shows the mouse in one solid colour with, say, 85% next to it, in the taskbar's own font. **Percentage only** shows just the number. Both need the icon to be on the taskbar, not behind the ^ arrow. Windows only allows square icons, so the app lays this over the space of its own icons.

The shapes are traced from top-down product photos. To add a mouse, add its outline to `src/Shapes.cs` and run `build.ps1 -Preview` to see it.

## Supported mice



| Brand | Mice |
| --- | --- |
| Any, over Bluetooth | Every mouse whose level Windows itself shows. Windows doesn't say whether it is charging |
| Razer | Wireless mice, on their receiver or cable |
| Logitech | Wireless mice with HID++ 2.0 (about 2012 and later). On a shared receiver, the first mouse that answers |
| SteelSeries | Aerox and Prime Wireless, Rival 3 Wireless, Rival 650, Rival Pro |
| ASUS | ROG Chakram, Gladius III, Harpe, Keris, Spatha X, Strix Impact II Wireless, TUF M4 Wireless, ProArt MD301, MD200 |
| Corsair | Slipstream wireless mice. Shows the level but not charging |
| HyperX | Pulsefire Haste 2 Wireless, Pulsefire Dart |
| Glorious | PRO models of Model O 2, D 2, O, D, Series One and Series 2, and the first Model O and D Wireless |
| Pulsar, VAXEE, LAMZU, WLmouse | Wireless mice |
| ATK, VXE, VGN, Scyrox, DAREU, Redragon and others | Mice with the Compx wireless chip |

A mouse that isn't covered shows as "No wireless mouse found". Mice that need a wire have no battery to show.

The app only asks for the battery level (and, on Razer mice, the polling rate, for the time estimate), and only from IDs on its list (`src/Brands.cs`). It never writes to anything else you have plugged in.

## Good to know

- It checks the battery every 2 minutes (every 10 seconds while charging), and right away when a device is plugged in or the PC wakes.
- It stays out of the way: on the test PC it used about 1 second of processor time in 8 hours, and about 14 MB of memory of its own (Task Manager's figure).
- Time left is in hours of use: time when the mouse or PC is idle or asleep doesn't count. It starts from a typical battery life (for newer Razer mice, adjusted to the polling rate) and moves to your own pace as the charge drops.
- **Start with Windows** copies the exe to `%LOCALAPPDATA%\Programs\MouseBattery`, so you can delete the download.
- It makes no network connections. Settings live in `HKCU\Software\MouseBattery`.
- **Always show on taskbar** uses an undocumented Windows 11 setting. If it stops working, use Settings > Personalization > Taskbar > Other system tray icons.

## Command line

| Option | What it does |
| --- | --- |
| `--install` | Copies itself to the folder above, starts with Windows, and runs |
| `--quit` | Closes the running copy |
| `--uninstall` | Closes it and removes the startup entry and settings; then delete the folder |

## Build

Uses the C# compiler that ships with Windows, so there is nothing to install:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1 -Test
```

`src/Razer.cs` and `src/Brands.cs` talk to the mouse, `src/Hid.cs` holds the USB and Bluetooth plumbing, `src/Logic.cs` holds the estimate and alert rules, `src/Drawing.cs` draws the icon, `src/Label.cs` puts the percentage on the taskbar, and `src/Digits.cs` draws it where that isn't possible.

## License

MIT. Not affiliated with any mouse brand. Protocol details come from:

- [OpenRazer](https://github.com/openrazer/openrazer) for Razer
- [Battery Hub](https://github.com/battery-hub/battery-hub) (MIT, Copyright (c) 2026 Battery Hub contributors) for the other brands; `src/Brands.cs` is ported from its drivers
- [rivalcfg](https://github.com/flozz/rivalcfg) for SteelSeries
