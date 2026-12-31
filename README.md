# Kingfisher Desktop

![Kingfishers perching, flying, fishing and sleeping](docs/banner.png)

A little kingfisher that lives on your Windows desktop. It flies around, perches on your open windows, dives for fish, preens, sings and falls asleep. Add more and you have a flock of up to ten.

It is a modern tribute to the desktop pets of the 1990s: one small exe, nothing to install.

<a href="https://www.buymeacoffee.com/mrxbd" target="_blank"><img src="https://cdn.buymeacoffee.com/buttons/v2/default-yellow.png" alt="Buy Me a Coffee" height="50"></a>

## Download

1. Get `Kingfisher.exe` from the [latest release](https://github.com/daluwarsajib/Kingfisher-Desktop/releases/latest).
2. Double-click it. A bird flies in.

It needs Windows 10 (version 1903 or later) or Windows 11. The exe is not code-signed, so Windows SmartScreen may warn you the first time.

To remove it, choose **Exit** and delete the exe. Settings are kept in `%APPDATA%\Kingfisher`.

## Using it

- **Click** a bird to startle it.
- **Drag** a bird to carry it, and let go to drop it.
- **Right-click** a bird, or the tray icon, for the menu.

| Menu | What it does |
| --- | --- |
| Do something | Fly, walk, catch a fish, chase the mouse, hang upside down, preen, look around, sing or sleep. A bird's own menu tells that bird; the tray icon tells them all. |
| Number of birds | 1 to 10 |
| Size | Small, Medium or Large |
| Activity | Calm, Normal or Lively |
| Bird calls | Sound on or off |
| Keep on top | Stay in front of other windows |
| GitHub | Opens this page |
| Exit | Closes all the birds |

## Privacy

The birds look at where your windows are, so they can perch on them, and at the mouse pointer, so they can chase it. They don't read what is in your windows, send anything to them, or use the network. The only thing that opens a web page is the **GitHub** menu item.

## Building

You need [PowerShell 7](https://aka.ms/powershell). There is no SDK or Visual Studio to install, because the script uses the C# compiler that comes with PowerShell.

```powershell
./build.ps1
```

This writes `Kingfisher.exe`. Close any running bird first, or Windows will not let the file be replaced.

| Path | Contents |
| --- | --- |
| `src/Bird.cs` | What a bird does: each behaviour is a short sequence of poses |
| `src/Program.cs` | Windows, menus, settings and the flock |
| `src/World.cs` | Finds windows to perch on |
| `src/Sprites.cs`, `src/Voice.cs`, `src/Native.cs` | Artwork, sound and Windows API calls |
| `assets/` | Sprite sheet, icon and bird call |
| `tools/make_sprites.py` | Rebuilds the sprite sheet from `assets/source.webp` |

To change the artwork, replace `assets/source.webp` with a transparent 9 × 9 sheet in the same order, then run:

```powershell
pip install pillow numpy scipy
python tools/make_sprites.py assets/source.webp assets/layout.json assets
```

For testing, `Kingfisher.exe --do fly,fish,hang 3` has three birds silently do those things and then quit.

## License

The source code is under the [MIT License](LICENSE). The artwork in `assets/` and `docs/` is not covered by it.

Inspired by a 1997 SEGA desktop kingfisher. This project is not affiliated with or endorsed by SEGA.
